using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.App.Overlay;

/// <summary>
/// Coordinates the <see cref="GamingOsdWindow"/>, <see cref="IFpsCaptureProvider"/>,
/// <see cref="GameDetector"/>, independent refresh timer, and foreground Z-order recovery.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GamingOsdManager : IDisposable
{
    private static readonly string[] PresetOrder = ["minimal", "compact", "esports", "thermals", "laptop", "enthusiast", "benchmark"];

    private readonly AppSettings _cfg;
    private readonly IFpsCaptureProvider _fpsProvider;
    private readonly GamingOsdWindow _window;
    private readonly GameDetector _detector;
    private readonly OsdHookInjector _hookInjector = new();
    private readonly HookFpsReader _hookFpsReader = new();
    private readonly Dictionary<uint, string> _pidNameCache = [];
    private readonly Dictionary<int, bool> _pidUiFrameworkCache = [];
    private readonly SynchronizationContext _uiCtx;
    private readonly NativeMethods.WinEventDelegate? _winEventDelegate;
    private IntPtr _foregroundHook;
    private System.Threading.Timer? _refreshTimer;
    private TelemetrySnapshot _latestSnapshot = TelemetrySnapshot.Empty;
    private int _attachedProcessId;
    private int _loggedSessionPid;
    private string _loggedSessionName = string.Empty;
    private bool _loggedExclusiveFullscreenWarning;
    private bool _discoveryStarted;
    private bool _disposed;

    internal Func<(int Pid, string Name, bool IsFullscreenOrBorderless, Rectangle Bounds)>? GetForegroundInfoOverride { get; set; }
    internal static bool SkipBackgroundTimersForTesting { get; set; }

    /// <summary>Gets whether the On-Screen Display (OSD) is currently visible on screen.</summary>
    public bool IsVisible => _window.Visible;

    /// <summary>Gets the name of the game process the OSD is currently attached to, or empty if none.</summary>
    public string AttachedProcessName { get; private set; } = string.Empty;

    /// <summary>Initializes a new <see cref="GamingOsdManager"/>.</summary>
    public GamingOsdManager(AppSettings cfg, IFpsCaptureProvider fpsProvider, SynchronizationContext uiCtx)
    {
        _cfg = cfg;
        _fpsProvider = fpsProvider;
        _uiCtx = uiCtx;
        _window = new GamingOsdWindow(cfg);
        _detector = new GameDetector();

        if (!SkipBackgroundTimersForTesting && !GamingOsdWindow.SkipWindowCreationForTesting)
        {
            _winEventDelegate = OnForegroundChanged;
        }

        SyncCaptureAndTimer();
    }

    /// <summary>Toggles the On-Screen Display (OSD) enabled state.</summary>
    public void Toggle()
    {
        if (_disposed)
        {
            return;
        }

        _cfg.GamingOsd.Enabled = !_cfg.GamingOsd.Enabled;
        Log.Info($"On-Screen Display (OSD) toggled {(_cfg.GamingOsd.Enabled ? "ON" : "OFF")}");

        SyncCaptureAndTimer();
        EvaluateAndRender();
    }

    /// <summary>Cycles to the next OSD preset (<c>minimal</c>, <c>compact</c>, <c>enthusiast</c>, <c>benchmark</c>).</summary>
    public string CyclePreset()
    {
        int idx = Array.IndexOf(PresetOrder, _cfg.GamingOsd.Preset?.ToLowerInvariant());
        string next = PresetOrder[(idx + 1) % PresetOrder.Length];
        ApplyPreset(_cfg.GamingOsd, next);
        Log.Info($"On-Screen Display (OSD) preset cycled to '{next}'");
        EvaluateAndRender();
        return next;
    }

    /// <summary>Resets accumulated FPS/lows benchmark statistics.</summary>
    public void ResetStats()
    {
        _fpsProvider.ResetStats();
        Log.Info("On-Screen Display (OSD) benchmark statistics reset");
        EvaluateAndRender();
    }

    /// <summary>Starts or stops CSV benchmark frame-time recording.</summary>
    public void ToggleBenchmarkRecording()
    {
        if (_disposed)
        {
            return;
        }

        string benchDir = Path.Combine(AppSettings.LogsDir, "benchmarks");
        bool started = _fpsProvider.ToggleBenchmarkRecording(
            _attachedProcessId > 0 ? _attachedProcessId : null,
            AttachedProcessName,
            benchDir,
            out string? savedCsvPath);

        if (started)
        {
            Log.Info("Benchmark frame-time recording started");
        }
        else if (!string.IsNullOrEmpty(savedCsvPath))
        {
            Log.Info($"Benchmark frame-time CSV saved to {savedCsvPath}");
        }
        else
        {
            Log.Info("Benchmark frame-time recording stopped (no frames captured)");
        }

        EvaluateAndRender();
    }

    /// <summary>Applies updated configuration settings to the OSD.</summary>
    public void ApplySettings()
    {
        if (_disposed)
        {
            return;
        }

        Log.Debug($"Applying On-Screen Display (OSD) settings (Enabled={_cfg.GamingOsd.Enabled}, PreviewOnDesktop={_cfg.GamingOsd.PreviewOnDesktop}, Refresh={_cfg.GamingOsd.RefreshIntervalMs}ms)");
        if (_cfg.GamingOsd.Enabled && !GamingOsdWindow.SkipWindowCreationForTesting)
        {
            _discoveryStarted = false;
        }

        SyncCaptureAndTimer();
        EvaluateAndRender();
    }

    /// <summary>Stores the latest hardware telemetry snapshot for the independent OSD refresh loop.</summary>
    public void OnTelemetrySnapshot(TelemetrySnapshot snap)
    {
        if (_disposed)
        {
            return;
        }

        _latestSnapshot = snap;
        if (SkipBackgroundTimersForTesting)
        {
            EvaluateAndRender();
        }
    }

    /// <summary>Applies a named preset to a <see cref="GamingOsdConfig"/>.</summary>
    public static void ApplyPreset(GamingOsdConfig osd, string preset)
    {
        osd.Preset = preset;
        switch (preset)
        {
            case "minimal":
                osd.Layout = "horizontal";
                osd.ShowFps = true;
                osd.ShowOnePercentLow = false;
                osd.ShowZeroPointOnePercentLow = false;
                osd.ShowMinFps = false;
                osd.ShowAvgFps = false;
                osd.ShowMaxFps = false;
                osd.ShowPresentMode = false;
                osd.ShowFrameTimeMs = false;
                osd.ShowFrameTimeGraph = false;
                osd.ShowInlineBars = false;
                osd.ShowGpuUsage = false;
                osd.ShowGpuTemp = false;
                osd.ShowGpuClock = false;
                osd.ShowGpuPower = false;
                osd.ShowVram = false;
                osd.ShowCpuUsage = false;
                osd.ShowCpuTemp = false;
                osd.ShowCpuClock = false;
                osd.ShowCpuPower = false;
                osd.ShowRamUsed = false;
                osd.ShowRamPct = false;
                osd.ShowNetDown = false;
                osd.ShowNetUp = false;
                osd.ShowBatteryPct = false;
                osd.ShowBatteryPower = false;
                osd.ShowSystemClock = false;
                break;

            case "esports":
                osd.Layout = "vertical";
                osd.ShowFps = true;
                osd.ShowOnePercentLow = true;
                osd.ShowZeroPointOnePercentLow = false;
                osd.ShowMinFps = false;
                osd.ShowAvgFps = false;
                osd.ShowMaxFps = false;
                osd.ShowPresentMode = false;
                osd.ShowFrameTimeMs = true;
                osd.ShowFrameTimeGraph = false;
                osd.ShowInlineBars = false;
                osd.ShowGpuUsage = false;
                osd.ShowGpuTemp = true;
                osd.ShowGpuClock = false;
                osd.ShowGpuPower = false;
                osd.ShowVram = false;
                osd.ShowVramPct = false;
                osd.ShowGpuFan = false;
                osd.ShowCpuUsage = false;
                osd.ShowCpuTemp = true;
                osd.ShowCpuClock = false;
                osd.ShowCpuPower = false;
                osd.ShowCpuFan = false;
                osd.ShowRamUsed = false;
                osd.ShowRamPct = false;
                osd.ShowNetDown = false;
                osd.ShowNetUp = false;
                osd.ShowBatteryPct = false;
                osd.ShowBatteryPower = false;
                osd.ShowSystemClock = false;
                osd.ShowLimitIndicators = false;
                break;

            case "thermals":
                osd.Layout = "vertical";
                osd.ShowFps = true;
                osd.ShowOnePercentLow = false;
                osd.ShowZeroPointOnePercentLow = false;
                osd.ShowMinFps = false;
                osd.ShowAvgFps = false;
                osd.ShowMaxFps = false;
                osd.ShowPresentMode = false;
                osd.ShowFrameTimeMs = false;
                osd.ShowFrameTimeGraph = false;
                osd.ShowInlineBars = false;
                osd.ShowGpuUsage = true;
                osd.ShowGpuTemp = true;
                osd.ShowGpuClock = false;
                osd.ShowGpuPower = true;
                osd.ShowVram = false;
                osd.ShowVramPct = false;
                osd.ShowGpuFan = true;
                osd.ShowCpuUsage = true;
                osd.ShowCpuTemp = true;
                osd.ShowCpuClock = false;
                osd.ShowCpuPower = true;
                osd.ShowCpuFan = true;
                osd.ShowRamUsed = false;
                osd.ShowRamPct = false;
                osd.ShowNetDown = false;
                osd.ShowNetUp = false;
                osd.ShowBatteryPct = false;
                osd.ShowBatteryPower = false;
                osd.ShowSystemClock = false;
                osd.ShowLimitIndicators = true;
                break;

            case "laptop":
                osd.Layout = "vertical";
                osd.ShowFps = true;
                osd.ShowOnePercentLow = false;
                osd.ShowZeroPointOnePercentLow = false;
                osd.ShowMinFps = false;
                osd.ShowAvgFps = false;
                osd.ShowMaxFps = false;
                osd.ShowPresentMode = false;
                osd.ShowFrameTimeMs = false;
                osd.ShowFrameTimeGraph = false;
                osd.ShowInlineBars = false;
                osd.ShowGpuUsage = true;
                osd.ShowGpuTemp = true;
                osd.ShowGpuClock = false;
                osd.ShowGpuPower = true;
                osd.ShowVram = false;
                osd.ShowVramPct = false;
                osd.ShowGpuFan = false;
                osd.ShowCpuUsage = true;
                osd.ShowCpuTemp = true;
                osd.ShowCpuClock = false;
                osd.ShowCpuPower = true;
                osd.ShowCpuFan = false;
                osd.ShowRamUsed = true;
                osd.ShowRamPct = true;
                osd.ShowNetDown = false;
                osd.ShowNetUp = false;
                osd.ShowBatteryPct = true;
                osd.ShowBatteryPower = true;
                osd.ShowSystemClock = true;
                osd.ShowLimitIndicators = false;
                break;

            case "enthusiast":
                osd.Layout = "compact-grid";
                osd.ShowFps = true;
                osd.ShowOnePercentLow = true;
                osd.ShowZeroPointOnePercentLow = true;
                osd.ShowMinFps = true;
                osd.ShowAvgFps = true;
                osd.ShowMaxFps = true;
                osd.ShowPresentMode = true;
                osd.ShowFrameTimeMs = true;
                osd.ShowFrameTimeGraph = true;
                osd.ShowGpuUsage = true;
                osd.ShowGpuTemp = true;
                osd.ShowGpuClock = true;
                osd.ShowGpuPower = true;
                osd.ShowVram = true;
                osd.ShowVramPct = true;
                osd.ShowGpuFan = true;
                osd.ShowCpuUsage = true;
                osd.ShowCpuTemp = true;
                osd.ShowCpuClock = true;
                osd.ShowCpuPower = true;
                osd.ShowCpuFan = true;
                osd.ShowRamUsed = true;
                osd.ShowRamPct = true;
                osd.ShowNetDown = true;
                osd.ShowNetUp = true;
                osd.ShowSystemClock = true;
                osd.ShowLimitIndicators = true;
                break;

            case "benchmark":
                osd.Layout = "vertical";
                osd.ShowFps = true;
                osd.ShowOnePercentLow = true;
                osd.ShowZeroPointOnePercentLow = true;
                osd.ShowMinFps = true;
                osd.ShowAvgFps = true;
                osd.ShowMaxFps = true;
                osd.ShowPresentMode = true;
                osd.ShowFrameTimeMs = true;
                osd.ShowFrameTimeGraph = true;
                osd.GraphHeightPx = 48;
                osd.ShowGpuUsage = true;
                osd.ShowGpuTemp = true;
                osd.ShowGpuClock = false;
                osd.ShowGpuPower = true;
                osd.ShowVram = false;
                osd.ShowCpuUsage = true;
                osd.ShowCpuTemp = true;
                osd.ShowCpuClock = false;
                osd.ShowCpuPower = true;
                osd.ShowRamUsed = false;
                osd.ShowRamPct = false;
                osd.ShowNetDown = false;
                osd.ShowNetUp = false;
                osd.ShowSystemClock = false;
                break;

            default:
                osd.Preset = "compact";
                osd.Layout = "vertical";
                osd.ShowFps = true;
                osd.ShowOnePercentLow = false;
                osd.ShowZeroPointOnePercentLow = false;
                osd.ShowMinFps = false;
                osd.ShowAvgFps = false;
                osd.ShowMaxFps = false;
                osd.ShowPresentMode = false;
                osd.ShowFrameTimeMs = false;
                osd.ShowFrameTimeGraph = false;
                osd.ShowInlineBars = false;
                osd.GraphHeightPx = 32;
                osd.ShowGpuUsage = true;
                osd.ShowGpuTemp = true;
                osd.ShowGpuClock = false;
                osd.ShowGpuPower = true;
                osd.ShowVram = false;
                osd.ShowCpuUsage = true;
                osd.ShowCpuTemp = true;
                osd.ShowCpuClock = false;
                osd.ShowCpuPower = true;
                osd.ShowRamUsed = true;
                osd.ShowRamPct = true;
                osd.ShowNetDown = false;
                osd.ShowNetUp = false;
                osd.ShowBatteryPct = false;
                osd.ShowBatteryPower = false;
                osd.ShowSystemClock = false;
                break;
        }
    }

    internal void UpdateDiscoveredGamesForTesting(IEnumerable<string> games)
    {
        _detector.UpdateDiscoveredGames(games);
    }

    private void OnForegroundChanged(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (!_disposed && _cfg.GamingOsd.Enabled)
        {
            int interval = _cfg.GamingOsd.RefreshIntervalMs is 1000 or 2000 or 5000 ? _cfg.GamingOsd.RefreshIntervalMs : 1000;
            _refreshTimer?.Change(150, interval);
        }
    }

    private void EvaluateAndRender()
    {
        if (_disposed)
        {
            return;
        }

        if (!_cfg.GamingOsd.Enabled)
        {
            DetachIfNeeded(osdDisabled: true);
            PostReleaseInactiveResources();
            return;
        }

        if (_loggedSessionPid > 0 && _attachedProcessId == 0 && !IsProcessAlive(_loggedSessionPid))
        {
            Log.Info($"Gaming OSD stopped for '{_loggedSessionName}'");
            _loggedSessionPid = 0;
            _loggedSessionName = string.Empty;
        }

        (int fgPid, string fgName, bool isFullscreen, Rectangle bounds) = GetForegroundInfo();
        bool isManualTarget = false;
        if (!string.IsNullOrWhiteSpace(_cfg.GamingOsd.TargetProcessName))
        {
            string targetName = _cfg.GamingOsd.TargetProcessName.Trim();
            if (targetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                targetName = targetName[..^4];
            }

            Process[] matches = Process.GetProcessesByName(targetName);
            if (matches.Length > 0)
            {
                Process targetProc = matches[0];
                fgPid = targetProc.Id;
                fgName = targetProc.ProcessName;
                isManualTarget = true;
                if (targetProc.MainWindowHandle != IntPtr.Zero)
                {
                    bounds = GetMonitorBoundsForWindow(targetProc.MainWindowHandle, bounds);
                }
                for (int i = 0; i < matches.Length; i++)
                {
                    matches[i].Dispose();
                }
            }
        }

        bool sameAttachedGame = _attachedProcessId > 0 && fgPid == _attachedProcessId && string.Equals(AttachedProcessName, fgName, StringComparison.OrdinalIgnoreCase);
        bool isUiFramework = fgPid > 0 && IsUiFrameworkProcess(fgPid);
        bool isExclusiveFs = isFullscreen &&
            NativeMethods.SHQueryUserNotificationState(out int qunsState) == 0 &&
            qunsState == NativeMethods.QUNS_RUNNING_D3D_FULL_SCREEN;
        bool isPresenting = fgPid > 0 && !isUiFramework && (_fpsProvider.IsProcessPresenting(fgPid) || isExclusiveFs);
        bool isGame = isManualTarget || sameAttachedGame || _detector.IsGameProcess(
            fgName,
            isPresenting,
            _cfg.GamingOsd.AutoDetectInstalledGames,
            _cfg.GamingOsd.DetectFullscreen3DApps,
            _cfg.GamingOsd.IncludedProcesses,
            _cfg.GamingOsd.ExcludedProcesses);

        bool shouldShow = _cfg.GamingOsd.PreviewOnDesktop || isGame;
        if (!shouldShow)
        {
            if (_attachedProcessId > 0 && IsTransientOverlayProcess(fgName))
            {
                return;
            }
            DetachIfNeeded();
            PostHide();
            return;
        }

        if (isGame && (_attachedProcessId != fgPid || !string.Equals(AttachedProcessName, fgName, StringComparison.OrdinalIgnoreCase)))
        {
            _attachedProcessId = fgPid;
            AttachedProcessName = fgName;
            _loggedExclusiveFullscreenWarning = false;
            if (_loggedSessionPid != fgPid || !string.Equals(_loggedSessionName, fgName, StringComparison.OrdinalIgnoreCase))
            {
                if (_loggedSessionPid > 0)
                {
                    Log.Info($"Gaming OSD stopped for '{_loggedSessionName}'");
                }
                _loggedSessionPid = fgPid;
                _loggedSessionName = fgName;
                Log.Info($"Gaming OSD started for '{fgName}' ({bounds.Width}x{bounds.Height})");
            }
        }

        CheckLegacyExclusiveFullscreen(isGame);
        bool isHooked = isGame && _cfg.GamingOsd.EnableExclusiveFullscreenHook && _hookInjector.IsInjected(_attachedProcessId);

        FrameTimeSnapshot ft = _fpsProvider.GetSnapshot(fgPid > 0 ? fgPid : null);
        if (!ft.IsActive && isHooked)
        {
            ft = _hookFpsReader.ReadIfFresh(_attachedProcessId);
        }
        if (!ft.IsActive && _cfg.GamingOsd.PreviewOnDesktop && !isGame)
        {
            ft = _fpsProvider.GetSnapshot(null);
        }
        TelemetrySnapshot snap = _latestSnapshot;
        bool isRecording = _fpsProvider.IsBenchmarkRecording;
        string activeProcLabel = "Desktop";
        if (isGame)
        {
            activeProcLabel = fgName;
        }
        else if (ft.IsActive && !string.IsNullOrWhiteSpace(ft.TargetProcessName))
        {
            activeProcLabel = ft.TargetProcessName;
        }

        _uiCtx.Post(_ =>
        {
            if (_disposed)
            {
                return;
            }

            if (isHooked)
            {
                _window.HideExternalWindowOnly();
                _window.UpdateSnapshot(snap, ft, bounds, isRecording, publishToWindow: false, activeProcessName: activeProcLabel);
                return;
            }

            if (!_window.Visible)
            {
                _window.Show();
            }
            _window.UpdateSnapshot(snap, ft, bounds, isRecording, publishToWindow: true, activeProcessName: activeProcLabel);
            _window.MaintainTopMostZOrder();
        }, null);
    }

    private bool IsUiFrameworkProcess(int pid)
    {
        if (pid <= 4 || GamingOsdWindow.SkipWindowCreationForTesting)
        {
            return false;
        }

        if (_pidUiFrameworkCache.TryGetValue(pid, out bool cached))
        {
            return cached;
        }

        bool isUi = false;
        try
        {
            using Process proc = Process.GetProcessById(pid);
            foreach (ProcessModule mod in proc.Modules)
            {
                string name = mod.ModuleName;
                if (name.StartsWith("wpfgfx", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("libcef.dll", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("chrome_elf.dll", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("EmbeddedBrowserWebView.dll", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Windows.UI.Xaml.dll", StringComparison.OrdinalIgnoreCase))
                {
                    isUi = true;
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Debug(ex, $"Unable to inspect modules for PID {pid}");
        }

        if (_pidUiFrameworkCache.Count > 256)
        {
            _pidUiFrameworkCache.Clear();
        }

        _pidUiFrameworkCache[pid] = isUi;
        return isUi;
    }

    private void DetachIfNeeded(bool osdDisabled = false)
    {
        if (_attachedProcessId != 0)
        {
            _attachedProcessId = 0;
            AttachedProcessName = string.Empty;
            _loggedExclusiveFullscreenWarning = false;
        }

        if (_loggedSessionPid > 0 && (osdDisabled || !IsProcessAlive(_loggedSessionPid)))
        {
            Log.Info($"Gaming OSD stopped for '{_loggedSessionName}'");
            _loggedSessionPid = 0;
            _loggedSessionName = string.Empty;
        }
    }

    private bool IsProcessAlive(int pid)
    {
        if (GetForegroundInfoOverride is not null || GamingOsdWindow.SkipWindowCreationForTesting)
        {
            return false;
        }

        try
        {
            using Process proc = Process.GetProcessById(pid);
            return !proc.HasExited;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private void PostHide()
    {
        _uiCtx.Post(_ =>
        {
            if (!_disposed)
            {
                _window.Hide();
            }
        }, null);
    }

    private void PostReleaseInactiveResources()
    {
        _uiCtx.Post(_ =>
        {
            if (!_disposed)
            {
                _window.ReleaseInactiveResources();
            }
        }, null);
    }

    private static bool IsTransientOverlayProcess(string processName)
    {
        return processName.Equals("gameoverlayui", StringComparison.OrdinalIgnoreCase)
            || processName.Equals("gameoverlayui64", StringComparison.OrdinalIgnoreCase)
            || processName.Equals("Discord", StringComparison.OrdinalIgnoreCase)
            || processName.Equals("GameBar", StringComparison.OrdinalIgnoreCase);
    }

    private void CheckLegacyExclusiveFullscreen(bool isGame)
    {
        if (!isGame || GamingOsdWindow.SkipWindowCreationForTesting)
        {
            return;
        }

        bool isExclusiveFullscreen = NativeMethods.SHQueryUserNotificationState(out int state) == 0 &&
            state == NativeMethods.QUNS_RUNNING_D3D_FULL_SCREEN;
        if (!isExclusiveFullscreen)
        {
            return;
        }

        if (_cfg.GamingOsd.EnableExclusiveFullscreenHook && _attachedProcessId > 0)
        {
            _hookInjector.TryEnsureInjected(_attachedProcessId, AttachedProcessName);
            return;
        }

        if (_loggedExclusiveFullscreenWarning)
        {
            return;
        }

        _loggedExclusiveFullscreenWarning = true;
        Log.Warn($"Game '{AttachedProcessName}' appears to be in legacy Exclusive Fullscreen; Windows DWM hides external overlays unless Borderless / Fullscreen Windowed or Exclusive Fullscreen Hook is enabled.");
    }

    private void SyncCaptureAndTimer()
    {
        bool needCapture = _cfg.GamingOsd.Enabled;
        if (needCapture && !_fpsProvider.IsRunning)
        {
            _fpsProvider.StartCapture();
        }
        else if (!needCapture && _fpsProvider.IsRunning)
        {
            _fpsProvider.StopCapture();
        }

        if (SkipBackgroundTimersForTesting)
        {
            return;
        }

        _hookInjector.SyncVulkanImplicitLayer(needCapture && _cfg.GamingOsd.EnableExclusiveFullscreenHook);

        if (needCapture)
        {
            if (_foregroundHook == IntPtr.Zero && _winEventDelegate is not null && !GamingOsdWindow.SkipWindowCreationForTesting)
            {
                _foregroundHook = NativeMethods.SetWinEventHook(
                    NativeMethods.EVENT_SYSTEM_FOREGROUND,
                    NativeMethods.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0,
                    0,
                    NativeMethods.WINEVENT_OUTOFCONTEXT);
            }

            if (!_discoveryStarted && !GamingOsdWindow.SkipWindowCreationForTesting)
            {
                _discoveryStarted = true;
                _ = Task.Run(() =>
                {
                    HashSet<string> games = GameDiscovery.DiscoverGameProcessNames(_cfg.GamingOsd.CustomGameFolders);
                    _detector.UpdateDiscoveredGames(games);
                    Log.Info($"Found {games.Count} installed games");
                });
            }
        }
        else if (_foregroundHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        }

        int interval = _cfg.GamingOsd.RefreshIntervalMs is 1000 or 2000 or 5000 ? _cfg.GamingOsd.RefreshIntervalMs : 1000;
        if (needCapture)
        {
            _refreshTimer ??= new System.Threading.Timer(_ => EvaluateAndRender(), null, interval, interval);
            _refreshTimer.Change(interval, interval);
        }
        else
        {
            _refreshTimer?.Dispose();
            _refreshTimer = null;
        }
    }

    private (int Pid, string Name, bool IsFullscreenOrBorderless, Rectangle Bounds) GetForegroundInfo()
    {
        if (GetForegroundInfoOverride is not null)
        {
            return GetForegroundInfoOverride();
        }

        Rectangle defaultBounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return (0, string.Empty, false, defaultBounds);
        }

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        string name = string.Empty;
        if (pid > 0 && !_pidNameCache.TryGetValue(pid, out name!))
        {
            try
            {
                using Process proc = Process.GetProcessById((int)pid);
                name = proc.ProcessName;
            }
            catch (Exception ex)
            {
                Log.Debug(ex, $"Unable to resolve process name for PID {pid}");
                name = string.Empty;
            }

            if (_pidNameCache.Count > 256)
            {
                _pidNameCache.Clear();
            }

            _pidNameCache[pid] = name;
        }

        Rectangle monitorBounds = GetMonitorBoundsForWindow(hwnd, defaultBounds);
        bool isFullscreen = false;
        if (NativeMethods.GetWindowRect(hwnd, out NativeMethods.Rect wr))
        {
            int w = wr.Right - wr.Left;
            int h = wr.Bottom - wr.Top;
            isFullscreen = w >= monitorBounds.Width * 0.9 && h >= monitorBounds.Height * 0.9;
        }

        return ((int)pid, name, isFullscreen, monitorBounds);
    }

    private static Rectangle GetMonitorBoundsForWindow(IntPtr hwnd, Rectangle fallback)
    {
        IntPtr hMon = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (hMon != IntPtr.Zero)
        {
            NativeMethods.MonitorInfo mi = new() { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MonitorInfo>() };
            if (NativeMethods.GetMonitorInfo(hMon, ref mi))
            {
                return new Rectangle(
                    mi.rcMonitor.Left,
                    mi.rcMonitor.Top,
                    mi.rcMonitor.Right - mi.rcMonitor.Left,
                    mi.rcMonitor.Bottom - mi.rcMonitor.Top);
            }
        }
        return fallback;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _refreshTimer?.Dispose();
        _refreshTimer = null;

        if (_foregroundHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        }
        GC.KeepAlive(_winEventDelegate);

        _pidNameCache.Clear();
        if (_loggedSessionPid > 0)
        {
            Log.Info($"Gaming OSD stopped for '{_loggedSessionName}'");
            _loggedSessionPid = 0;
            _loggedSessionName = string.Empty;
        }
        _hookInjector.SyncVulkanImplicitLayer(false);
        _hookFpsReader.Dispose();
        _window.Dispose();
        _fpsProvider.Dispose();
    }
}