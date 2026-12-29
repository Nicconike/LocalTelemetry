using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.Versioning;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.App.Overlay;

/// <summary>
/// A lightweight, click-through, non-focus-stealing Win32 layered overlay window
/// that renders in-game FPS, frame-time sparkline, and hardware telemetry via GDI+.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GamingOsdWindow : NativeWindow, IDisposable
{
    private readonly AppSettings _cfg;
    private readonly OsdSharedMemoryPublisher _sharedMem = new();
    private readonly RtssSharedMemoryWriter _rtssWriter = new();
    private readonly Dictionary<int, SolidBrush> _brushCache = [];
    private readonly SolidBrush _shadowBrush = new(Color.FromArgb(220, 0, 0, 0));
    private Bitmap? _measureBmp;
    private Graphics? _measureGraphics;
    private Font? _cachedLabelFont;
    private Font? _cachedValueFont;
    private PrivateFontCollection? _privateFonts;
    private IntPtr _privateFontMem;
    private string _cachedCustomFontPath = string.Empty;
    private bool? _lastDisplayAffinityExcluded;
    private string _cachedFontKey = string.Empty;
    private bool _disposed;

    internal static bool SkipWindowCreationForTesting { get; set; }

    /// <summary>Gets whether the On-Screen Display (OSD) window is currently visible.</summary>
    public bool Visible { get; private set; }

    /// <summary>Initializes a new <see cref="GamingOsdWindow"/>.</summary>
    public GamingOsdWindow(AppSettings cfg)
    {
        _cfg = cfg;
        EnsureHandleCreated();
    }

    private void EnsureHandleCreated()
    {
        if (!SkipWindowCreationForTesting && Handle == IntPtr.Zero)
        {
            CreateHandle(new CreateParams
            {
                Caption = "LocalTelemetry_GamingOSD",
                Style = NativeMethods.WS_POPUP,
                ExStyle = NativeMethods.WS_EX_TOPMOST
                        | NativeMethods.WS_EX_LAYERED
                        | NativeMethods.WS_EX_TRANSPARENT
                        | NativeMethods.WS_EX_NOACTIVATE
                        | NativeMethods.WS_EX_TOOLWINDOW,
                X = 0,
                Y = 0,
                Width = 1,
                Height = 1,
            });
        }
    }

    /// <summary>Shows the OSD window without activating or stealing focus.</summary>
    public void Show()
    {
        if (_disposed || Visible)
        {
            return;
        }

        EnsureHandleCreated();
        Visible = true;
        if (!SkipWindowCreationForTesting && Handle != IntPtr.Zero)
        {
            ApplyDisplayAffinity(_cfg.GamingOsd.HideFromScreenshots);
            NativeMethods.ShowWindow(Handle, NativeMethods.SW_SHOWNOACTIVATE);
            MaintainTopMostZOrder();
        }
        Log.Debug("On-Screen Display (OSD) window shown");
    }

    /// <summary>Hides the OSD window and clears shared memory.</summary>
    public void Hide()
    {
        if (Visible)
        {
            Visible = false;
            if (!SkipWindowCreationForTesting && Handle != IntPtr.Zero)
            {
                NativeMethods.ShowWindow(Handle, NativeMethods.SW_HIDE);
            }
            Log.Debug("On-Screen Display (OSD) window hidden");
        }

        _sharedMem.PublishHidden();
        _rtssWriter.Clear();
    }

    /// <summary>Re-asserts <c>HWND_TOPMOST</c> Z-order without stealing focus.</summary>
    public void MaintainTopMostZOrder()
    {
        if (_disposed || !Visible || SkipWindowCreationForTesting || Handle == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            Handle,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    /// <summary>Hides only the external layered window while keeping shared memory active for the in-game hook.</summary>
    public void HideExternalWindowOnly()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        if (!SkipWindowCreationForTesting && Handle != IntPtr.Zero)
        {
            NativeMethods.ShowWindow(Handle, NativeMethods.SW_HIDE);
        }
    }

    /// <summary>Renders the latest telemetry and frame-time snapshot onto the layered window and/or shared memory.</summary>
    public void UpdateSnapshot(TelemetrySnapshot snap, FrameTimeSnapshot frameTime, Rectangle targetBounds, bool isBenchmarkRecording = false, bool publishToWindow = true, string? activeProcessName = null, GamingOsdConfig? osdOverride = null)
    {
        if (_disposed || (publishToWindow && !Visible) || SkipWindowCreationForTesting || Handle == IntPtr.Zero)
        {
            return;
        }

        try
        {
            RenderLayered(snap, frameTime, targetBounds, isBenchmarkRecording, publishToWindow, activeProcessName, osdOverride);
            if (publishToWindow)
            {
                MaintainTopMostZOrder();
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Gaming OSD render skipped due to transient GDI+ error.");
        }
    }

    private void RenderLayered(TelemetrySnapshot snap, FrameTimeSnapshot frameTime, Rectangle targetBounds, bool isBenchmarkRecording, bool publishToWindow, string? activeProcessName, GamingOsdConfig? osdOverride = null)
    {
        GamingOsdConfig osd = osdOverride ?? _cfg.GamingOsd;
        float userScale = Math.Clamp(osd.Scale, 0.75f, 1.75f);
        float displayScale = targetBounds.Height > 0 ? Math.Clamp(targetBounds.Height / 1080f, 1.0f, 2.0f) : 1.0f;
        float scale = userScale * displayScale;
        string layout = osd.Layout?.ToLowerInvariant() ?? "vertical";
        bool horizontal = layout == "horizontal";
        bool grid = layout == "compact-grid";

        Color labelColor = ParseHexColor(osd.LabelColor, Color.White);
        Color valueColor = ParseHexColor(osd.ValueColor, Color.FromArgb(226, 232, 240));
        Color bgColor = ParseHexColor(osd.BackgroundColor, Color.FromArgb(14, 17, 23));
        SparklineStyle sparklineStyle = new(
            osd.ShowGraphBackground,
            ParseHexColor(osd.GraphColor, Color.FromArgb(74, 222, 128)),
            ParseHexColor(osd.GraphBackgroundColor, Color.Black));

        List<OsdItem> items = BuildItems(osd, _cfg.Monitoring.UseFahrenheit, _cfg.Monitoring.UseNetBits, snap, frameTime, valueColor, isBenchmarkRecording, _cfg.Overlay.GroupColors, _cfg.Alerts.CpuTempMaxC, _cfg.Alerts.GpuTempMaxC, activeProcessName);
        bool drawGraph = osd.ShowFrameTimeGraph && frameTime.RecentFrameTimesMs.Length >= 2;

        if (items.Count == 0 && !drawGraph)
        {
            return;
        }

        float basePt = Math.Clamp(osd.FontSizePt, 8.0f, 18.0f) * scale;
        FontStyle fontStyle = osd.FontBold ? FontStyle.Bold : FontStyle.Regular;
        string fontFamily = string.IsNullOrWhiteSpace(osd.FontFamily) ? "Segoe UI" : osd.FontFamily;
        (Font labelFont, Font valueFont) = GetOrCreateFonts(fontFamily, osd.CustomFontPath, basePt, fontStyle);

        int bgAlpha = (int)Math.Round(Math.Clamp(osd.BackgroundOpacity, 0f, 1f) * 255f);
        int borderAlpha = (int)Math.Round(Math.Clamp(osd.BorderOpacity, 0f, 1f) * 255f);
        int padX = (int)(Math.Clamp(osd.PaddingPx, 0, 24) * scale);
        int padY = (int)(Math.Clamp(osd.PaddingPx * 0.75f, 0, 20) * scale);
        float measuredLineH = valueFont.GetHeight(96f);
        int rowHeight = Math.Max((int)(basePt * 1.65f), (int)Math.Ceiling(measuredLineH) + (int)(4 * scale));
        int graphHeight = drawGraph ? (int)(Math.Clamp(osd.GraphHeightPx, 20, 64) * scale) : 0;
        int graphWidth = (int)(130 * scale);

        (int rawWidth, int rawHeight) = MeasureLayout(items, horizontal, grid, drawGraph, padX, padY, rowHeight, graphHeight, graphWidth, scale, labelFont, valueFont);
        int width = Math.Clamp(rawWidth, 1, 4096);
        int height = Math.Clamp(rawHeight, 1, 4096);

        using Bitmap bmp = new(width, height, PixelFormat.Format32bppPArgb);
        bmp.SetResolution(96f, 96f);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            int radius = (int)(Math.Clamp(osd.CornerRadiusPx, 0, 20) * scale);

            if (bgAlpha > 0 || borderAlpha > 0)
            {
                using GraphicsPath bgPath = CreateRoundedRect(0, 0, width - 1, height - 1, radius);
                if (bgAlpha > 0)
                {
                    using SolidBrush bgBrush = new(Color.FromArgb(bgAlpha, bgColor));
                    g.FillPath(bgBrush, bgPath);
                }

                if (borderAlpha > 0)
                {
                    using Pen borderPen = new(Color.FromArgb(borderAlpha, 255, 255, 255), 1f);
                    g.DrawPath(borderPen, bgPath);
                }
            }

            if (horizontal)
            {
                DrawHorizontal(g, items, frameTime, drawGraph, padX, padY, width, rowHeight, scale, labelFont, valueFont, labelColor, osd.TextShadow, sparklineStyle);
            }
            else if (grid)
            {
                DrawGrid(g, items, frameTime, drawGraph, padX, padY, width, rowHeight, graphHeight, scale, labelFont, valueFont, labelColor, osd.TextShadow, osd.ShowInlineBars, sparklineStyle);
            }
            else
            {
                DrawVertical(g, items, frameTime, drawGraph, padX, padY, width, rowHeight, graphHeight, scale, labelFont, valueFont, labelColor, osd.TextShadow, osd.ShowInlineBars, sparklineStyle);
            }
        }

        NativeMethods.Point dstPos = ComputeScreenPosition(targetBounds, osd.Corner, osd.OffsetX, osd.OffsetY, width, height);
        _sharedMem.PublishFrame(bmp, dstPos.X - targetBounds.Left, dstPos.Y - targetBounds.Top, osd.HideFromScreenshots);
        _rtssWriter.TryPublish(string.Join("\n", items.Select(static i => $"{i.Label,-8} {i.Value}")));
        if (publishToWindow)
        {
            ApplyDisplayAffinity(osd.HideFromScreenshots);
            CommitLayeredBitmap(bmp, dstPos, width, height);
        }
    }

    private (int Width, int Height) MeasureLayout(
        List<OsdItem> items,
        bool horizontal,
        bool grid,
        bool drawGraph,
        int padX,
        int padY,
        int rowHeight,
        int graphHeight,
        int graphWidth,
        float scale,
        Font labelFont,
        Font valueFont)
    {
        if (_measureBmp is null)
        {
            _measureBmp = new Bitmap(1, 1, PixelFormat.Format32bppPArgb);
            _measureBmp.SetResolution(96f, 96f);
        }
        _measureGraphics ??= Graphics.FromImage(_measureBmp);
        Graphics g = _measureGraphics;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        if (horizontal)
        {
            int totalW = padX * 2;
            foreach (OsdItem item in items)
            {
                SizeF lSz = g.MeasureString(item.Label, labelFont);
                float valW = MeasureItemPartsWidth(g, item, valueFont, scale);
                totalW += (int)Math.Ceiling(lSz.Width + valW + 18 * scale);
            }

            if (drawGraph)
            {
                totalW += (int)(90 * scale);
            }

            return (Math.Max(totalW, (int)(140 * scale)), padY * 2 + rowHeight);
        }

        if (grid)
        {
            int maxColW = 0;
            foreach (OsdItem item in items)
            {
                SizeF lSz = g.MeasureString(item.Label, labelFont);
                float valW = MeasureItemPartsWidth(g, item, valueFont, scale);
                int w = (int)Math.Ceiling(lSz.Width + valW + 18 * scale);
                if (w > maxColW)
                {
                    maxColW = w;
                }
            }

            int cols = items.Count > 1 ? 2 : 1;
            int rows = (int)Math.Ceiling(items.Count / 2.0);
            int totalW = padX * 2 + maxColW * cols + (cols > 1 ? (int)(16 * scale) : 0);
            int totalH = padY * 2 + rows * rowHeight + (drawGraph ? graphHeight + (int)(6 * scale) : 0);
            return (Math.Max(totalW, drawGraph ? padX * 2 + graphWidth : 140), totalH);
        }

        int maxLabelW = 0;
        int maxValW = 0;
        foreach (OsdItem item in items)
        {
            SizeF lSz = g.MeasureString(item.Label, labelFont);
            float valW = MeasureItemPartsWidth(g, item, valueFont, scale);
            maxLabelW = Math.Max(maxLabelW, (int)Math.Ceiling(lSz.Width));
            maxValW = Math.Max(maxValW, (int)Math.Ceiling(valW));
        }

        int contentW = maxLabelW + maxValW + (int)(10 * scale);
        int width = padX * 2 + Math.Max(contentW, drawGraph ? graphWidth : (int)(80 * scale));
        int height = padY * 2 + items.Count * rowHeight + (drawGraph ? graphHeight + (int)(4 * scale) : 0);
        return (width, height);
    }

    internal static List<OsdItem> BuildItems(
        GamingOsdConfig osd,
        bool useFahrenheit,
        bool useNetBits,
        TelemetrySnapshot snap,
        FrameTimeSnapshot ft,
        Color defaultValColor,
        bool isBenchmarkRecording = false,
        Dictionary<string, string>? overlayGroupColors = null,
        float cpuAlertMaxC = 90f,
        float gpuAlertMaxC = 85f,
        string? activeProcessName = null)
    {
        List<OsdItem> items = [];
        Color critColor = ParseHexColor(osd.ThresholdCriticalColor, Color.FromArgb(248, 113, 113));

        if (isBenchmarkRecording)
        {
            items.Add(new OsdItem("BENCH", "REC", critColor));
        }

        if (osd.ShowTargetProcess)
        {
            string procLabel = "Desktop";
            if (!string.IsNullOrWhiteSpace(activeProcessName))
            {
                procLabel = activeProcessName;
            }
            else if (!string.IsNullOrWhiteSpace(ft.TargetProcessName))
            {
                procLabel = ft.TargetProcessName;
            }
            items.Add(new OsdItem("APP", procLabel, defaultValColor));
        }

        if (osd.ShowCpuUsage || osd.ShowCpuTemp || osd.ShowCpuClock || osd.ShowCpuPower || osd.ShowCpuFan)
        {
            string label = osd.ShowHardwareNames ? GetShortCpuLabel() : "CPU";
            Color cpuBase = ResolveGroupColor(osd.GroupColors, overlayGroupColors, "cpu", Color.FromArgb(96, 165, 250));
            List<OsdPart> cpuParts = [];
            if (osd.ShowCpuUsage)
            {
                cpuParts.Add(new OsdPart($"{snap.CpuUsagePct:F0}%", cpuBase, "100%"));
            }
            if (osd.ShowCpuTemp)
            {
                cpuParts.Add(new OsdPart(FormatTemp(snap.CpuTempPackageC, useFahrenheit), ResolveThermalColor(osd.UseThresholdColors, snap.CpuTempPackageC, snap.CpuTjMaxC, cpuAlertMaxC, cpuBase, critColor), useFahrenheit ? "212°F" : "100°C"));
            }
            if (osd.ShowCpuClock)
            {
                cpuParts.Add(new OsdPart($"{snap.CpuFreqGhz:F2}GHz", cpuBase, "5.50GHz"));
            }
            if (osd.ShowCpuPower)
            {
                cpuParts.Add(new OsdPart($"{snap.CpuPackagePowerW:F0}W", cpuBase, "250W"));
            }
            if (osd.ShowCpuFan && snap.CpuFanRpm > 0)
            {
                cpuParts.Add(new OsdPart($"{snap.CpuFanRpm}RPM", cpuBase, "6000RPM"));
            }
            if (osd.ShowLimitIndicators && !string.IsNullOrEmpty(snap.CpuLimitReason))
            {
                cpuParts.Add(new OsdPart(snap.CpuLimitReason, critColor));
            }

            items.Add(CreateItem(label, cpuParts, osd.ShowCpuUsage ? snap.CpuUsagePct : null));
        }

        if (osd.ShowGpuUsage || osd.ShowGpuTemp || osd.ShowGpuClock || osd.ShowGpuMemClock || osd.ShowGpuPower || osd.ShowVram || osd.ShowVramPct || osd.ShowGpuFan || osd.ShowGpuFanPct)
        {
            string label = osd.ShowHardwareNames ? GetShortGpuLabel() : "GPU";
            Color gpuBase = ResolveGroupColor(osd.GroupColors, overlayGroupColors, "gpu", Color.FromArgb(52, 211, 153));
            List<OsdPart> gpuParts = [];
            if (osd.ShowGpuUsage)
            {
                gpuParts.Add(new OsdPart($"{snap.GpuUsagePct:F0}%", gpuBase, "100%"));
            }
            if (osd.ShowGpuTemp)
            {
                gpuParts.Add(new OsdPart(FormatTemp(snap.GpuTempC, useFahrenheit), ResolveThermalColor(osd.UseThresholdColors, snap.GpuTempC, snap.GpuThermalLimitC, gpuAlertMaxC, gpuBase, critColor), useFahrenheit ? "212°F" : "100°C"));
            }
            if (osd.ShowGpuClock)
            {
                gpuParts.Add(new OsdPart($"{snap.GpuFreqMHz:F0}MHz", gpuBase, "2999MHz"));
            }
            if (osd.ShowGpuMemClock && snap.GpuMemClockMHz > 0)
            {
                gpuParts.Add(new OsdPart($"{snap.GpuMemClockMHz:F0}MHz", gpuBase, "12000MHz"));
            }
            if (osd.ShowGpuPower)
            {
                gpuParts.Add(new OsdPart($"{snap.GpuPowerW:F0}W", gpuBase, "350W"));
            }
            if (osd.ShowVram || osd.ShowVramPct)
            {
                string usedStr = snap.GpuVramUsedMb >= 1024f
                    ? $"{snap.GpuVramUsedMb / 1024f:F1}GB"
                    : $"{snap.GpuVramUsedMb:F0}MB";
                bool hasTotal = snap.GpuVramTotalMb > 0f;
                float vramPct = hasTotal ? Math.Clamp(snap.GpuVramUsedMb / snap.GpuVramTotalMb * 100f, 0f, 100f) : 0f;

                if (osd.ShowVram && osd.ShowVramPct && hasTotal)
                {
                    gpuParts.Add(new OsdPart($"{usedStr} / {vramPct:F0}%", gpuBase, "16.0GB / 100%"));
                }
                else if (osd.ShowVram)
                {
                    gpuParts.Add(new OsdPart(usedStr, gpuBase, "16.0GB"));
                }
                else if (osd.ShowVramPct && hasTotal)
                {
                    gpuParts.Add(new OsdPart($"{vramPct:F0}%", gpuBase, "100%"));
                }
            }
            bool showedGpuFanPctFallback = false;
            if (osd.ShowGpuFan)
            {
                if (snap.GpuFanRpm > 0)
                {
                    gpuParts.Add(new OsdPart($"{snap.GpuFanRpm}RPM", gpuBase, "6000RPM"));
                }
                else if (snap.GpuFanPct > 0 && !osd.ShowGpuFanPct)
                {
                    gpuParts.Add(new OsdPart($"{snap.GpuFanPct}%", gpuBase, "100%"));
                    showedGpuFanPctFallback = true;
                }
            }
            if (osd.ShowGpuFanPct && !showedGpuFanPctFallback && snap.GpuFanPct > 0)
            {
                gpuParts.Add(new OsdPart($"{snap.GpuFanPct}%", gpuBase, "100%"));
            }
            if (osd.ShowLimitIndicators && !string.IsNullOrEmpty(snap.GpuLimitReason))
            {
                gpuParts.Add(new OsdPart(snap.GpuLimitReason, critColor));
            }

            items.Add(CreateItem(label, gpuParts, osd.ShowGpuUsage ? snap.GpuUsagePct : null));
        }

        if (osd.ShowRamUsed || osd.ShowRamPct)
        {
            string label = osd.ShowHardwareNames ? GetShortRamLabel() : "RAM";
            Color ramBase = ResolveGroupColor(osd.GroupColors, overlayGroupColors, "ram", Color.FromArgb(251, 191, 36));
            List<OsdPart> ramParts = [];
            if (osd.ShowRamUsed)
            {
                ramParts.Add(new OsdPart($"{snap.RamUsedGb:F1}GB", ramBase));
            }
            if (osd.ShowRamPct)
            {
                Color pctColor = osd.UseThresholdColors && snap.RamUsagePct >= 90f
                    ? critColor
                    : ramBase;
                ramParts.Add(new OsdPart($"{snap.RamUsagePct:F0}%", pctColor));
            }

            items.Add(CreateItem(label, ramParts, osd.ShowRamPct ? snap.RamUsagePct : null));
        }

        if (osd.ShowCommitUsed && snap.CommitLimitGb > 0)
        {
            Color ramBase = ResolveGroupColor(osd.GroupColors, overlayGroupColors, "ram", Color.FromArgb(251, 191, 36));
            Color commitColor = osd.UseThresholdColors && snap.CommitUsagePct >= 90f ? critColor : ramBase;
            items.Add(new OsdItem("COMMIT", $"{snap.CommitUsedGb:F1}GB", commitColor, snap.CommitUsagePct));
        }

        if (osd.ShowDiskIo || osd.ShowDiskTemp)
        {
            Color diskBase = ResolveGroupColor(osd.GroupColors, overlayGroupColors, "storage", Color.FromArgb(167, 139, 250));
            if (snap.Disks.Count > 0)
            {
                for (int di = 0; di < snap.Disks.Count; di++)
                {
                    DiskSnapshot disk = snap.Disks[di];
                    List<OsdPart> diskParts = [];
                    if (osd.ShowDiskIo)
                    {
                        diskParts.Add(new OsdPart($"R {disk.ReadMBps:F0} / W {disk.WriteMBps:F0} MB/s", diskBase, "R 9999 / W 9999 MB/s"));
                    }
                    if (osd.ShowDiskTemp && disk.TemperatureC is int tempC && tempC > 0)
                    {
                        Color tempColor = osd.UseThresholdColors && tempC >= 70 ? critColor : diskBase;
                        diskParts.Add(new OsdPart(FormatTemp(tempC, useFahrenheit), tempColor, useFahrenheit ? "212°F" : "100°C"));
                    }
                    if (diskParts.Count > 0)
                    {
                        string diskLabel = GetDynamicDiskLabel(snap.Disks, di);
                        items.Add(CreateItem(diskLabel, diskParts, null));
                    }
                }
            }
            else if (osd.ShowDiskIo)
            {
                List<OsdPart> diskParts =
                [
                    new OsdPart($"R {snap.DiskReadMbps:F0} / W {snap.DiskWriteMbps:F0} MB/s", diskBase, "R 9999 / W 9999 MB/s")
                ];
                items.Add(CreateItem("DISK", diskParts, null));
            }
        }

        if (osd.ShowNetDown || osd.ShowNetUp)
        {
            List<string> netParts = [];
            if (osd.ShowNetDown)
            {
                netParts.Add($"↓ {FormatRate(snap.NetDownBps, useNetBits)}");
            }
            if (osd.ShowNetUp)
            {
                netParts.Add($"↑ {FormatRate(snap.NetUpBps, useNetBits)}");
            }
            Color netColor = ResolveGroupColor(osd.GroupColors, overlayGroupColors, "network", Color.FromArgb(56, 189, 248));
            items.Add(new OsdItem("NET", string.Join("  ", netParts), netColor));
        }

        if ((osd.ShowBatteryPct || osd.ShowBatteryPower) && snap.BatteryPct > 0)
        {
            List<string> batParts = [];
            if (osd.ShowBatteryPct)
            {
                string batState = "-";
                if (snap.BatteryIsCharging)
                {
                    batState = "+";
                }
                else if (snap.IsOnACPower)
                {
                    batState = string.Empty;
                }
                batParts.Add($"{snap.BatteryPct:F0}%{batState}");
            }
            if (osd.ShowBatteryPower && snap.BatteryChargeRateW != 0)
            {
                batParts.Add($"{Math.Abs(snap.BatteryChargeRateW):F1}W");
            }

            if (batParts.Count > 0)
            {
                Color batBase = ResolveGroupColor(osd.GroupColors, overlayGroupColors, "battery", Color.FromArgb(52, 211, 153));
                Color batColor = osd.UseThresholdColors && snap.BatteryPct <= 20f
                    ? critColor
                    : batBase;
                items.Add(new OsdItem("BAT", string.Join("  ", batParts), batColor, osd.ShowBatteryPct ? snap.BatteryPct : null));
            }
        }

        if (osd.ShowSystemClock)
        {
            string clockText = osd.ClockFormat switch
            {
                "24h" => DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture),
                "12h" => DateTime.Now.ToString("h:mm tt", CultureInfo.InvariantCulture),
                _ => DateTime.Now.ToString("t", CultureInfo.CurrentCulture),
            };
            items.Add(new OsdItem("TIME", clockText, defaultValColor));
        }

        if (osd.ShowPresentMode && ft.IsActive && !string.IsNullOrEmpty(ft.PresentMode))
        {
            items.Add(new OsdItem("API", ft.PresentMode, Color.FromArgb(148, 163, 184)));
        }

        Color frametimeColor = ResolveGroupColor(osd.GroupColors, overlayGroupColors, "frametime", defaultValColor);
        bool hasCustomFrametime = osd.GroupColors.TryGetValue("frametime", out string? ftHex) && !string.IsNullOrWhiteSpace(ftHex);

        if (osd.ShowFrameTimeMs)
        {
            string msText = ft.IsActive && ft.AverageFrameTimeMs > 0 ? $"{ft.AverageFrameTimeMs:F1}ms" : "--ms";
            items.Add(new OsdItem("FRAME", msText, frametimeColor));
        }

        if (osd.ShowMinFps)
        {
            string minText = ft.IsActive && ft.MinFps > 0 ? $"{ft.MinFps:F0}" : "--";
            Color c = osd.UseThresholdColors && !hasCustomFrametime ? Color.FromArgb(147, 197, 253) : frametimeColor;
            items.Add(new OsdItem("MIN FPS", minText, c));
        }

        if (osd.ShowAvgFps)
        {
            string avgText = ft.IsActive && ft.AvgFps > 0 ? $"{ft.AvgFps:F0}" : "--";
            Color c = osd.UseThresholdColors && !hasCustomFrametime ? Color.FromArgb(147, 197, 253) : frametimeColor;
            items.Add(new OsdItem("AVG FPS", avgText, c));
        }

        if (osd.ShowMaxFps)
        {
            string maxText = ft.IsActive && ft.MaxFps > 0 ? $"{ft.MaxFps:F0}" : "--";
            Color c = osd.UseThresholdColors && !hasCustomFrametime ? Color.FromArgb(147, 197, 253) : frametimeColor;
            items.Add(new OsdItem("MAX FPS", maxText, c));
        }

        if (osd.ShowOnePercentLow)
        {
            string lowText = ft.IsActive && ft.OnePercentLowFps > 0 ? $"{ft.OnePercentLowFps:F0}" : "--";
            Color c = osd.UseThresholdColors && !hasCustomFrametime ? Color.FromArgb(147, 197, 253) : frametimeColor;
            items.Add(new OsdItem("1% LOW", lowText, c));
        }

        if (osd.ShowZeroPointOnePercentLow)
        {
            string low01Text = ft.IsActive && ft.ZeroPointOnePercentLowFps > 0 ? $"{ft.ZeroPointOnePercentLowFps:F0}" : "--";
            Color c = osd.UseThresholdColors && !hasCustomFrametime ? Color.FromArgb(165, 180, 252) : frametimeColor;
            items.Add(new OsdItem("0.1% LOW", low01Text, c));
        }

        if (osd.ShowFps)
        {
            string fpsText = ft.IsActive && ft.CurrentFps > 0 ? $"{ft.CurrentFps:F0}" : "--";
            Color fpsBase = ResolveGroupColor(osd.GroupColors, overlayGroupColors, "fps", Color.FromArgb(74, 222, 128));
            Color fpsColor = osd.UseThresholdColors ? GetFpsColor(ft, osd, fpsBase) : fpsBase;
            items.Add(new OsdItem("FPS", fpsText, fpsColor));
        }

        return items;
    }

    private static Color ResolveGroupColor(
        Dictionary<string, string>? osdGroupColors,
        Dictionary<string, string>? overlayGroupColors,
        string key,
        Color fallback)
    {
        string? hex = TryGetColorHex(osdGroupColors, key) ?? TryGetColorHex(overlayGroupColors, key);
        return hex is not null ? ParseHexColor(hex, fallback) : fallback;
    }

    private static string? TryGetColorHex(Dictionary<string, string>? map, string key)
    {
        return map is not null && map.TryGetValue(key, out string? hex) && !string.IsNullOrWhiteSpace(hex)
            ? hex
            : null;
    }

    private static Color ResolveThermalColor(bool useThresholdColors, float tempC, float limitC, float alertMaxC, Color baseColor, Color critColor)
    {
        float effectiveLimit = limitC > 0f ? limitC : 95f;
        float hardwareCritical = Math.Max(75f, effectiveLimit - 5f);
        float criticalThreshold = alertMaxC > 0f ? Math.Min(hardwareCritical, alertMaxC) : hardwareCritical;
        return useThresholdColors && tempC >= criticalThreshold
            ? critColor
            : baseColor;
    }

    private static readonly Lazy<string> ShortCpuLabel = new(ComputeShortCpuLabel);
    private static readonly Lazy<string> ShortGpuLabel = new(ComputeShortGpuLabel);
    private static readonly Lazy<string> ShortRamLabel = new(ComputeShortRamLabel);

    internal static string GetShortCpuLabel()
    {
        return ShortCpuLabel.Value;
    }

    internal static string GetShortGpuLabel()
    {
        return ShortGpuLabel.Value;
    }

    internal static string GetShortRamLabel()
    {
        return ShortRamLabel.Value;
    }

    private static string ComputeShortCpuLabel()
    {
        return FormatShortCpuLabel(SystemInfo.GetCpuName());
    }

    internal static string FormatShortCpuLabel(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "CPU";
        }

        string cleaned = raw;
        int atIdx = cleaned.IndexOf('@');
        if (atIdx >= 0)
        {
            cleaned = cleaned[..atIdx];
        }

        int withIdx = cleaned.IndexOf(" with ", StringComparison.OrdinalIgnoreCase);
        if (withIdx >= 0)
        {
            cleaned = cleaned[..withIdx];
        }

        int wSlashIdx = cleaned.IndexOf(" w/ ", StringComparison.OrdinalIgnoreCase);
        if (wSlashIdx >= 0)
        {
            cleaned = cleaned[..wSlashIdx];
        }

        // Qualcomm Snapdragon X strings often append " - X1E80100 - Qualcomm(R) Oryon(TM) CPU"
        int qualcommIdx = cleaned.IndexOf(" - Qualcomm", StringComparison.OrdinalIgnoreCase);
        if (qualcommIdx >= 0)
        {
            cleaned = cleaned[..qualcommIdx];
        }

        cleaned = System.Text.RegularExpressions.Regex.Replace(
            cleaned,
            @"\b\d+-Core\b",
            string.Empty,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase,
            TimeSpan.FromMilliseconds(100));

        cleaned = cleaned
            .Replace("(R)", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("(TM)", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Intel", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Core", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("AMD", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Ryzen", "R", StringComparison.OrdinalIgnoreCase)
            .Replace("Qualcomm", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Oryon", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Processor", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("CPU", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();

        while (cleaned.Contains("  ", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("  ", " ", StringComparison.Ordinal);
        }

        return string.IsNullOrWhiteSpace(cleaned) ? "CPU" : cleaned;
    }

    private static string ComputeShortGpuLabel()
    {
        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[] gpus = SystemInfo.GetGpus();
        string raw = gpus.FirstOrDefault(static g => g.IsDedicated).Name
            ?? gpus.FirstOrDefault().Name
            ?? string.Empty;
        return FormatShortGpuLabel(raw);
    }

    internal static string FormatShortGpuLabel(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "GPU";
        }

        string cleaned = raw
            .Replace("(R)", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("(TM)", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("NVIDIA", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("GeForce", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("AMD", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Intel", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Qualcomm", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Laptop GPU", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Graphics", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("GPU", string.Empty, StringComparison.OrdinalIgnoreCase);

        cleaned = cleaned.Contains("RX", StringComparison.OrdinalIgnoreCase)
            ? cleaned.Replace("Radeon", string.Empty, StringComparison.OrdinalIgnoreCase)
            : cleaned.Replace("Radeon", "RX", StringComparison.OrdinalIgnoreCase);

        cleaned = cleaned.Trim();
        while (cleaned.Contains("  ", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("  ", " ", StringComparison.Ordinal);
        }

        return string.IsNullOrWhiteSpace(cleaned) ? "GPU" : cleaned;
    }

    private static string ComputeShortRamLabel()
    {
        string raw = SystemInfo.GetRamType();
        return raw switch
        {
            _ when raw.Contains("DDR5", StringComparison.OrdinalIgnoreCase) => "DDR5",
            _ when raw.Contains("DDR4", StringComparison.OrdinalIgnoreCase) => "DDR4",
            _ => "RAM",
        };
    }

    private static string FormatRate(double bytesPerSec, bool useBits)
    {
        double val = useBits ? bytesPerSec * 8.0 : bytesPerSec;
        string unit = useBits ? "bps" : "B/s";
        return val switch
        {
            >= 1_000_000 => $"{val / 1_000_000:F1}M{unit}",
            >= 1_000 => $"{val / 1_000:F0}K{unit}",
            _ => $"{val:F0}{unit}",
        };
    }

    private static Color GetFpsColor(FrameTimeSnapshot ft, GamingOsdConfig osd, Color fallback)
    {
        if (!ft.IsActive || ft.CurrentFps <= 0)
        {
            return fallback;
        }

        int crit = Math.Clamp(osd.FpsCriticalThreshold, 10, 120);
        int warn = Math.Clamp(osd.FpsWarningThreshold, crit + 1, 240);
        (string hex, Color defaultColor) = ft.CurrentFps switch
        {
            _ when ft.CurrentFps >= warn => (osd.ThresholdGoodColor, Color.FromArgb(74, 222, 128)),
            _ when ft.CurrentFps >= crit => (osd.ThresholdWarningColor, Color.FromArgb(250, 204, 21)),
            _ => (osd.ThresholdCriticalColor, Color.FromArgb(248, 113, 113)),
        };
        return ParseHexColor(hex, defaultColor);
    }

    private static string FormatTemp(float celsius, bool useFahrenheit)
    {
        return (celsius <= 0, useFahrenheit) switch
        {
            (true, _) => "--",
            (false, true) => $"{celsius * 9f / 5f + 32f:F0}°F",
            (false, false) => $"{celsius:F0}°C",
        };
    }

    private void DrawVertical(
        Graphics g,
        List<OsdItem> items,
        FrameTimeSnapshot ft,
        bool drawGraph,
        int padX,
        int padY,
        int width,
        int rowHeight,
        int graphHeight,
        float scale,
        Font labelFont,
        Font valueFont,
        Color labelColor,
        bool textShadow,
        bool showInlineBars,
        SparklineStyle sparklineStyle)
    {
        int maxLabelW = 0;
        foreach (OsdItem item in items)
        {
            maxLabelW = Math.Max(maxLabelW, (int)Math.Ceiling(g.MeasureString(item.Label, labelFont).Width));
        }
        float valueX = padX + maxLabelW + 10f * scale;

        int y = padY;
        foreach (OsdItem item in items)
        {
            float textY = y + 1f * scale;
            DrawTextWithOptionalShadow(g, item.Label, labelFont, labelColor, padX, textY, textShadow);
            DrawItemParts(g, item, valueFont, valueX, textY, scale, textShadow);
            if (showInlineBars && item.BarPct is float pct)
            {
                DrawInlineBar(g, padX, y + rowHeight - 3f * scale, width - padX * 2, Math.Max(2f, 2f * scale), pct, item.Color);
            }
            y += rowHeight;
        }

        if (drawGraph)
        {
            RectangleF rect = new(padX, y + 4 * scale, width - padX * 2, graphHeight);
            DrawSparkline(g, rect, ft.RecentFrameTimesMs, sparklineStyle);
        }
    }

    private void DrawGrid(
        Graphics g,
        List<OsdItem> items,
        FrameTimeSnapshot ft,
        bool drawGraph,
        int padX,
        int padY,
        int width,
        int rowHeight,
        int graphHeight,
        float scale,
        Font labelFont,
        Font valueFont,
        Color labelColor,
        bool textShadow,
        bool showInlineBars,
        SparklineStyle sparklineStyle)
    {
        int colGap = (int)(16 * scale);
        int colWidth = (width - padX * 2 - colGap) / 2;
        int y = padY;

        for (int i = 0; i < items.Count; i += 2)
        {
            OsdItem left = items[i];
            DrawTextWithOptionalShadow(g, left.Label, labelFont, labelColor, padX, y + 2 * scale, textShadow);
            SizeF lvSz = g.MeasureString(left.Value, valueFont);
            DrawItemParts(g, left, valueFont, padX + colWidth - lvSz.Width, y + 1 * scale, scale, textShadow);
            if (showInlineBars && left.BarPct is float lPct)
            {
                DrawInlineBar(g, padX, y + rowHeight - 3f * scale, colWidth, Math.Max(2f, 2f * scale), lPct, left.Color);
            }

            if (i + 1 < items.Count)
            {
                OsdItem right = items[i + 1];
                int rx = padX + colWidth + colGap;
                DrawTextWithOptionalShadow(g, right.Label, labelFont, labelColor, rx, y + 2 * scale, textShadow);
                SizeF rvSz = g.MeasureString(right.Value, valueFont);
                DrawItemParts(g, right, valueFont, width - padX - rvSz.Width, y + 1 * scale, scale, textShadow);
                if (showInlineBars && right.BarPct is float rPct)
                {
                    DrawInlineBar(g, rx, y + rowHeight - 3f * scale, colWidth, Math.Max(2f, 2f * scale), rPct, right.Color);
                }
            }

            y += rowHeight;
        }

        if (drawGraph)
        {
            RectangleF rect = new(padX, y + 4 * scale, width - padX * 2, graphHeight);
            DrawSparkline(g, rect, ft.RecentFrameTimesMs, sparklineStyle);
        }
    }

    private void DrawHorizontal(
        Graphics g,
        List<OsdItem> items,
        FrameTimeSnapshot ft,
        bool drawGraph,
        int padX,
        int padY,
        int width,
        int rowHeight,
        float scale,
        Font labelFont,
        Font valueFont,
        Color labelColor,
        bool textShadow,
        SparklineStyle sparklineStyle)
    {
        float x = padX;
        foreach (OsdItem item in items)
        {
            float textY = padY + 1 * scale;
            DrawTextWithOptionalShadow(g, item.Label, labelFont, labelColor, x, textY, textShadow);
            x += g.MeasureString(item.Label, labelFont).Width + 6 * scale;

            DrawItemParts(g, item, valueFont, x, textY, scale, textShadow);
            x += MeasureItemPartsWidth(g, item, valueFont, scale) + 12 * scale;
        }

        if (drawGraph)
        {
            float graphW = Math.Max(40f * scale, width - padX - x);
            RectangleF rect = new(x, padY + 2 * scale, graphW, rowHeight - 4 * scale);
            DrawSparkline(g, rect, ft.RecentFrameTimesMs, sparklineStyle);
        }
    }

    private void DrawInlineBar(Graphics g, float x, float y, float width, float height, float pct, Color color)
    {
        float clamped = Math.Clamp(pct, 0f, 100f) / 100f;
        g.FillRectangle(GetOrCreateBrush(Color.FromArgb(60, 255, 255, 255)), x, y, width, height);
        if (clamped > 0.01f)
        {
            g.FillRectangle(GetOrCreateBrush(Color.FromArgb(200, color)), x, y, width * clamped, height);
        }
    }

    private void DrawTextWithOptionalShadow(
        Graphics g,
        string text,
        Font font,
        Color color,
        float x,
        float y,
        bool shadow)
    {
        if (shadow)
        {
            g.DrawString(text, font, _shadowBrush, x + 1f, y + 1f);
        }

        g.DrawString(text, font, GetOrCreateBrush(color), x, y);
    }

    private readonly record struct SparklineStyle(bool ShowBackground, Color LineColor, Color BackgroundColor);

    private static void DrawSparkline(Graphics g, RectangleF rect, float[] samples, SparklineStyle style)
    {
        if (samples.Length < 2 || rect.Width <= 4 || rect.Height <= 4)
        {
            return;
        }

        if (style.ShowBackground)
        {
            using SolidBrush trackBrush = new(Color.FromArgb(90, style.BackgroundColor));
            g.FillRectangle(trackBrush, rect);
        }

        float maxVal = 33.3f;
        for (int i = 0; i < samples.Length; i++)
        {
            if (samples[i] > maxVal)
            {
                maxVal = samples[i];
            }
        }

        PointF[] pts = new PointF[samples.Length];
        float stepX = rect.Width / (samples.Length - 1);
        for (int i = 0; i < samples.Length; i++)
        {
            float norm = Math.Clamp(samples[i] / maxVal, 0f, 1f);
            pts[i] = new PointF(
                rect.Left + i * stepX,
                rect.Bottom - 2 - norm * (rect.Height - 4));
        }

        using Pen linePen = new(Color.FromArgb(230, style.LineColor), 1.5f);
        g.DrawLines(linePen, pts);
    }

    internal static NativeMethods.Point ComputeScreenPosition(
        Rectangle bounds,
        string corner,
        int offsetX,
        int offsetY,
        int width,
        int height)
    {
        int ox = Math.Clamp(offsetX, 0, 500);
        int oy = Math.Clamp(offsetY, 0, 500);

        NativeMethods.Point pt = corner switch
        {
            "top-center" => new NativeMethods.Point { X = bounds.Left + (bounds.Width - width) / 2, Y = bounds.Top + oy },
            "top-right" => new NativeMethods.Point { X = bounds.Right - width - ox, Y = bounds.Top + oy },
            "bottom-left" => new NativeMethods.Point { X = bounds.Left + ox, Y = bounds.Bottom - height - oy },
            "bottom-center" => new NativeMethods.Point { X = bounds.Left + (bounds.Width - width) / 2, Y = bounds.Bottom - height - oy },
            "bottom-right" => new NativeMethods.Point { X = bounds.Right - width - ox, Y = bounds.Bottom - height - oy },
            _ => new NativeMethods.Point { X = bounds.Left + ox, Y = bounds.Top + oy },
        };

        int maxX = Math.Max(bounds.Left, bounds.Right - width);
        int maxY = Math.Max(bounds.Top, bounds.Bottom - height);
        return new NativeMethods.Point
        {
            X = Math.Clamp(pt.X, bounds.Left, maxX),
            Y = Math.Clamp(pt.Y, bounds.Top, maxY),
        };
    }

    private void ApplyDisplayAffinity(bool excludeFromCapture)
    {
        if (SkipWindowCreationForTesting || Handle == IntPtr.Zero || _lastDisplayAffinityExcluded == excludeFromCapture)
        {
            return;
        }

        _lastDisplayAffinityExcluded = excludeFromCapture;
        _ = NativeMethods.SetWindowDisplayAffinity(
            Handle,
            excludeFromCapture ? NativeMethods.WDA_EXCLUDEFROMCAPTURE : NativeMethods.WDA_NONE);
    }

    private void CommitLayeredBitmap(Bitmap bmp, NativeMethods.Point dstPos, int width, int height)
    {
        IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
        IntPtr memDc = NativeMethods.CreateCompatibleDC(screenDc);
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            oldBitmap = NativeMethods.SelectObject(memDc, hBitmap);

            NativeMethods.Size size = new() { cx = width, cy = height };
            NativeMethods.Point srcPos = new() { X = 0, Y = 0 };
            NativeMethods.BlendFunction blend = new()
            {
                BlendOp = NativeMethods.AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = NativeMethods.AC_SRC_ALPHA,
            };

            NativeMethods.UpdateLayeredWindow(
                Handle,
                screenDc,
                ref dstPos,
                ref size,
                memDc,
                ref srcPos,
                0,
                ref blend,
                NativeMethods.ULW_ALPHA);
        }
        finally
        {
            if (oldBitmap != IntPtr.Zero)
            {
                NativeMethods.SelectObject(memDc, oldBitmap);
            }

            if (hBitmap != IntPtr.Zero)
            {
                NativeMethods.DeleteObject(hBitmap);
            }

            NativeMethods.DeleteDC(memDc);
            _ = NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static GraphicsPath CreateRoundedRect(int x, int y, int w, int h, int radius)
    {
        if (radius <= 0)
        {
            GraphicsPath rectPath = new();
            rectPath.AddRectangle(new Rectangle(x, y, w, h));
            return rectPath;
        }

        int d = Math.Max(2, radius * 2);
        GraphicsPath path = new();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Font CreateSafeFont(string family, float sizePt, FontStyle style, FontFamily? privateFamily = null)
    {
        // Convert points to pixels (96 DPI baseline) so GDI+ does not double-scale
        // with Windows display DPI on top of displayScale.
        float sizePx = sizePt * (96f / 72f);
        if (privateFamily is not null)
        {
            FontStyle safeStyle = privateFamily.IsStyleAvailable(style) ? style : FontStyle.Regular;
            try
            {
                return new Font(privateFamily, sizePx, safeStyle, GraphicsUnit.Pixel);
            }
            catch (Exception)
            {
                return new Font("Segoe UI", sizePx, style, GraphicsUnit.Pixel);
            }
        }

        try
        {
            return new Font(family, sizePx, style, GraphicsUnit.Pixel);
        }
        catch (Exception)
        {
            try
            {
                return new Font(family, sizePx, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            catch (Exception)
            {
                return new Font("Segoe UI", sizePx, style, GraphicsUnit.Pixel);
            }
        }
    }

    private static Color ParseHexColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        try
        {
            string clean = hex.Trim().TrimStart('#');
            if (clean.Length == 6 && int.TryParse(clean, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            {
                return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            }
        }
        catch (Exception)
        {
            return fallback;
        }

        return fallback;
    }

    private (Font LabelFont, Font ValueFont) GetOrCreateFonts(string family, string? customFontPath, float basePt, FontStyle style)
    {
        string normalizedPath = customFontPath?.Trim() ?? string.Empty;
        string key = $"{family}|{normalizedPath}|{basePt:F2}|{(int)style}";
        if (_cachedLabelFont is not null && _cachedValueFont is not null && _cachedFontKey == key)
        {
            return (_cachedLabelFont, _cachedValueFont);
        }

        if (!string.Equals(_cachedCustomFontPath, normalizedPath, StringComparison.OrdinalIgnoreCase))
        {
            DisposePrivateFonts();
            _cachedCustomFontPath = normalizedPath;
            if (!string.IsNullOrEmpty(normalizedPath) && System.IO.File.Exists(normalizedPath))
            {
                try
                {
                    byte[] fontBytes = System.IO.File.ReadAllBytes(normalizedPath);
                    IntPtr mem = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(fontBytes.Length);
                    System.Runtime.InteropServices.Marshal.Copy(fontBytes, 0, mem, fontBytes.Length);
                    PrivateFontCollection pfc = new();
                    pfc.AddMemoryFont(mem, fontBytes.Length);
                    if (pfc.Families.Length > 0)
                    {
                        _privateFonts = pfc;
                        _privateFontMem = mem;
                    }
                    else
                    {
                        pfc.Dispose();
                        System.Runtime.InteropServices.Marshal.FreeCoTaskMem(mem);
                    }
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, $"Failed to load custom OSD font file '{normalizedPath}'");
                }
            }
        }

        FontFamily? privateFamily = _privateFonts is { Families.Length: > 0 } ? _privateFonts.Families[0] : null;
        _cachedLabelFont?.Dispose();
        _cachedValueFont?.Dispose();
        _cachedLabelFont = CreateSafeFont(family, basePt * 0.9f, style, privateFamily);
        _cachedValueFont = CreateSafeFont(family, basePt, style, privateFamily);
        _cachedFontKey = key;
        return (_cachedLabelFont, _cachedValueFont);
    }

    private SolidBrush GetOrCreateBrush(Color color)
    {
        int key = color.ToArgb();
        if (_brushCache.TryGetValue(key, out SolidBrush? brush))
        {
            return brush;
        }

        if (_brushCache.Count > 64)
        {
            foreach (SolidBrush cached in _brushCache.Values)
            {
                cached.Dispose();
            }
            _brushCache.Clear();
        }

        brush = new SolidBrush(color);
        _brushCache[key] = brush;
        return brush;
    }

    /// <summary>Releases window handle and cached GDI resources when OSD is disabled.</summary>
    public void ReleaseInactiveResources()
    {
        Hide();
        foreach (SolidBrush brush in _brushCache.Values)
        {
            brush.Dispose();
        }
        _brushCache.Clear();
        _cachedLabelFont?.Dispose();
        _cachedLabelFont = null;
        _cachedValueFont?.Dispose();
        _cachedValueFont = null;
        DisposePrivateFonts();
        _cachedCustomFontPath = string.Empty;
        _cachedFontKey = string.Empty;
        _measureGraphics?.Dispose();
        _measureGraphics = null;
        _measureBmp?.Dispose();
        _measureBmp = null;
        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }

    private void DisposePrivateFonts()
    {
        _privateFonts?.Dispose();
        _privateFonts = null;
        if (_privateFontMem != IntPtr.Zero)
        {
            System.Runtime.InteropServices.Marshal.FreeCoTaskMem(_privateFontMem);
            _privateFontMem = IntPtr.Zero;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ReleaseInactiveResources();
        _sharedMem.Dispose();
        _rtssWriter.Dispose();
        _shadowBrush.Dispose();
    }

    private static string GetDiskBaseLabel(string rawType)
    {
        if (string.IsNullOrWhiteSpace(rawType)) return "DISK";
        if (rawType.Contains("NVMe", StringComparison.OrdinalIgnoreCase)) return "NVMe";
        if (rawType.Contains("HDD", StringComparison.OrdinalIgnoreCase)) return "HDD";
        if (rawType.Contains("SATA", StringComparison.OrdinalIgnoreCase)) return "SATA";
        return rawType;
    }

    private static string GetDynamicDiskLabel(List<DiskSnapshot> disks, int targetIdx)
    {
        string baseLabel = GetDiskBaseLabel(disks[targetIdx].BusType);
        int sameTypeCount = 0;
        int typePos = 0;
        for (int di = 0; di < disks.Count; di++)
        {
            if (GetDiskBaseLabel(disks[di].BusType).Equals(baseLabel, StringComparison.OrdinalIgnoreCase))
            {
                sameTypeCount++;
                if (di <= targetIdx)
                {
                    typePos++;
                }
            }
        }
        return sameTypeCount > 1 ? $"{baseLabel}{typePos}" : baseLabel;
    }

    private static OsdItem CreateItem(string label, List<OsdPart> parts, float? barPct = null)
    {
        string combined = string.Join("  ", parts.Select(static p => p.Text));
        Color primary = parts.Count > 0 ? parts[0].Color : Color.White;
        return new OsdItem(label, combined, primary, barPct, parts);
    }

    private static float MeasurePartWidth(Graphics g, OsdPart part, Font valueFont)
    {
        float w = g.MeasureString(part.Text, valueFont).Width;
        if (!string.IsNullOrEmpty(part.SlotSample))
        {
            w = Math.Max(w, g.MeasureString(part.SlotSample, valueFont).Width);
        }
        return w;
    }

    private static float MeasureItemPartsWidth(Graphics g, OsdItem item, Font valueFont, float scale)
    {
        if (item.Parts is not { Count: > 1 } parts)
        {
            return item.Parts is { Count: 1 } single
                ? MeasurePartWidth(g, single[0], valueFont)
                : g.MeasureString(item.Value, valueFont).Width;
        }

        float gap = 8f * scale;
        float total = 0f;
        for (int i = 0; i < parts.Count; i++)
        {
            total += MeasurePartWidth(g, parts[i], valueFont);
            if (i < parts.Count - 1)
            {
                total += gap;
            }
        }
        return total;
    }

    private void DrawItemParts(Graphics g, OsdItem item, Font valueFont, float startX, float y, float scale, bool textShadow)
    {
        if (item.Parts is not { Count: > 1 } parts)
        {
            DrawTextWithOptionalShadow(g, item.Value, valueFont, item.Color, startX, y, textShadow);
            return;
        }

        float curX = startX;
        float gap = 8f * scale;
        for (int i = 0; i < parts.Count; i++)
        {
            OsdPart part = parts[i];
            DrawTextWithOptionalShadow(g, part.Text, valueFont, part.Color, curX, y, textShadow);
            curX += MeasurePartWidth(g, part, valueFont) + gap;
        }
    }

    internal readonly record struct OsdPart(string Text, Color Color, string? SlotSample = null);
    internal readonly record struct OsdItem(string Label, string Value, Color Color, float? BarPct = null, IReadOnlyList<OsdPart>? Parts = null);
}