using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Models;
using Microsoft.Win32;

namespace LocalTelemetry.App.Overlay;

/// <summary>
/// A transparent overlay window embedded directly in the Windows taskbar.
/// Renders hardware telemetry metrics using GDI+ and supports click-through,
/// DPI awareness and a flash alert effect.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class TaskbarOverlay : NativeWindow, IDisposable
{
    private readonly AppSettings _cfg;
    private readonly TaskbarEmbedder _embedder;
    private readonly SynchronizationContext _uiCtx;

    private TelemetrySnapshot _snap = TelemetrySnapshot.Empty;
    private TelemetrySnapshot _lastRenderedSnap = TelemetrySnapshot.Empty;
    private float _dpi = 1f;
    private Color _keyColor;
    private bool _isLightTheme;
    private bool _flash;
    private DateTime _flashEnd = DateTime.MinValue;

    private System.Threading.Timer? _watchTimer;
    private System.Threading.Timer? _posTimer;
    private System.Threading.Timer? _themeTimer;
    private IntPtr _lastTrayHwnd = IntPtr.Zero;
    private Font? _cachedFont;
    private string _fontCacheKey = string.Empty;
    private readonly Dictionary<int, SolidBrush> _brushCache = [];
    private readonly HashSet<string> _activeAlertMetrics = [];
    private bool _disposed;
    private bool _refreshLogged;
    private int _overlayWidth = 200;
    private int _overlayHeight = 30;
    private float _autoScaleFactor = 1.0f;
    private float _spacingScaleFactor = 1.0f;
    private bool _lastReportedSpaceConstrained;
    private int _lastReportedSlotWidth = -1;
    private IntPtr _mouseHook = IntPtr.Zero;
    private NativeMethods.LowLevelMouseHookCallback? _mouseHookDelegate;

    // Layout constants
    private const int ItemSpace = 3; // px gap between columns (DPI-scaled)
    private const int RowGap = 5; // px gap between top and bottom rows

    /// <summary>Gets whether the overlay window is currently shown.</summary>
    public bool Visible { get; private set; }

    /// <summary>Gets the current deployment lifecycle state of the overlay.</summary>
    public OverlayDeploymentState DeploymentState => _embedder.State;

    /// <summary>Gets whether the available taskbar space is narrower than the overlay width.</summary>
    public bool IsTaskbarSpaceConstrained => _embedder.IsTaskbarSpaceConstrained;

    /// <summary>Gets the measured width in pixels of the taskbar slot available for the overlay.</summary>
    public int AvailableSlotWidth => _embedder.AvailableSlotWidth;

    /// <summary>Probes taskbar space constraint for the current overlay layout without requiring it to be shown.</summary>
    public (bool Constrained, int AvailableWidth) ProbeSpaceConstraint()
    {
        if (_embedder.IsEmbedded)
        {
            return (_embedder.IsTaskbarSpaceConstrained, _embedder.AvailableSlotWidth);
        }

        _autoScaleFactor = 1.0f;
        _spacingScaleFactor = 1.0f;
        Size natural = MeasureSizeInternal();
        return _embedder.ProbeSpaceConstraint(natural);
    }

    /// <summary>Gets whether the low-level mouse hook is currently active.</summary>
    public bool IsMouseHookActive => _mouseHookDelegate is not null && _mouseHook != IntPtr.Zero;

    internal static bool SkipShowWindowForTesting { get; set; }
    internal static bool SkipMouseHookForTesting { get; set; }
    internal static bool SkipTimersForTesting { get; set; }
    internal static bool SkipEmbedForTesting { get; set; }

    /// <summary>Fired on double-click when <see cref="AppSettings.Overlay.DoubleClickAction"/> is set to a non-"none" action.</summary>
    public Action<string>? OnDoubleClick { get; set; }

    /// <summary>Fired when the user requests Settings from the overlay context menu.</summary>
    public Action? OnOpenSettingsRequested { get; set; }
    /// <summary>Fired when the user toggles overlay visibility from the overlay context menu.</summary>
    public Action? OnToggleOverlayRequested { get; set; }
    /// <summary>Fired when the user requests exiting the application from the overlay context menu.</summary>
    public Action? OnExitRequested { get; set; }

    /// <summary>Fired when the taskbar space constraint state or available slot width changes.</summary>
    public event Action<bool, int>? TaskbarSpaceConstraintChanged;

    internal void CheckAndNotifySpaceConstraint()
    {
        bool constrained = _embedder.IsTaskbarSpaceConstrained;
        int slotWidth = _embedder.AvailableSlotWidth;
        bool initial = _lastReportedSlotWidth == -1;
        bool stateChanged = constrained != _lastReportedSpaceConstrained;
        bool widthShifted = constrained && Math.Abs(slotWidth - _lastReportedSlotWidth) > 30;

        if (initial || stateChanged || widthShifted)
        {
            _lastReportedSpaceConstrained = constrained;
            _lastReportedSlotWidth = slotWidth;
            if (stateChanged || (initial && constrained))
            {
                if (constrained)
                {
                    Log.Info($"Taskbar space limited; overlay automatically scaled to fit available space ({slotWidth}px slot).");
                }
                else
                {
                    Log.Info($"Taskbar space restored; overlay running at normal size ({slotWidth}px slot).");
                }
            }
            else if (widthShifted)
            {
                Log.Debug($"Taskbar slot width adjusted to {slotWidth}px while constrained.");
            }
            TaskbarSpaceConstraintChanged?.Invoke(constrained, slotWidth);
        }
    }

    /// <summary>Gets the target display info for this overlay instance.</summary>
    public DisplayInfo? TargetDisplay => _embedder.TargetDisplay;

    /// <summary>
    /// Initialises a new overlay instance. The window is not created until <see cref="Show"/> is called.
    /// </summary>
    /// <param name="cfg">Application settings used for layout, colors and behaviour.</param>
    /// <param name="embedder">Taskbar embedding strategy (native child window).</param>
    public TaskbarOverlay(AppSettings cfg, TaskbarEmbedder embedder)
    {
        _cfg = cfg;
        _embedder = embedder;
        _uiCtx = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        UpdateKeyColor();
    }

    /// <summary>
    /// Initialises a new overlay instance targeting a specific display.
    /// </summary>
    /// <param name="cfg">Application settings used for layout, colors and behaviour.</param>
    /// <param name="display">Target display monitor.</param>
    public TaskbarOverlay(AppSettings cfg, DisplayInfo display)
        : this(cfg, new TaskbarEmbedder(cfg, display))
    {
    }

    /// <summary>Creates (or re-shows) the overlay window and embeds it in the taskbar.</summary>
    public void Show()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (Handle != IntPtr.Zero && NativeMethods.IsWindow(Handle))
        {
            TryReshowExistingWindow();
            return;
        }

        EnsureWindowCreated();

        _dpi = GetDpi();
        InitializeThemePolling();
        UpdateKeyColor();
        Size sz = MeasureSize();
        _overlayWidth = sz.Width;
        _overlayHeight = sz.Height;

        if (!SkipEmbedForTesting)
        {
            _embedder.Embed(Handle, sz);
        }

        StartWatchAndPositionTimers();

        if (!SkipEmbedForTesting && _embedder.State != OverlayDeploymentState.Active)
        {
            Log.Error($"Taskbar overlay failed to deploy into active state ({_embedder.State})");
            Visible = false;
            return;
        }

        string displayInfo = TargetDisplay is not null ? $" on {TargetDisplay.FriendlyName}" : "";
        ActivateOverlayWindow();
        Log.Info($"Taskbar overlay shown (child mode, {sz.Width}x{sz.Height}{displayInfo})");
    }

    private void TryReshowExistingWindow()
    {
        if (Visible)
        {
            return;
        }

        Log.Debug("Re-showing existing taskbar overlay window");
        _dpi = GetDpi();
        _lastRenderedSnap = TelemetrySnapshot.Empty;
        Size resz = MeasureSize();
        _overlayWidth = resz.Width;
        _overlayHeight = resz.Height;
        if (!SkipEmbedForTesting)
        {
            _embedder.Embed(Handle, resz);
        }

        if (!SkipEmbedForTesting && _embedder.State != OverlayDeploymentState.Active)
        {
            Log.Error($"Taskbar overlay failed to re-embed into active state ({_embedder.State})");
            Visible = false;
            return;
        }

        ActivateOverlayWindow();
    }

    private void ActivateOverlayWindow()
    {
        Visible = true;
        if (!SkipShowWindowForTesting)
        {
            NativeMethods.ShowWindow(Handle, NativeMethods.SW_SHOWNOACTIVATE);
        }

        if (!SkipShowWindowForTesting)
        {
            RefreshOverlay();
        }
    }

    private void InitializeThemePolling()
    {
        if (!_cfg.Overlay.FollowWindowsTheme)
        {
            return;
        }

        DetectSystemTheme();
        if (!SkipTimersForTesting && _themeTimer is null)
        {
            _themeTimer = new System.Threading.Timer(_ => ThemeTick(), null, 20_000, 20_000);
            Log.Debug("Windows theme polling timer started (20s interval)");
        }
    }

    private void StartWatchAndPositionTimers()
    {
        if (SkipTimersForTesting || _watchTimer is not null)
        {
            return;
        }

        _lastTrayHwnd = _embedder.GetTargetTrayWnd();
        _watchTimer = new System.Threading.Timer(_ => WatchTick(), null, 5_000, 5_000);
        _posTimer = new System.Threading.Timer(_ => PosTick(), null, 1_000, 1_000);
    }

    /// <summary>Pauses background timers while workstation is locked or suspended.</summary>
    public void PauseTimers()
    {
        _watchTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        _posTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        _themeTimer?.Change(Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Resumes background timers when workstation is active and unlocked.</summary>
    public void ResumeTimers()
    {
        if (SkipTimersForTesting)
        {
            return;
        }

        _watchTimer?.Change(5_000, 5_000);
        _posTimer?.Change(1_000, 1_000);
        _themeTimer?.Change(20_000, 20_000);
    }

    /// <summary>Hides the overlay window without destroying it.</summary>
    public void Hide()
    {
        string displayInfo = TargetDisplay is not null ? $" on {TargetDisplay.FriendlyName}" : "";
        Log.Info($"Taskbar overlay hidden{displayInfo}");
        if (Handle == IntPtr.Zero || !NativeMethods.IsWindow(Handle))
        {
            Visible = false;
            return;
        }
        Visible = false;
        StopMouseHook();
        if (!SkipShowWindowForTesting)
        {
            NativeMethods.ShowWindow(Handle, NativeMethods.SW_HIDE);
        }

        if (!SkipEmbedForTesting)
        {
            _embedder.Detach(Handle);
        }
    }

    /// <summary>
    /// Updates the snapshot data and queues a UI-thread redraw when values have changed
    /// beyond display precision.
    /// </summary>
    /// <param name="snap">The latest telemetry snapshot.</param>
    public void UpdateSnapshot(TelemetrySnapshot snap)
    {
        if (!_cfg.Overlay.Visible || _disposed || Handle == IntPtr.Zero)
        {
            return;
        }

        _snap = snap;

        _uiCtx.Post(_ =>
        {
            try
            {
                if (_disposed || Handle == IntPtr.Zero || !ValuesChanged(snap, _lastRenderedSnap))
                {
                    return;
                }

                ApplyOverlayDimensions(MeasureSize());

                Invalidate();

                _lastRenderedSnap = snap;
            }
            catch (Exception ex) { Log.Error(ex, "Failed to render telemetry snapshot to overlay"); }
        }, null);
    }

    private void ApplyOverlayDimensions(Size sz)
    {
        if (sz.Width != _overlayWidth || sz.Height != _overlayHeight)
        {
            _overlayWidth = sz.Width;
            _overlayHeight = sz.Height;
            _embedder.Reposition(Handle, sz);
        }
        CheckAndNotifySpaceConstraint();
    }

    private static bool ValuesChanged(TelemetrySnapshot a, TelemetrySnapshot b)
    {
        return HasCpuValuesChanged(a, b)
            || HasRamValuesChanged(a, b)
            || HasGpuValuesChanged(a, b)
            || HasNetOrDiskValuesChanged(a, b);
    }

    private static bool HasCpuValuesChanged(TelemetrySnapshot a, TelemetrySnapshot b)
    {
        return MathF.Abs(a.CpuUsagePct - b.CpuUsagePct) >= 0.5f
            || MathF.Abs(a.CpuTempPackageC - b.CpuTempPackageC) >= 0.5f
            || MathF.Abs(a.CpuFreqGhz - b.CpuFreqGhz) >= 0.005f
            || MathF.Abs(a.CpuPackagePowerW - b.CpuPackagePowerW) >= 0.5f;
    }

    private static bool HasRamValuesChanged(TelemetrySnapshot a, TelemetrySnapshot b)
    {
        return MathF.Abs(a.RamUsagePct - b.RamUsagePct) >= 0.5f
            || MathF.Abs(a.RamUsedGb - b.RamUsedGb) >= 0.05f;
    }

    private static bool HasGpuValuesChanged(TelemetrySnapshot a, TelemetrySnapshot b)
    {
        return MathF.Abs(a.GpuUsagePct - b.GpuUsagePct) >= 0.5f
            || MathF.Abs(a.GpuTempC - b.GpuTempC) >= 0.5f
            || MathF.Abs(a.GpuVramUsedMb - b.GpuVramUsedMb) >= 0.5f
            || MathF.Abs(a.GpuFreqMHz - b.GpuFreqMHz) >= 0.5f
            || MathF.Abs(a.GpuPowerW - b.GpuPowerW) >= 0.5f;
    }

    private static bool HasNetOrDiskValuesChanged(TelemetrySnapshot a, TelemetrySnapshot b)
    {
        return Math.Abs(a.NetDownBps - b.NetDownBps) > 100
            || Math.Abs(a.NetUpBps - b.NetUpBps) > 100
            || a.NetTotalBytes != b.NetTotalBytes
            || MathF.Abs(a.DiskReadMbps - b.DiskReadMbps) >= 0.05f
            || MathF.Abs(a.DiskWriteMbps - b.DiskWriteMbps) >= 0.05f
            || a.NetInterfaceName != b.NetInterfaceName;
    }

    /// <summary>Triggers a visual flash (orange tint) on the overlay for the given duration.</summary>
    /// <param name="duration">How long the flash effect should last.</param>
    public void Flash(TimeSpan duration)
    {
        _flash = true;
        _flashEnd = DateTime.UtcNow + duration;
        if (Handle == IntPtr.Zero || _disposed)
        {
            return;
        }

        _uiCtx.Post(_ =>
        {
            Invalidate();
        }, null);
    }

    /// <summary>
    /// Sets or clears the active warning state for a metric on the overlay.
    /// When active, the metric's value is drawn in a prominent alert color.
    /// </summary>
    /// <param name="metricId">The metric identifier.</param>
    /// <param name="active">True if the metric is currently breaching alert thresholds; otherwise false.</param>
    public void SetAlertActive(string metricId, bool active)
    {
        bool changed;
        lock (_activeAlertMetrics)
        {
            changed = active ? _activeAlertMetrics.Add(metricId) : _activeAlertMetrics.Remove(metricId);
        }

        if (changed && Handle != IntPtr.Zero && !_disposed)
        {
            _uiCtx.Post(_ => Invalidate(), null);
        }
    }

    /// <summary>
    /// Checks whether an alert warning is currently active for the specified metric.
    /// </summary>
    /// <param name="metricId">The metric identifier.</param>
    /// <returns>True if the metric is currently marked active; otherwise false.</returns>
    public bool IsAlertActive(string metricId)
    {
        lock (_activeAlertMetrics)
        {
            return _activeAlertMetrics.Contains(metricId);
        }
    }

    /// <summary>
    /// Forces a full overlay redraw (color, font, layout) on the UI thread.
    /// Called after settings changes.
    /// </summary>
    public void RefreshOverlay()
    {
        if (Handle == IntPtr.Zero || _disposed || !Visible || !_cfg.Overlay.Visible)
        {
            return;
        }

        if (!_refreshLogged) { _refreshLogged = true; Log.Debug("Refreshed overlay display"); }
        _uiCtx.Post(_ =>
        {
            if (_disposed || Handle == IntPtr.Zero)
            {
                return;
            }

            DetectSystemTheme();
            _cachedFont?.Dispose();
            _cachedFont = null;
            _fontCacheKey = string.Empty;
            foreach (SolidBrush b in _brushCache.Values)
            {
                b.Dispose();
            }

            _brushCache.Clear();
            UpdateKeyColor();
            _dpi = GetDpi();
            Size sz = MeasureSize();
            _overlayWidth = sz.Width;
            _overlayHeight = sz.Height;
            _embedder.Reposition(Handle, sz);
            CheckAndNotifySpaceConstraint();
            Invalidate();
        }, null);
    }

    private volatile bool _isDisplayChangePending;
    private DateTime _lastClickTime = DateTime.MinValue;

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case NativeMethods.WM_SETCURSOR:
                NativeMethods.SetCursor(NativeMethods.LoadCursor(IntPtr.Zero, NativeMethods.IDC_ARROW));
                m.Result = (IntPtr)1;
                return;
            case NativeMethods.WM_DESTROY:
            case NativeMethods.WM_NCDESTROY:
                if (Visible && !_disposed)
                {
                    Log.Debug("Taskbar overlay window received WM_DESTROY/WM_NCDESTROY (parent taskbar destroyed or closed)");
                }
                break;
            case NativeMethods.WM_PAINT:
                WmPaint();
                return;
            case NativeMethods.WM_ERASEBKGND:
                return;
            case NativeMethods.WM_DPICHANGED:
            case NativeMethods.WM_DPICHANGED_BEFOREPARENT:
            case NativeMethods.WM_DPICHANGED_AFTERPARENT:
                HandleDpiChanged();
                return;
            case NativeMethods.WM_DISPLAYCHANGE:
                HardwareLifecycleManager.Instance.NotifyDisplayChanged();
                TaskbarEmbedder.InvalidateCaches();
                ScheduleDisplayChangeReposition();
                break;
            case NativeMethods.WM_DEVICECHANGE:
                HandleDeviceChange(m.WParam);
                break;
            case NativeMethods.WM_TABLET_QUERYSYSTEMGESTURESTATUS:
                m.Result = IntPtr.Zero;
                return;
            case NativeMethods.WM_NCHITTEST:
                m.Result = (IntPtr)NativeMethods.HTCLIENT;
                return;
            case NativeMethods.WM_LBUTTONDOWN:
                if (IsContextMenuOpen?.Invoke() == true)
                {
                    CloseContextMenuAction?.Invoke();
                }
                HandleLButtonDown();
                return;
            case NativeMethods.WM_LBUTTONDBLCLK:
                _lastClickTime = DateTime.MinValue;
                if (!string.IsNullOrEmpty(_cfg.Overlay.DoubleClickAction))
                {
                    OnDoubleClick?.Invoke(_cfg.Overlay.DoubleClickAction);
                }

                return;
            case NativeMethods.WM_RBUTTONUP:
            case NativeMethods.WM_CONTEXTMENU:
                Log.Debug("Right-click message received in WndProc");
                ShowOverlayContextMenu();
                return;
        }
        base.WndProc(ref m);
    }

    private void ScheduleDisplayChangeReposition()
    {
        _isDisplayChangePending = true;
        Task.Delay(500).ContinueWith(_ =>
        {
            _uiCtx.Post(_ =>
            {
                try
                {
                    if (_disposed || !Visible)
                    {
                        return;
                    }

                    RecoverTaskbar("display configuration change");
                }
                finally
                {
                    _isDisplayChangePending = false;
                }
            }, null);
        }, TaskScheduler.Default);
    }

    private static void HandleDeviceChange(IntPtr wParam)
    {
        int dbtEvent = wParam.ToInt32();
        if (dbtEvent is NativeMethods.DBT_DEVICEARRIVAL or NativeMethods.DBT_DEVICEREMOVECOMPLETE or NativeMethods.DBT_DEVNODES_CHANGED)
        {
            HardwareLifecycleManager.Instance.NotifyDevicePnPChanged();
        }
    }

    private void HandleLButtonDown()
    {
        DateTime now = DateTime.UtcNow;
        uint doubleClickMaxMs = NativeMethods.GetDoubleClickTime();
        if (doubleClickMaxMs == 0)
        {
            doubleClickMaxMs = 500;
        }

        if ((now - _lastClickTime).TotalMilliseconds <= doubleClickMaxMs)
        {
            _lastClickTime = DateTime.MinValue;
            if (!string.IsNullOrEmpty(_cfg.Overlay.DoubleClickAction) &&
                !string.Equals(_cfg.Overlay.DoubleClickAction, "none", StringComparison.OrdinalIgnoreCase))
            {
                OnDoubleClick?.Invoke(_cfg.Overlay.DoubleClickAction);
            }
        }
        else
        {
            _lastClickTime = now;
        }
    }

    /// <summary>Fired to display the overlay context menu at the specified point.</summary>
    public Action<Point>? ShowContextMenuAction { get; set; }

    /// <summary>Callback to query if the overlay context menu is currently open.</summary>
    public Func<bool>? IsContextMenuOpen { get; set; }

    /// <summary>Callback to check if a physical screen point is inside the overlay context menu.</summary>
    internal Func<NativeMethods.Point, bool>? IsPointInsideContextMenu { get; set; }

    /// <summary>Callback to query the screen bounds of the overlay context menu.</summary>
    public Func<Rectangle>? GetContextMenuBounds { get; set; }

    /// <summary>Callback to close the overlay context menu on click-outside.</summary>
    public Action? CloseContextMenuAction { get; set; }

    private void ShowOverlayContextMenu()
    {
        Point pos = Cursor.Position;
        Log.Debug($"Right-click detected at screen coordinates ({pos.X}, {pos.Y})");
        if (ShowContextMenuAction is null)
        {
            Log.Error("Cannot display context menu (ShowContextMenuAction is not configured)");
            return;
        }

        try
        {
            if (!SkipMouseHookForTesting)
            {
                StartMouseHook();
            }

            ShowContextMenuAction.Invoke(pos);
        }
        catch (Exception ex)
        {
            Log.Error(ex, $"Exception occurred while invoking ShowContextMenuAction at ({pos.X}, {pos.Y})");
            StopMouseHook();
        }
    }

    private void WmPaint()
    {
        NativeMethods.PaintStruct ps = new();
        nint hdc = NativeMethods.BeginPaint(Handle, ref ps);
        if (hdc == IntPtr.Zero)
        {
            return;
        }

        try
        {
            using Graphics g = Graphics.FromHdc(hdc);
            using BufferedGraphics buf = BufferedGraphicsManager.Current.Allocate(g, new Rectangle(0, 0, _overlayWidth, _overlayHeight));
            buf.Graphics.Clear(_keyColor);
            DrawContent(buf.Graphics);
            buf.Render(g);
        }
        finally { NativeMethods.EndPaint(Handle, ref ps); }
    }

    private void HandleDpiChanged()
    {
        _dpi = GetDpi();
        UpdateKeyColor();
        Size sz = MeasureSize();
        _overlayWidth = sz.Width;
        _overlayHeight = sz.Height;
        _embedder.Reposition(Handle, sz);
        CheckAndNotifySpaceConstraint();
        Invalidate();
    }

    private void DetectSystemTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? raw = key?.GetValue("SystemUsesLightTheme", 0);
            bool isLight = raw is int val && val == 1;
            bool changed = isLight != _isLightTheme;
            _isLightTheme = isLight;

            if (changed)
            {
                Log.Debug($"System color theme detected as {(isLight ? "light" : "dark")}");
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to detect system color theme");
        }
    }

    private void ThemeTick()
    {
        if (SkipTimersForTesting)
        {
            return;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? raw = key?.GetValue("SystemUsesLightTheme", 0);
            bool isLight = raw is int val && val == 1;
            if (isLight == _isLightTheme)
            {
                return;
            }

            Log.Info($"Windows color theme changed to {(isLight ? "light" : "dark")}; applying matching theme");
            _uiCtx.Post(_ =>
            {
                if (_disposed)
                {
                    return;
                }

                RefreshOverlay();
            }, null);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read system theme from registry during periodic check");
        }
    }

    private void UpdateKeyColor()
    {
        try
        {
            string hex = _cfg.Overlay.FollowWindowsTheme && _isLightTheme ? "f0f0f0" : _cfg.Overlay.BgColor?.TrimStart('#') ?? "1c1b19";

            int r = Convert.ToInt32(hex[..2], 16);
            int g = Convert.ToInt32(hex[2..4], 16);
            int b = Convert.ToInt32(hex[4..6], 16);
            _keyColor = Color.FromArgb(r, g, b);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to parse overlay transparency key color; using default fallback");
            _keyColor = Color.FromArgb(28, 27, 25);
        }
        _embedder.KeyColor = _keyColor;
        if (Handle != IntPtr.Zero)
        {
            _embedder.UpdateLayeredSettings(Handle);
        }
    }

    private void DrawContent(Graphics g)
    {
        g.Clear(_keyColor);

        if (_flash && DateTime.UtcNow < _flashEnd)
        {
            using SolidBrush flashBrush = new(Color.FromArgb(60, 255, 80, 0));
            g.FillRectangle(flashBrush, 0, 0, _overlayWidth, _overlayHeight);
        }
        else
        {
            _flash = false;
        }
        DrawItems(g);
    }

    private void DrawItems(Graphics g)
    {
        OverlayConfig oc = _cfg.Overlay;
        MonitoringConfig mc = _cfg.Monitoring;

        Font font = BuildFont();
        Color labelColor = _isLightTheme ? Color.Black : Color.White;
        TextFormatFlags drawFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        int rowH = TextRenderer.MeasureText(g, "Ay↓g", font, Size.Empty, drawFlags).Height + 6;
        int colCount = oc.Columns.Count;
        List<ColumnInfo> cols = BuildColumns(g, font, drawFlags, oc, mc, colCount);
        if (cols.Count == 0)
        {
            return;
        }

        bool hasRow2 = cols.Any(c => c.BotOn);

        int vPad = (int)(8 * _dpi + 0.5f);
        int wndH = hasRow2 ? rowH * 2 + RowGap + vPad * 2 : rowH + vPad * 2;
        int gap = Math.Max((int)(ItemSpace * _dpi * _autoScaleFactor * _spacingScaleFactor + 0.5f), 2);

        int yTop, yBot;
        if (hasRow2)
        {
            int topMargin = (int)(wndH * 0.15f + 0.5f);
            int botMargin = (int)(wndH * 0.15f + 0.5f);
            int availH = wndH - topMargin - botMargin;
            yTop = topMargin + (availH - rowH - rowH - RowGap) / 2;
            yBot = yTop + rowH + RowGap;
        }
        else
        {
            int topMargin = (int)(wndH * 0.15f + 0.5f);
            int availH = wndH - topMargin;
            yTop = topMargin + (availH - rowH) / 2;
            yBot = 0;
        }

        int x = gap;
        foreach (ColumnInfo col in cols)
        {
            int colW = col.FullW;
            if (x + colW > _overlayWidth && x > gap)
            {
                break;
            }

            int colonEndX = x + col.LabelPartPx + col.ColonW;

            if (col.TopOn)
            {
                TextRenderer.DrawText(g, col.TopLabel, font, new Rectangle(x, yTop, col.LabelPartPx, rowH), labelColor, drawFlags);
                TextRenderer.DrawText(g, ":", font, new Rectangle(x + col.LabelPartPx, yTop, col.ColonW, rowH), labelColor, drawFlags);
                SolidBrush vb = MakeValueBrush(col.TopId, oc);
                TextRenderer.DrawText(g, " " + col.TopVal, font, new Rectangle(colonEndX, yTop, col.TopValW, rowH), vb.Color, drawFlags);
            }

            if (col.BotOn)
            {
                TextRenderer.DrawText(g, col.BotLabel, font, new Rectangle(x, yBot, col.LabelPartPx, rowH), labelColor, drawFlags);
                TextRenderer.DrawText(g, ":", font, new Rectangle(x + col.LabelPartPx, yBot, col.ColonW, rowH), labelColor, drawFlags);
                SolidBrush vb = MakeValueBrush(col.BotId, oc);
                TextRenderer.DrawText(g, " " + col.BotVal, font, new Rectangle(colonEndX, yBot, col.BotValW, rowH), vb.Color, drawFlags);
            }

            x += colW + gap;
        }
    }

    private sealed record ColumnInfo(
        string TopId, string BotId, bool TopOn, bool BotOn,
        string TopLabel, string TopVal, string BotLabel, string BotVal,
        int TopValW, int BotValW,
        int FullW, int LabelPartPx, int ColonW);

    private List<ColumnInfo> BuildColumns(Graphics g, Font font, TextFormatFlags flags,
        OverlayConfig oc, MonitoringConfig mc, int colCount)
    {
        List<ColumnInfo> cols = [];
        List<(int colIdx, bool isTop, string id, string rawPart)> rawParts = CollectRawParts(oc, mc, colCount);
        if (rawParts.Count == 0)
        {
            return cols;
        }

        int[] maxLenPerCol = new int[colCount];
        foreach ((int colIdx, _, _, string rawPart) in rawParts)
        {
            if (rawPart.Length > maxLenPerCol[colIdx])
            {
                maxLenPerCol[colIdx] = rawPart.Length;
            }
        }

        (int colIdx, bool isTop, string id, string rawPart)[] topEntryByCol = new (int colIdx, bool isTop, string id, string rawPart)[colCount];
        (int colIdx, bool isTop, string id, string rawPart)[] botEntryByCol = new (int colIdx, bool isTop, string id, string rawPart)[colCount];
        foreach ((int colIdx, bool isTop, string id, string rawPart) rp in rawParts)
        {
            if (rp.isTop)
            {
                topEntryByCol[rp.colIdx] = rp;
            }
            else
            {
                botEntryByCol[rp.colIdx] = rp;
            }
        }

        int colonW = TextRenderer.MeasureText(g, ":", font, Size.Empty, flags).Width;
        RenderMeasureContext ctx = new(g, font, flags, mc, colonW);
        for (int i = 0; i < colCount; i++)
        {
            (int colIdx, bool isTop, string id, string rawPart) topEntry = topEntryByCol[i];
            (int colIdx, bool isTop, string id, string rawPart) botEntry = botEntryByCol[i];
            if (topEntry.rawPart == null && botEntry.rawPart == null)
            {
                continue;
            }

            cols.Add(BuildSingleColumn(ctx, topEntry, botEntry, maxLenPerCol[i]));
        }
        return cols;
    }

    private readonly record struct RenderMeasureContext(Graphics G, Font Font, TextFormatFlags Flags, MonitoringConfig Mc, int ColonW);

    private bool CheckMetricAvailable(string id)
    {
        return _snap != TelemetrySnapshot.Empty
            ? IsMetricAvailable(id, _snap)
            : id is not (Metrics.BatteryPct or Metrics.BatteryRate) || SystemInfo.HasBattery();
    }

    private bool IsEligible(string id, MonitoringConfig mc)
    {
        return !string.IsNullOrEmpty(id) && IsMetricEnabled(id, mc) && CheckMetricAvailable(id);
    }

    private List<(int colIdx, bool isTop, string id, string rawPart)> CollectRawParts(
        OverlayConfig oc, MonitoringConfig mc, int colCount)
    {
        List<(int colIdx, bool isTop, string id, string rawPart)> rawParts = [];

        for (int i = 0; i < colCount; i++)
        {
            List<string> col = oc.Columns[i];
            string topId = col.Count > 0 ? col[0] : "";
            string botId = col.Count > 1 ? col[1] : "";

            if (IsEligible(topId, mc))
            {
                rawParts.Add((i, true, topId, ResolveMetricLabel(topId)));
            }

            if (IsEligible(botId, mc))
            {
                rawParts.Add((i, false, botId, ResolveMetricLabel(botId)));
            }
        }

        return rawParts;
    }

    private string ResolveMetricLabel(string metricId)
    {
        Metrics.AllMetricsById.TryGetValue(metricId, out MetricDescriptor? desc);
        return desc is not null && desc.Group == "disk"
            ? GetDiskLabel(metricId)
            : desc?.ShortLabel ?? "???";
    }

    private ColumnInfo BuildSingleColumn(
        in RenderMeasureContext ctx,
        (int colIdx, bool isTop, string id, string rawPart) topEntry,
        (int colIdx, bool isTop, string id, string rawPart) botEntry,
        int maxLen)
    {
        string topId = topEntry.rawPart != null ? topEntry.id : "";
        string botId = botEntry.rawPart != null ? botEntry.id : "";
        bool topOn = topEntry.rawPart != null;
        bool botOn = botEntry.rawPart != null;

        string topLabel = string.Empty, topVal = string.Empty, botLabel = string.Empty, botVal = string.Empty;
        int topValW = 0, botValW = 0, labelPartPx = 0;

        if (topOn)
        {
            topLabel = topEntry.rawPart!.PadRight(maxLen);
            labelPartPx = TextRenderer.MeasureText(ctx.G, topLabel, ctx.Font, Size.Empty, ctx.Flags).Width;
            topVal = Metrics.Format(topId, _snap, ctx.Mc.UseNetBits, ctx.Mc.UseFahrenheit);
            int topReservedW = TextRenderer.MeasureText(ctx.G, " " + Metrics.WidestValueString(topId, ctx.Mc.UseNetBits, ctx.Mc.UseFahrenheit), ctx.Font, Size.Empty, ctx.Flags).Width;
            int topActualW = TextRenderer.MeasureText(ctx.G, " " + topVal, ctx.Font, Size.Empty, ctx.Flags).Width;
            topValW = Math.Max(topReservedW, topActualW);
        }

        if (botOn)
        {
            botLabel = botEntry.rawPart!.PadRight(maxLen);
            int lblPx = TextRenderer.MeasureText(ctx.G, botLabel, ctx.Font, Size.Empty, ctx.Flags).Width;
            labelPartPx = topOn ? Math.Max(labelPartPx, lblPx) : lblPx;
            botVal = Metrics.Format(botId, _snap, ctx.Mc.UseNetBits, ctx.Mc.UseFahrenheit);
            int botReservedW = TextRenderer.MeasureText(ctx.G, " " + Metrics.WidestValueString(botId, ctx.Mc.UseNetBits, ctx.Mc.UseFahrenheit), ctx.Font, Size.Empty, ctx.Flags).Width;
            int botActualW = TextRenderer.MeasureText(ctx.G, " " + botVal, ctx.Font, Size.Empty, ctx.Flags).Width;
            botValW = Math.Max(botReservedW, botActualW);
        }

        int fullW = labelPartPx + ctx.ColonW + Math.Max(topOn ? topValW : 0, botOn ? botValW : 0);

        return new(topId, botId, topOn, botOn, topLabel, topVal, botLabel, botVal,
            topValW, botValW, fullW, labelPartPx, ctx.ColonW);
    }

    private string GetDiskLabel(string id)
    {
        int last = id.LastIndexOf('_');
        if (last <= 5)
        {
            return _snap.PrimaryDiskType;
        }

        string diskId = id[5..last];
        string aspect = id[(last + 1)..];
        string suffix = aspect switch
        {
            "read" => "R",
            "temp" => "T",
            _ => "W",
        };
        int idx = diskId.StartsWith("disk", StringComparison.Ordinal) && int.TryParse(diskId[4..], out int di) ? di : -1;

        if (idx >= 0 && idx < _snap.Disks.Count && !string.IsNullOrEmpty(_snap.Disks[idx].BusType))
        {
            string baseLabel = GetDiskBaseLabel(_snap.Disks[idx].BusType);
            (int sameTypeCount, int typePos) = CountDisksOfSameType(baseLabel, idx);
            string num = sameTypeCount > 1 ? typePos.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            return $"{baseLabel}{num}{suffix}";
        }

        return $"{diskId.ToUpperInvariant()}{suffix}";
    }

    private static string GetDiskBaseLabel(string rawType)
    {
        return rawType switch
        {
            _ when rawType.Contains("NVMe", StringComparison.OrdinalIgnoreCase) => "NVMe",
            _ when rawType.Contains("HDD", StringComparison.OrdinalIgnoreCase) => "HDD",
            _ when rawType.Contains("SATA", StringComparison.OrdinalIgnoreCase) => "SATA",
            _ => rawType,
        };
    }

    private (int sameTypeCount, int typePos) CountDisksOfSameType(string baseLabel, int targetIdx)
    {
        int sameTypeCount = 0;
        int typePos = 0;
        for (int di = 0; di < _snap.Disks.Count; di++)
        {
            string otherBase = GetDiskBaseLabel(_snap.Disks[di].BusType);
            if (otherBase.Equals(baseLabel, StringComparison.OrdinalIgnoreCase))
            {
                sameTypeCount++;
                if (di <= targetIdx)
                {
                    typePos++;
                }
            }
        }
        return (sameTypeCount, typePos);
    }

    private static bool IsMetricEnabled(string id, MonitoringConfig mc)
    {
        return id switch
        {
            Metrics.CpuPct or Metrics.CpuFreq or Metrics.CpuPower or Metrics.CpuTemp or Metrics.CpuFan => mc.EnableCpu,
            Metrics.RamPct or Metrics.RamUsed => mc.EnableRam,
            Metrics.GpuPct or Metrics.GpuTemp or Metrics.GpuVram or Metrics.GpuFreq or Metrics.GpuPower or Metrics.GpuFan => mc.EnableGpu,
            Metrics.NetDown or Metrics.NetUp or Metrics.NetTotal => mc.EnableNet,
            Metrics.BatteryPct or Metrics.BatteryRate => mc.EnableBattery,
            string s when s.StartsWith("disk_", StringComparison.Ordinal) => mc.EnableDisk,
            _ => true,
        };
    }

    private static bool IsMetricAvailable(string id, TelemetrySnapshot snap)
    {
        return id switch
        {
            Metrics.BatteryPct or Metrics.BatteryRate => snap.BatteryPct > 0,
            _ => true,
        };
    }

    private static Color AdjustForTheme(Color c, bool isLightTheme)
    {
        float lum = 0.299f * c.R + 0.587f * c.G + 0.114f * c.B;

        if (isLightTheme)
        {
            if (lum > 160f)
            {
                float t = (lum - 160f) / (255f - 160f) * 0.45f;
                return Color.FromArgb(
                    (int)(c.R * (1f - t)),
                    (int)(c.G * (1f - t)),
                    (int)(c.B * (1f - t)));
            }
        }
        else
        {
            if (lum < 80f)
            {
                float t = (80f - lum) / 80f * 0.5f;
                return Color.FromArgb(
                    (int)(c.R * (1f - t) + 255f * t),
                    (int)(c.G * (1f - t) + 255f * t),
                    (int)(c.B * (1f - t) + 255f * t));
            }
        }

        return c;
    }

    private SolidBrush MakeValueBrush(string id, OverlayConfig oc)
    {
        bool isAlert;
        lock (_activeAlertMetrics)
        {
            isAlert = _activeAlertMetrics.Contains(id);
        }

        if (isAlert)
        {
            Color alertColor = AdjustForTheme(Color.FromArgb(255, 68, 68), _isLightTheme);
            int alertArgb = alertColor.ToArgb();
            if (_brushCache.TryGetValue(alertArgb, out SolidBrush? cachedAlert))
            {
                return cachedAlert;
            }

            SolidBrush alertBrush = new(alertColor);
            _brushCache[alertArgb] = alertBrush;
            return alertBrush;
        }

        string hex = NonEmptyOrNull(oc.MetricColors.GetValueOrDefault(id))
            ?? NonEmptyOrNull(oc.DefaultMetricColors.GetValueOrDefault(id))
            ?? oc.ValueColor;
        Color c = AdjustForTheme(WindowHelpers.ParseHex(hex, Color.White), _isLightTheme);
        int argb = c.ToArgb();
        if (_brushCache.TryGetValue(argb, out SolidBrush? cached))
        {
            return cached;
        }

        SolidBrush brush = new(c);
        _brushCache[argb] = brush;
        return brush;
    }

    private static string? NonEmptyOrNull(string? value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private Size MeasureSize()
    {
        _autoScaleFactor = 1.0f;
        _spacingScaleFactor = 1.0f;
        Size unconstrained = MeasureSizeInternal();
        _embedder.NaturalOverlayWidth = unconstrained.Width;
        int available = _embedder.CalculateAvailableSlotWidth();
        if (available <= 0)
        {
            available = _embedder.AvailableSlotWidth;
        }

        if (available <= 0 && _embedder.IsTaskbarSpaceConstrained)
        {
            _spacingScaleFactor = 0.5f;
            _autoScaleFactor = 0.60f;
            return MeasureSizeInternal();
        }

        if (available > 0 && unconstrained.Width > available)
        {
            // Stage 1: Compress inter-chip spacing first to preserve full font legibility
            _spacingScaleFactor = 0.5f;
            Size compressed = MeasureSizeInternal();
            if (compressed.Width <= available)
            {
                return new Size(compressed.Width, compressed.Height);
            }

            // Stage 2: Calculate the exact continuous scale percentage required to fit the slot
            float ratio = (float)available / compressed.Width;
            _autoScaleFactor = Math.Clamp(ratio, 0.60f, 1.0f);
            Size scaled = MeasureSizeInternal();
            if (scaled.Width > available && _autoScaleFactor > 0.60f)
            {
                float secondRatio = (float)available / scaled.Width;
                _autoScaleFactor = Math.Clamp(_autoScaleFactor * secondRatio, 0.60f, 1.0f);
                scaled = MeasureSizeInternal();
            }
            return new Size(scaled.Width, scaled.Height);
        }
        return unconstrained;
    }

    private Size MeasureSizeInternal()
    {
        OverlayConfig oc = _cfg.Overlay;
        MonitoringConfig mc = _cfg.Monitoring;

        using Bitmap bmp = new(1, 1);
        using Graphics g = Graphics.FromImage(bmp);
        Font font = BuildFont();

        int colCount = oc.Columns.Count;
        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        List<ColumnInfo> cols = BuildColumns(g, font, flags, oc, mc, colCount);
        bool hasRow2 = cols.Any(c => c.BotOn);
        int gap = Math.Max((int)(ItemSpace * _dpi * _autoScaleFactor * _spacingScaleFactor + 0.5f), 2);
        int w = gap;
        foreach (ColumnInfo col in cols)
        {
            w += col.FullW + gap;
        }

        // Height = measured row height + vertical padding
        int rowH = TextRenderer.MeasureText(g, "Ay↓g", font, Size.Empty, flags).Height + 2;
        int vPad = (int)(8 * _dpi + 0.5f);
        int h = hasRow2
            ? rowH * 2 + RowGap + vPad * 2
            : rowH + vPad * 2;

        return new Size(Math.Max(w, 10), Math.Max(h, 12));
    }

    private Font BuildFont()
    {
        OverlayConfig oc = _cfg.Overlay;
        float physPx = oc.FontSizePx * _dpi * (oc.ScalePct / 100f) * _autoScaleFactor;
        string key = $"Calibri|{physPx:F1}|{oc.FontBold}";
        if (key == _fontCacheKey && _cachedFont is not null)
        {
            return _cachedFont;
        }

        _cachedFont?.Dispose();
        FontStyle style = oc.FontBold ? FontStyle.Bold : FontStyle.Regular;
        _cachedFont = new Font("Calibri", physPx, style, GraphicsUnit.Pixel);
        _fontCacheKey = key;
        return _cachedFont;
    }

    private void Invalidate()
    {
        if (Handle == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.InvalidateRect(Handle, IntPtr.Zero, false);
        NativeMethods.UpdateWindow(Handle);
    }

    private float GetDpi()
    {
        if (Handle == IntPtr.Zero)
        {
            return 1f;
        }

        uint dpi = NativeMethods.GetDpiForWindow(Handle);
        return dpi > 0 ? dpi / 96f : 1f;
    }

    private void PosTick()
    {
        if (SkipTimersForTesting)
        {
            return;
        }

        if (_disposed || Handle == IntPtr.Zero || !Visible || _isDisplayChangePending)
        {
            return;
        }

        if (!_embedder.IsEmbedded || _embedder.State == OverlayDeploymentState.Failed)
        {
            return;
        }

        _uiCtx.Post(_ =>
        {
            if (_disposed || Handle == IntPtr.Zero)
            {
                return;
            }

            float dpi = GetDpi();
            if (MathF.Abs(dpi - _dpi) > 0.001f)
            {
                HandleDpiChanged();
                return;
            }
            Size sz = MeasureSize();
            if (sz.Width != _overlayWidth || sz.Height != _overlayHeight)
            {
                _overlayWidth = sz.Width;
                _overlayHeight = sz.Height;
            }
            _embedder.Reposition(Handle, sz);
            CheckAndNotifySpaceConstraint();
        }, null);
    }

    private void EnsureWindowCreated()
    {
        if (Handle != IntPtr.Zero && NativeMethods.IsWindow(Handle))
        {
            return;
        }

        if (Handle != IntPtr.Zero)
        {
            try
            {
                DestroyHandle();
            }
            catch (Exception ex)
            {
                Log.Debug($"Resetting dead window handle: {ex.Message}");
            }
        }

        CreateParams cp = new()
        {
            Caption = "LocalTelemetry_Overlay",
            ClassStyle = NativeMethods.CS_DBLCLKS,
            Style = NativeMethods.WS_POPUP,
            ExStyle = NativeMethods.WS_EX_TOOLWINDOW |
                NativeMethods.WS_EX_NOACTIVATE |
                NativeMethods.WS_EX_TOPMOST |
                NativeMethods.WS_EX_LAYERED,
            Width = _overlayWidth > 0 ? _overlayWidth : 200,
            Height = _overlayHeight > 0 ? _overlayHeight : 32,
            X = 0,
            Y = 0,
            Parent = IntPtr.Zero,
        };
        CreateHandle(cp);
        UpdateKeyColor();
    }

    /// <summary>
    /// Re-creates and re-embeds the overlay window if Explorer restarted, taskbar was recreated, or the native window was destroyed.
    /// </summary>
    /// <param name="reason">Diagnostic reason for the recovery attempt.</param>
    public void RecoverTaskbar(string reason)
    {
        if (_disposed || !_cfg.Overlay.Visible)
        {
            return;
        }

        Log.Debug($"Re-embedding taskbar overlay due to {reason}");
        try
        {
            EnsureWindowCreated();

            Size sz = MeasureSize();
            _overlayWidth = sz.Width;
            _overlayHeight = sz.Height;
            if (!SkipEmbedForTesting && Handle != IntPtr.Zero)
            {
                _embedder.OnTaskbarRecreated(Handle, sz);
            }
            if (!SkipShowWindowForTesting && Handle != IntPtr.Zero)
            {
                RefreshOverlay();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to recover taskbar overlay after explorer restart");
        }
    }

    private void WatchTick()
    {
        if (SkipTimersForTesting)
        {
            return;
        }

        if (!_cfg.Overlay.Visible || _disposed)
        {
            return;
        }

        nint current = _embedder.GetTargetTrayWnd();
        if (current == IntPtr.Zero)
        {
            return;
        }

        bool trayChanged = current != _lastTrayHwnd;
        bool windowDead = Handle == IntPtr.Zero || !NativeMethods.IsWindow(Handle);
        bool embedderRecovering = _embedder.State is OverlayDeploymentState.Recovering;

        if (!trayChanged && !windowDead && !embedderRecovering)
        {
            return;
        }

        _lastTrayHwnd = current;

        _uiCtx.Post(_ =>
        {
            if (_disposed)
            {
                return;
            }

            string reason = "taskbar window recovery";
            if (trayChanged)
            {
                reason = "taskbar window change";
            }
            else if (embedderRecovering)
            {
                reason = "taskbar recovery transition";
            }

            RecoverTaskbar(reason);
        }, null);
    }

    private void StopTimers()
    {
        using System.Threading.Timer? w = _watchTimer;
        using System.Threading.Timer? p = _posTimer;
        using System.Threading.Timer? t = _themeTimer;
        _watchTimer = null;
        _posTimer = null;
        _themeTimer = null;
    }

    /// <summary>
    /// Releases all resources used by the overlay, stops timers, detaches from the taskbar and destroys the native window.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Visible = false;
        StopMouseHook();
        StopTimers();
        _cachedFont?.Dispose();
        foreach (SolidBrush b in _brushCache.Values)
        {
            b.Dispose();
        }

        _brushCache.Clear();

        if (Handle != IntPtr.Zero)
        {
            if (!SkipEmbedForTesting)
            {
                _embedder.Detach(Handle);
            }

            DestroyHandle();
        }
    }

    private void StartMouseHook()
    {
        if (SkipMouseHookForTesting || _mouseHook != IntPtr.Zero || _mouseHookDelegate is not null)
        {
            return;
        }

        try
        {
            _mouseHookDelegate = MouseHookCallback;
            IntPtr moduleHandle = NativeMethods.GetModuleHandle(null);
            _mouseHook = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_MOUSE_LL,
                _mouseHookDelegate,
                moduleHandle,
                0);
            if (_mouseHook == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                Log.Warn($"Failed to install low-level mouse hook for taskbar overlay (error {err})");
                _mouseHookDelegate = null;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Exception while installing taskbar overlay mouse hook");
            _mouseHookDelegate = null;
        }
    }

    internal void StopMouseHook()
    {
        if (_mouseHook != IntPtr.Zero)
        {
            try
            {
                NativeMethods.UnhookWindowsHookEx(_mouseHook);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Exception while removing taskbar overlay mouse hook");
            }
            finally
            {
                _mouseHook = IntPtr.Zero;
            }
        }

        if (_mouseHookDelegate is not null)
        {
            _mouseHookDelegate = null;
        }
    }

    internal Rectangle GetScreenBounds()
    {
        if (Handle == IntPtr.Zero || _overlayWidth <= 0 || _overlayHeight <= 0)
        {
            return Rectangle.Empty;
        }

        NativeMethods.Point pt = new() { X = 0, Y = 0 };
        NativeMethods.ClientToScreen(Handle, ref pt);
        return new Rectangle(pt.X, pt.Y, _overlayWidth, _overlayHeight);
    }

    internal IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            if (msg == NativeMethods.WM_MOUSEMOVE)
            {
                return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            }

            if (IsContextMenuOpen?.Invoke() == true)
            {
                HandleOutsideContextMenuClick(msg, lParam);
                return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            }

            if (TryHandleOverlayClick(msg, lParam, out nint handledResult))
            {
                return handledResult;
            }
        }
        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private void HandleOutsideContextMenuClick(int msg, IntPtr lParam)
    {
        bool isButtonDown = msg is NativeMethods.WM_LBUTTONDOWN or NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_MBUTTONDOWN
            or NativeMethods.WM_NCLBUTTONDOWN or NativeMethods.WM_NCRBUTTONDOWN or NativeMethods.WM_NCMBUTTONDOWN;

        if (isButtonDown && IsContextMenuOpen?.Invoke() == true)
        {
            NativeMethods.MsllHookStruct hookStruct = Marshal.PtrToStructure<NativeMethods.MsllHookStruct>(lParam);
            if (IsPointInsideContextMenu is not null)
            {
                if (!IsPointInsideContextMenu(hookStruct.pt))
                {
                    CloseContextMenuAction?.Invoke();
                    StopMouseHook();
                }
            }
            else
            {
                Point clickPt = new(hookStruct.pt.X, hookStruct.pt.Y);
                Rectangle bounds = GetContextMenuBounds?.Invoke() ?? Rectangle.Empty;
                if (!bounds.Contains(clickPt))
                {
                    CloseContextMenuAction?.Invoke();
                    StopMouseHook();
                }
            }
        }
    }

    private bool TryHandleOverlayClick(int msg, IntPtr lParam, out IntPtr handledResult)
    {
        handledResult = IntPtr.Zero;
        if (msg is not (NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_RBUTTONUP or NativeMethods.WM_LBUTTONDBLCLK))
        {
            return false;
        }

        if (!Visible || !_cfg.Overlay.Visible || Handle == IntPtr.Zero || !NativeMethods.IsWindow(Handle))
        {
            return false;
        }

        NativeMethods.MsllHookStruct hookStruct = Marshal.PtrToStructure<NativeMethods.MsllHookStruct>(lParam);
        Point pt = new(hookStruct.pt.X, hookStruct.pt.Y);
        return GetScreenBounds().Contains(pt) && HandleOverlayMouseMessage(msg, out handledResult);
    }

    private static bool IsTargetOrDescendant(IntPtr hwnd, IntPtr target)
    {
        return target != IntPtr.Zero && (hwnd == target || NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT) == target);
    }

    internal bool IsOverlayOrTaskbarAtPoint(NativeMethods.Point pt)
    {
        if (SkipEmbedForTesting || SkipShowWindowForTesting)
        {
            return true;
        }

        if (Handle == IntPtr.Zero || !NativeMethods.IsWindow(Handle) || !NativeMethods.IsWindowVisible(Handle))
        {
            return false;
        }

        IntPtr hwndAtPt = NativeMethods.WindowFromPoint(pt);
        if (hwndAtPt == IntPtr.Zero)
        {
            return false;
        }

        if (hwndAtPt == Handle)
        {
            return true;
        }

        if (IsTargetOrDescendant(hwndAtPt, _embedder.ParentHwnd))
        {
            return true;
        }

        IntPtr tray = _lastTrayHwnd != IntPtr.Zero ? _lastTrayHwnd : TaskbarEmbedder.FindExplorerTrayWnd();
        return IsTargetOrDescendant(hwndAtPt, tray);
    }

    internal bool HandleOverlayMouseMessage(int msg, out IntPtr result)
    {
        result = IntPtr.Zero;

        if (msg is NativeMethods.WM_SETCURSOR or NativeMethods.WM_MOUSEMOVE)
        {
            NativeMethods.SetCursor(NativeMethods.LoadCursor(IntPtr.Zero, NativeMethods.IDC_ARROW));
            return false;
        }

        if (msg == NativeMethods.WM_RBUTTONDOWN)
        {
            result = (IntPtr)1;
            return true;
        }

        if (msg == NativeMethods.WM_RBUTTONUP)
        {
            Log.Debug("Mouse hook captured right-click release (WM_RBUTTONUP) on overlay");
            _uiCtx.Post(_ => ShowOverlayContextMenu(), null);
            result = (IntPtr)1;
            return true;
        }

        if (msg == NativeMethods.WM_LBUTTONDBLCLK)
        {
            _uiCtx.Post(_ =>
            {
                if (!string.IsNullOrEmpty(_cfg.Overlay.DoubleClickAction))
                {
                    OnDoubleClick?.Invoke(_cfg.Overlay.DoubleClickAction);
                }
            }, null);
            result = (IntPtr)1;
            return true;
        }

        return false;
    }
}