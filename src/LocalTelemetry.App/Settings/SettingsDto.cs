using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Hardware;

namespace LocalTelemetry.App.Settings;

// SettingsDto
/// <summary>Root DTO for all user-configurable settings transferred between C# and the Svelte frontend.</summary>
public sealed class SettingsDto
{
    /// <summary>Whether to launch the application on Windows login.</summary>
    public bool RunAtStartup { get; set; }

    /// <summary>Whether the system tray notification icon is visible.</summary>
    public bool ShowSystemTrayIcon { get; set; } = true;

    /// <summary>Whether to write diagnostic log output to a file.</summary>
    public bool EnableFileLogging { get; set; }

    /// <summary>System log level threshold ("Off", "Error", "Warning", "Info", "Debug").</summary>
    public string SystemLogLevel { get; set; } = "Info";

    /// <summary>Monitoring (polling) configuration.</summary>
    public MonitoringDto Monitoring { get; set; } = new();

    /// <summary>Taskbar overlay appearance and behaviour configuration.</summary>
    public OverlayDto Overlay { get; set; } = new();

    /// <summary>Threshold-based alert configuration.</summary>
    public AlertsDto Alerts { get; set; } = new();

    /// <summary>Network usage logging configuration.</summary>
    public NetUsageDto NetUsage { get; set; } = new();

    /// <summary>Update checking configuration.</summary>
    public UpdateConfigDto Updates { get; set; } = new();

    /// <summary>In-game Gaming OSD configuration.</summary>
    public GamingOsdDto GamingOsd { get; set; } = new();

    /// <summary>Active window theme identifier (e.g. "default", "dark").</summary>
    public string WindowTheme { get; set; } = "default";
}

// MonitoringDto

/// <summary>DTO for hardware monitoring polling configuration.</summary>
public sealed class MonitoringDto
{
    /// <summary>Hardware polling interval in milliseconds.</summary>
    public int IntervalMs { get; set; } = 1000;

    /// <summary>Whether to display temperatures in Fahrenheit instead of Celsius.</summary>
    public bool UseFahrenheit { get; set; }

    /// <summary>Whether to display network speeds in bits per second instead of bytes.</summary>
    public bool UseNetBits { get; set; }

    /// <summary>Preferred network interface identifier or "auto" for automatic selection.</summary>
    public string PreferredNic { get; set; } = "auto";

    /// <summary>Whether the system has a battery (laptop/tablet). Read-only - auto-detected.</summary>
    public bool HasBattery { get; set; }

    /// <summary>Whether CPU metrics are polled and displayed.</summary>
    public bool TrackCpu { get; set; } = true;

    /// <summary>Whether GPU metrics are polled and displayed.</summary>
    public bool TrackGpu { get; set; } = true;

    /// <summary>Whether RAM metrics are polled and displayed.</summary>
    public bool TrackRam { get; set; } = true;

    /// <summary>Whether network metrics are polled and displayed.</summary>
    public bool TrackNet { get; set; } = true;

    /// <summary>Whether disk I/O metrics are polled and displayed.</summary>
    public bool TrackDisk { get; set; } = true;

    /// <summary>Whether battery metrics are polled and displayed.</summary>
    public bool TrackBattery { get; set; } = true;

    /// <summary>CPU frequency mode: "average" or "max".</summary>
    public string CpuFreqMode { get; set; } = "average";
    /// <summary>CPU usage mode: "overall" or "max".</summary>
    public string CpuUsageMode { get; set; } = "overall";

    /// <summary>GPU usage source: "driver" (NVML/ADL) or "wddm" (D3DKMTQueryStatistics).</summary>
    public string GpuUsageSource { get; set; } = "driver";
    /// <summary>CPU logging level (0=off, 1=errors, 2=full).</summary>
    public int LogCpuMode { get; set; }
    /// <summary>GPU logging level (0=off, 1=errors, 2=full).</summary>
    public int LogGpuMode { get; set; }
    /// <summary>RAM logging level (0=off, 1=errors, 2=full).</summary>
    public int LogRamMode { get; set; }
    /// <summary>Network logging level (0=off, 1=errors, 2=full).</summary>
    public int LogNetMode { get; set; }
    /// <summary>Disk logging level (0=off, 1=errors, 2=full).</summary>
    public int LogDiskMode { get; set; }
    /// <summary>Battery logging level (0=off, 1=errors, 2=full).</summary>
    public int LogBatteryMode { get; set; }
}

// OverlayDto
/// <summary>DTO for taskbar overlay appearance, layout and behaviour.</summary>
public sealed class OverlayDto
{
    /// <summary>Whether the overlay is currently visible on the taskbar.</summary>
    public bool Visible { get; set; }

    /// <summary>Action to perform on double-click ("settings" or "taskmanager").</summary>
    public string DoubleClickAction { get; set; } = "settings";

    /// <summary>Overlay position relative to the taskbar ("left" or "right").</summary>
    public string Position { get; set; } = "left";

    /// <summary>Detected Windows 11 taskbar alignment ("left" or "center").</summary>
    public string TaskbarAlignment { get; set; } = "center";

    /// <summary>Horizontal offset from the chosen position edge.</summary>
    public int OffsetX { get; set; }

    /// <summary>Whether the available taskbar space is narrower than the overlay width.</summary>
    public bool TaskbarSpaceConstrained { get; set; }

    /// <summary>Measured width in pixels of the taskbar slot available for the overlay.</summary>
    public int AvailableSlotWidth { get; set; }

    /// <summary>Overlay opacity percentage (0-100).</summary>
    public int Opacity { get; set; } = 100;

    /// <summary>Display targeting mode: "primary", "all", or "custom".</summary>
    public string DisplayMode { get; set; } = "primary";

    /// <summary>List of enabled display keys when DisplayMode is "custom".</summary>
    public List<string> EnabledDisplays { get; set; } = ["primary"];

    /// <summary>List of all currently connected physical displays and their taskbar status.</summary>
    public List<DetectedDisplayDto> DetectedDisplays { get; set; } = [];

    /// <summary>DPI scale factor percentage (100 = normal).</summary>
    public int Scale { get; set; } = 100;

    /// <summary>Background color in hex (e.g. "#1c1b19").</summary>
    public string BgColor { get; set; } = "#1c1b19";

    /// <summary>Default text color for metric values in hex.</summary>
    public string TextColor { get; set; } = "#cdccca";

    /// <summary>Font size in logical pixels.</summary>
    public float FontSizePx { get; set; } = 18f;

    /// <summary>Whether the overlay font renders in bold weight.</summary>
    public bool FontBold { get; set; }

    /// <summary>color for metric labels in hex.</summary>
    public string LabelColor { get; set; } = "#FFFFFF";

    /// <summary>Per-metric value colors keyed by metric ID.</summary>
    public Dictionary<string, string> MetricColors { get; set; } = [];

    /// <summary>
    /// Per-group colors for the Appearance page group pickers ("All CPU", ...), keyed by
    /// <c>cpu</c>/<c>gpu</c>/<c>ram</c>/<c>network</c>/<c>battery</c>/<c>disk</c>.
    /// Independent of <see cref="MetricColors"/>.
    /// </summary>
    public Dictionary<string, string> GroupColors { get; set; } = [];

    /// <summary>Default vendor-brand colors for each metric, used as a fallback.</summary>
    public Dictionary<string, string> DefaultMetricColors { get; set; } = [];

    /// <summary>Whether to follow the Windows accent/theme color automatically.</summary>
    public bool FollowWindowsTheme { get; set; } = true;

    /// <summary>Active layout preset name ("default", "gaming", "compact", "micro", "thermals", "workstation", "network", "full", or "custom").</summary>
    public string LayoutPreset { get; set; } = "default";

    /// <summary>Columns of metric IDs where each column has 1 or 2 metrics.</summary>
    public List<List<string>> Columns { get; set; } = [];

    /// <summary>Set of metric IDs whose colors have been customised by the user.</summary>
    public HashSet<string> UserCustomizedMetricColors { get; set; } = [];

    /// <summary>Set of group keys whose colors have been customised by the user.</summary>
    public HashSet<string> UserCustomizedGroupColors { get; set; } = [];
}

// AlertsDto
/// <summary>Threshold alert configuration for hardware metrics.</summary>
public sealed class AlertsDto
{
    /// <summary>Master toggle for all threshold alerts.</summary>
    public bool Enabled { get; set; }

    // Per-metric toggles
    /// <summary>Enable alert when CPU temperature exceeds <see cref="CpuTempMaxC"/>.</summary>
    public bool AlertCpuTemp { get; set; }

    /// <summary>Enable alert when GPU temperature exceeds <see cref="GpuTempMaxC"/>.</summary>
    public bool AlertGpuTemp { get; set; }

    /// <summary>Enable alert when CPU usage exceeds <see cref="CpuUsageMaxPct"/>.</summary>
    public bool AlertCpuUsage { get; set; }

    /// <summary>Enable alert when RAM usage exceeds <see cref="RamUsageMaxPct"/>.</summary>
    public bool AlertRamUsage { get; set; }

    /// <summary>Enable alert when GPU usage exceeds <see cref="GpuUsageMaxPct"/>.</summary>
    public bool AlertGpuUsage { get; set; }

    /// <summary>Enable alert when GPU VRAM usage exceeds <see cref="GpuVramMaxMb"/>.</summary>
    public bool AlertGpuVram { get; set; }

    /// <summary>Enable alert when battery level falls below <see cref="BatteryLowPct"/>.</summary>
    public bool AlertBatteryLow { get; set; }

    /// <summary>Alert when CPU frequency drops below <see cref="CpuFreqMinMhz"/> (throttling).</summary>
    public bool AlertCpuFreq { get; set; }

    /// <summary>Alert when CPU package power exceeds <see cref="CpuPowerMaxW"/>.</summary>
    public bool AlertCpuPower { get; set; }

    /// <summary>Alert when GPU frequency drops below <see cref="GpuFreqMinMhz"/> (throttling).</summary>
    public bool AlertGpuFreq { get; set; }

    /// <summary>Alert when GPU power exceeds <see cref="GpuPowerMaxW"/>.</summary>
    public bool AlertGpuPower { get; set; }

    /// <summary>Alert when discrete GPU processes stay active while on battery.</summary>
    public bool AlertGpuAwakeOnBattery { get; set; }

    /// <summary>Alert when today's network usage exceeds <see cref="NetDailyMaxGb"/>.</summary>
    public bool AlertNetDaily { get; set; }

    /// <summary>Alert when current month's network usage exceeds <see cref="NetMonthlyMaxGb"/>.</summary>
    public bool AlertNetMonthly { get; set; }

    /// <summary>Alert when any disk temperature exceeds <see cref="DiskTempMaxC"/>.</summary>
    public bool AlertDiskTemp { get; set; }

    // Thresholds
    /// <summary>CPU usage threshold (percent) above which an alert fires.</summary>
    public float CpuUsageMaxPct { get; set; } = 90;

    /// <summary>RAM usage threshold (percent) above which an alert fires.</summary>
    public float RamUsageMaxPct { get; set; } = 90;

    /// <summary>GPU usage threshold (percent) above which an alert fires.</summary>
    public float GpuUsageMaxPct { get; set; } = 95;

    /// <summary>GPU VRAM usage threshold (MB) above which an alert fires.</summary>
    public float GpuVramMaxMb { get; set; } = 6000;

    /// <summary>CPU temperature threshold (°C) above which an alert fires.</summary>
    public float CpuTempMaxC { get; set; } = 90;

    /// <summary>GPU temperature threshold (°C) above which an alert fires.</summary>
    public float GpuTempMaxC { get; set; } = 90;

    /// <summary>Maximum disk temperature (°C) before alert fires.</summary>
    public float DiskTempMaxC { get; set; } = 70;

    /// <summary>Battery level threshold (percent) below which an alert fires.</summary>
    public float BatteryLowPct { get; set; } = 20;

    /// <summary>CPU frequency threshold (MHz) - alert fires when below this value.</summary>
    public float CpuFreqMinMhz { get; set; } = 800;

    /// <summary>CPU package power threshold (watts) above which an alert fires.</summary>
    public float CpuPowerMaxW { get; set; } = 65;

    /// <summary>GPU frequency threshold (MHz) - alert fires when below this value.</summary>
    public float GpuFreqMinMhz { get; set; } = 300;

    /// <summary>GPU power threshold (watts) above which an alert fires.</summary>
    public float GpuPowerMaxW { get; set; } = 150;

    /// <summary>Daily network usage threshold (GB) above which an alert fires.</summary>
    public float NetDailyMaxGb { get; set; } = 50;

    /// <summary>Monthly network usage threshold (GB) above which an alert fires.</summary>
    public float NetMonthlyMaxGb { get; set; } = 1000;

    // Actions
    /// <summary>Whether to show a Windows toast notification on alert.</summary>
    public bool ShowToastNotif { get; set; } = true;

    /// <summary>Whether to flash the overlay briefly on alert.</summary>
    public bool FlashOverlay { get; set; } = true;

    /// <summary>Consecutive seconds a metric must continuously breach threshold before triggering alerts.</summary>
    public int SustainedSecs { get; set; } = 3;

    /// <summary>Minimum seconds between repeated alerts for the same metric.</summary>
    public int CooldownSecs { get; set; } = 30;

    /// <summary>When true, alerts fire only once per app session (cooldown is ignored).</summary>
    public bool FireOncePerSession { get; set; }
}

// NetUsageDto
/// <summary>DTO for network usage logging configuration.</summary>
public sealed class NetUsageDto
{
    /// <summary>Whether network usage history logging is enabled.</summary>
    public bool Enabled { get; set; } = true;
}

// UpdateConfigDto
/// <summary>DTO for update checking configuration.</summary>
public sealed class UpdateConfigDto
{
    /// <summary>Update check frequency ("weekly", "monthly", or "manual").</summary>
    public string CheckFrequency { get; set; } = "manual";

    /// <summary>Whether to include pre-release and Release Candidate (RC) builds.</summary>
    public bool IncludePrereleases { get; set; } = UpdateConfig.DefaultIncludePrereleases;
}

// DetectedDisplayDto
/// <summary>Information about a detected display monitor for settings display selection.</summary>
public sealed class DetectedDisplayDto
{
    /// <summary>Display identifier ("primary", "display_2", etc.).</summary>
    public string Id { get; set; } = "primary";

    /// <summary>Display friendly label (e.g. "Display 1 (Primary - 2048 x 1280)").</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Whether this is the primary Windows display.</summary>
    public bool IsPrimary { get; set; }

    /// <summary>Whether a valid Windows taskbar exists on this display.</summary>
    public bool HasTaskbar { get; set; }
}

// GamingOsdDto
/// <summary>DTO for in-game On-Screen Display (OSD) configuration.</summary>
public sealed class GamingOsdDto
{
    /// <summary>Whether the On-Screen Display (OSD) is enabled.</summary>
    public bool Enabled { get; set; }

    /// <summary>Whether to show the OSD automatically when a game is active.</summary>
    public bool AutoShowInGames { get; set; } = true;

    /// <summary>Whether to show the OSD on the desktop for live previewing.</summary>
    public bool PreviewOnDesktop { get; set; }

    /// <summary>Active preset ("minimal", "compact", "enthusiast", "benchmark", or "custom").</summary>
    public string Preset { get; set; } = "compact";

    /// <summary>Independent OSD refresh interval in milliseconds (250, 500, or 1000).</summary>
    public int RefreshIntervalMs { get; set; } = 1000;

    /// <summary>Optional specific target process name (empty = Auto Foreground).</summary>
    public string TargetProcessName { get; set; } = string.Empty;

    /// <summary>Whether to auto-discover installed games.</summary>
    public bool AutoDetectInstalledGames { get; set; } = true;

    /// <summary>Whether to detect unknown fullscreen/borderless 3D apps.</summary>
    public bool DetectFullscreen3DApps { get; set; } = true;

    /// <summary>Custom user-specified directories to scan for game executables.</summary>
    public List<string> CustomGameFolders { get; set; } = [];

    /// <summary>Process names explicitly included for OSD display.</summary>
    public List<string> IncludedProcesses { get; set; } = [];

    /// <summary>Process names explicitly excluded from OSD display.</summary>
    public List<string> ExcludedProcesses { get; set; } = [];

    /// <summary>Screen corner placement ("top-left", "top-right", "bottom-left", "bottom-right").</summary>
    public string Corner { get; set; } = "top-left";

    /// <summary>Horizontal offset in pixels from the chosen corner.</summary>
    public int OffsetX { get; set; }

    /// <summary>Vertical offset in pixels from the chosen corner.</summary>
    public int OffsetY { get; set; }

    /// <summary>Layout direction ("vertical", "horizontal", or "compact-grid").</summary>
    public string Layout { get; set; } = "vertical";

    /// <summary>UI scale factor (0.75 to 1.75).</summary>
    public float Scale { get; set; } = 1.0f;

    /// <summary>Card internal padding in pixels (0 to 24).</summary>
    public int PaddingPx { get; set; }

    /// <summary>Card corner radius in pixels.</summary>
    public int CornerRadiusPx { get; set; } = 8;

    /// <summary>OSD font family name.</summary>
    public string FontFamily { get; set; } = "Segoe UI";

    /// <summary>Optional path to an imported custom .ttf or .otf font file.</summary>
    public string CustomFontPath { get; set; } = string.Empty;

    /// <summary>Base font size in points.</summary>
    public float FontSizePt { get; set; } = 11.0f;

    /// <summary>Whether to render OSD text in bold.</summary>
    public bool FontBold { get; set; } = true;

    /// <summary>Whether to draw a crisp drop shadow behind OSD text.</summary>
    public bool TextShadow { get; set; } = true;

    /// <summary>Background hex color.</summary>
    public string BackgroundColor { get; set; } = "#0E1117";

    /// <summary>Background opacity (0.0 to 1.0).</summary>
    public float BackgroundOpacity { get; set; }

    /// <summary>Card border opacity (0.0 to 1.0).</summary>
    public float BorderOpacity { get; set; }

    /// <summary>Metric label hex color.</summary>
    public string LabelColor { get; set; } = "#FFFFFF";

    /// <summary>Default metric value hex color.</summary>
    public string ValueColor { get; set; } = "#E2E8F0";

    /// <summary>Optional per-group OSD color overrides.</summary>
    public Dictionary<string, string> GroupColors { get; set; } = [];

    /// <summary>Global toggle hotkey string (e.g. "Ctrl+Shift+O").</summary>
    public string ToggleHotkey { get; set; } = "Ctrl+Shift+O";

    /// <summary>Global preset-cycle hotkey string (e.g. "Ctrl+Shift+P").</summary>
    public string CyclePresetHotkey { get; set; } = "Ctrl+Shift+P";

    /// <summary>Global reset-stats hotkey string (e.g. "Ctrl+Shift+R").</summary>
    public string ResetStatsHotkey { get; set; } = "Ctrl+Shift+R";

    /// <summary>Global toggle-benchmark-recording hotkey string (e.g. "Ctrl+Shift+B").</summary>
    public string ToggleBenchmarkHotkey { get; set; } = "Ctrl+Shift+B";

    /// <summary>Whether to dynamically color-code temperatures, load, and FPS dips.</summary>
    public bool UseThresholdColors { get; set; } = true;

    /// <summary>FPS value below which the warning color is used.</summary>
    public int FpsWarningThreshold { get; set; } = 40;

    /// <summary>FPS value below which the critical color is used.</summary>
    public int FpsCriticalThreshold { get; set; } = 30;

    /// <summary>Threshold color for good values.</summary>
    public string ThresholdGoodColor { get; set; } = "#4ADE80";

    /// <summary>Threshold color for warning values.</summary>
    public string ThresholdWarningColor { get; set; } = "#FACC15";

    /// <summary>Threshold color for critical values.</summary>
    public string ThresholdCriticalColor { get; set; } = "#F87171";

    /// <summary>Whether to display the active target process name in the OSD.</summary>
    public bool ShowTargetProcess { get; set; }

    /// <summary>Whether to draw compact inline progress bars for percentage metrics.</summary>
    public bool ShowInlineBars { get; set; }

    /// <summary>Whether to display current FPS.</summary>
    public bool ShowFps { get; set; } = true;

    /// <summary>Whether to display 1% Low FPS.</summary>
    public bool ShowOnePercentLow { get; set; }

    /// <summary>Whether to display 0.1% Low FPS.</summary>
    public bool ShowZeroPointOnePercentLow { get; set; }

    /// <summary>Whether to display session Min FPS.</summary>
    public bool ShowMinFps { get; set; }

    /// <summary>Whether to display session Avg FPS.</summary>
    public bool ShowAvgFps { get; set; }

    /// <summary>Whether to display session Max FPS.</summary>
    public bool ShowMaxFps { get; set; }

    /// <summary>Whether to display the active graphics presentation API.</summary>
    public bool ShowPresentMode { get; set; }

    /// <summary>Whether to display average frame time in milliseconds.</summary>
    public bool ShowFrameTimeMs { get; set; }

    /// <summary>Whether to display the real-time frame-time sparkline graph.</summary>
    public bool ShowFrameTimeGraph { get; set; }

    /// <summary>Frame-time sparkline height in pixels.</summary>
    public int GraphHeightPx { get; set; } = 32;

    /// <summary>Whether to draw a shaded background behind the frame-time sparkline.</summary>
    public bool ShowGraphBackground { get; set; } = true;

    /// <summary>Frame-time sparkline line hex color.</summary>
    public string GraphColor { get; set; } = "#4ADE80";

    /// <summary>Frame-time sparkline background hex color.</summary>
    public string GraphBackgroundColor { get; set; } = "#000000";

    /// <summary>Whether to display GPU core utilization percentage.</summary>
    public bool ShowGpuUsage { get; set; } = true;

    /// <summary>Whether to display GPU temperature.</summary>
    public bool ShowGpuTemp { get; set; } = true;

    /// <summary>Whether to display GPU core clock frequency.</summary>
    public bool ShowGpuClock { get; set; }

    /// <summary>Whether to display GPU memory clock frequency.</summary>
    public bool ShowGpuMemClock { get; set; }

    /// <summary>Whether to display GPU power draw in watts.</summary>
    public bool ShowGpuPower { get; set; } = true;

    /// <summary>Whether to display GPU VRAM usage in GB/MB.</summary>
    public bool ShowVram { get; set; }

    /// <summary>Whether to display GPU VRAM usage percentage.</summary>
    public bool ShowVramPct { get; set; }

    /// <summary>Whether to display GPU fan speed in RPM.</summary>
    public bool ShowGpuFan { get; set; }

    /// <summary>Whether to display GPU fan speed percentage.</summary>
    public bool ShowGpuFanPct { get; set; }

    /// <summary>Whether to display CPU total utilization percentage.</summary>
    public bool ShowCpuUsage { get; set; } = true;

    /// <summary>Whether to display CPU package temperature.</summary>
    public bool ShowCpuTemp { get; set; } = true;

    /// <summary>Whether to display CPU frequency in GHz.</summary>
    public bool ShowCpuClock { get; set; }

    /// <summary>Whether to display CPU package power draw in watts.</summary>
    public bool ShowCpuPower { get; set; } = true;

    /// <summary>Whether to display CPU fan speed in RPM.</summary>
    public bool ShowCpuFan { get; set; }

    /// <summary>Whether to display system RAM used in GB.</summary>
    public bool ShowRamUsed { get; set; } = true;

    /// <summary>Whether to display system RAM utilization percentage.</summary>
    public bool ShowRamPct { get; set; } = true;

    /// <summary>Whether to display Windows commit charge (RAM + pagefile) used in GB.</summary>
    public bool ShowCommitUsed { get; set; }

    /// <summary>Whether to display disk read/write throughput in MB/s.</summary>
    public bool ShowDiskIo { get; set; }

    /// <summary>Whether to display primary/hottest storage drive temperature.</summary>
    public bool ShowDiskTemp { get; set; }

    /// <summary>Whether to display network download rate.</summary>
    public bool ShowNetDown { get; set; }

    /// <summary>Whether to display network upload rate.</summary>
    public bool ShowNetUp { get; set; }

    /// <summary>Whether to display battery percentage.</summary>
    public bool ShowBatteryPct { get; set; }

    /// <summary>Whether to display battery charge/discharge wattage.</summary>
    public bool ShowBatteryPower { get; set; }

    /// <summary>Whether to display the current system clock.</summary>
    public bool ShowSystemClock { get; set; }

    /// <summary>Clock format: "system", "24h", or "12h".</summary>
    public string ClockFormat { get; set; } = "system";

    /// <summary>Whether to display short hardware model names instead of generic GPU/CPU/RAM labels.</summary>
    public bool ShowHardwareNames { get; set; }

    /// <summary>Whether to display CPU/GPU thermal, power, and voltage throttle indicators.</summary>
    public bool ShowLimitIndicators { get; set; }

    /// <summary>Whether to inject <c>LocalTelemetry.OsdHook.dll</c> into Exclusive Fullscreen games (experimental).</summary>
    public bool EnableExclusiveFullscreenHook { get; set; }

    /// <summary>Whether to exclude the OSD from screenshots and screen capture.</summary>
    public bool HideFromScreenshots { get; set; }

    /// <summary>User-saved custom OSD presets keyed by preset name.</summary>
    public Dictionary<string, GamingOsdPresetProfile> SavedPresets { get; set; } = [];

    /// <summary>Per-game OSD preset overrides keyed by process name.</summary>
    public Dictionary<string, string> PerGamePresets { get; set; } = [];

    /// <summary>Ordered list of preset keys cycled by the preset hotkey.</summary>
    public List<string> HotkeyCyclePresets { get; set; } = [];
}

// SettingsDtoMapping
/// <summary>Static mapping methods for converting between <see cref="AppSettings"/> and <see cref="SettingsDto"/>.</summary>
public static class SettingsDtoMapping
{
    /// <summary>Converts an <see cref="AppSettings"/> domain object into a <see cref="SettingsDto"/> for the frontend.</summary>
    /// <param name="src">The source application settings.</param>
    /// <param name="isSpaceConstrained">Whether the available taskbar space is narrower than the overlay.</param>
    /// <param name="availableSlotWidth">Measured width in pixels of the available taskbar slot.</param>
    /// <returns>A new DTO populated from the source settings.</returns>
    public static SettingsDto ToDto(AppSettings src, bool isSpaceConstrained = false, int availableSlotWidth = 0)
    {
        return new SettingsDto
        {
            RunAtStartup = src.RunAtStartup,
            ShowSystemTrayIcon = src.ShowSystemTrayIcon,
            EnableFileLogging = src.EnableFileLogging,
            SystemLogLevel = string.IsNullOrEmpty(src.SystemLogLevel) ? "Info" : src.SystemLogLevel,
            Monitoring = new MonitoringDto
            {
                IntervalMs = src.Monitoring.PollIntervalMs,
                UseFahrenheit = src.Monitoring.UseFahrenheit,
                UseNetBits = src.Monitoring.UseNetBits,
                PreferredNic = string.IsNullOrEmpty(src.Monitoring.PreferredNic)
                    ? "auto" : src.Monitoring.PreferredNic,
                TrackCpu = src.Monitoring.EnableCpu,
                TrackGpu = src.Monitoring.EnableGpu,
                TrackRam = src.Monitoring.EnableRam,
                TrackNet = src.Monitoring.EnableNet,
                TrackDisk = src.Monitoring.EnableDisk,
                TrackBattery = src.Monitoring.EnableBattery,
                HasBattery = SystemInfo.HasBattery(),
                CpuFreqMode = src.Monitoring.CpuFreqMode,
                CpuUsageMode = src.Monitoring.CpuUsageMode,
                GpuUsageSource = src.Monitoring.GpuUsageSource,
                LogCpuMode = src.Monitoring.LogCpuMode,
                LogGpuMode = src.Monitoring.LogGpuMode,
                LogRamMode = src.Monitoring.LogRamMode,
                LogNetMode = src.Monitoring.LogNetMode,
                LogDiskMode = src.Monitoring.LogDiskMode,
                LogBatteryMode = src.Monitoring.LogBatteryMode,
            },
            Overlay = new OverlayDto
            {
                Visible = src.Overlay.Visible,
                DoubleClickAction = src.Overlay.DoubleClickAction,
                Position = MapPlacementToPosition(src.Overlay.Placement),
                TaskbarAlignment = Win32.TaskbarEmbedder.IsTaskbarCentered() ? "center" : "left",
                OffsetX = src.Overlay.PlacementOffset,
                Opacity = src.Overlay.Opacity,
                Scale = src.Overlay.ScalePct,
                FontSizePx = src.Overlay.FontSizePx,
                FontBold = src.Overlay.FontBold,
                LabelColor = src.Overlay.LabelColor,
                BgColor = src.Overlay.BgColor,
                TextColor = src.Overlay.ValueColor,
                MetricColors = [with(src.Overlay.MetricColors)],
                GroupColors = [with(src.Overlay.GroupColors)],
                DefaultMetricColors = [with(src.Overlay.DefaultMetricColors)],
                FollowWindowsTheme = src.Overlay.FollowWindowsTheme,
                UserCustomizedMetricColors = [.. src.Overlay.UserCustomizedMetricColors],
                UserCustomizedGroupColors = [.. src.Overlay.UserCustomizedGroupColors],
                LayoutPreset = src.Overlay.LayoutPreset,
                Columns = [.. src.Overlay.Columns.Select(c => new List<string>(c))],
                DisplayMode = src.Overlay.DisplayMode ?? PrimaryDisplayId,
                EnabledDisplays = src.Overlay.EnabledDisplays is { Count: > 0 } ? [.. src.Overlay.EnabledDisplays] : [PrimaryDisplayId],
                DetectedDisplays = [.. Win32.DisplayInfo.EnumerateDisplays().Select(d => new DetectedDisplayDto
                {
                    Id = d.Id,
                    Name = d.FriendlyName,
                    IsPrimary = d.IsPrimary,
                    HasTaskbar = d.HasTaskbar
                })],
                TaskbarSpaceConstrained = isSpaceConstrained,
                AvailableSlotWidth = availableSlotWidth,
            },
            Alerts = new AlertsDto
            {
                Enabled = src.Alerts.Enabled,
                AlertCpuTemp = src.Alerts.AlertCpuTemp,
                AlertGpuTemp = src.Alerts.AlertGpuTemp,
                AlertCpuUsage = src.Alerts.AlertCpuUsage,
                AlertRamUsage = src.Alerts.AlertRamUsage,
                AlertGpuUsage = src.Alerts.AlertGpuUsage,
                AlertGpuVram = src.Alerts.AlertGpuVram,
                AlertBatteryLow = src.Alerts.AlertBatteryLow,
                AlertCpuFreq = src.Alerts.AlertCpuFreq,
                AlertCpuPower = src.Alerts.AlertCpuPower,
                AlertGpuFreq = src.Alerts.AlertGpuFreq,
                AlertGpuPower = src.Alerts.AlertGpuPower,
                AlertGpuAwakeOnBattery = src.Alerts.AlertGpuAwakeOnBattery,
                AlertNetDaily = src.Alerts.AlertNetDaily,
                AlertNetMonthly = src.Alerts.AlertNetMonthly,
                AlertDiskTemp = src.Alerts.AlertDiskTemp,
                CpuUsageMaxPct = src.Alerts.CpuUsageMaxPct,
                RamUsageMaxPct = src.Alerts.RamUsageMaxPct,
                GpuUsageMaxPct = src.Alerts.GpuUsageMaxPct,
                GpuVramMaxMb = src.Alerts.GpuVramMaxMb,
                CpuTempMaxC = src.Alerts.CpuTempMaxC,
                GpuTempMaxC = src.Alerts.GpuTempMaxC,
                DiskTempMaxC = src.Alerts.DiskTempMaxC,
                BatteryLowPct = src.Alerts.BatteryLowPct,
                CpuFreqMinMhz = src.Alerts.CpuFreqMinMhz,
                CpuPowerMaxW = src.Alerts.CpuPowerMaxW,
                GpuFreqMinMhz = src.Alerts.GpuFreqMinMhz,
                GpuPowerMaxW = src.Alerts.GpuPowerMaxW,
                NetDailyMaxGb = src.Alerts.NetDailyMaxGb,
                NetMonthlyMaxGb = src.Alerts.NetMonthlyMaxGb,
                ShowToastNotif = src.Alerts.ShowToastNotif,
                FlashOverlay = src.Alerts.FlashOverlay,
                SustainedSecs = src.Alerts.SustainedSecs,
                CooldownSecs = src.Alerts.CooldownSecs,
                FireOncePerSession = src.Alerts.FireOncePerSession,
            },
            NetUsage = new NetUsageDto
            {
                Enabled = src.NetUsage.Enabled,
            },
            Updates = new UpdateConfigDto
            {
                CheckFrequency = src.Updates.CheckFrequency,
                IncludePrereleases = src.Updates.IncludePrereleases,
            },
            GamingOsd = new GamingOsdDto
            {
                Enabled = src.GamingOsd.Enabled,
                AutoShowInGames = src.GamingOsd.AutoShowInGames,
                PreviewOnDesktop = src.GamingOsd.PreviewOnDesktop,
                Preset = src.GamingOsd.Preset,
                RefreshIntervalMs = src.GamingOsd.RefreshIntervalMs,
                TargetProcessName = src.GamingOsd.TargetProcessName,
                AutoDetectInstalledGames = src.GamingOsd.AutoDetectInstalledGames,
                DetectFullscreen3DApps = src.GamingOsd.DetectFullscreen3DApps,
                CustomGameFolders = [.. src.GamingOsd.CustomGameFolders],
                IncludedProcesses = [.. src.GamingOsd.IncludedProcesses],
                ExcludedProcesses = [.. src.GamingOsd.ExcludedProcesses],
                Corner = src.GamingOsd.Corner,
                OffsetX = src.GamingOsd.OffsetX,
                OffsetY = src.GamingOsd.OffsetY,
                Layout = src.GamingOsd.Layout,
                Scale = src.GamingOsd.Scale,
                PaddingPx = src.GamingOsd.PaddingPx,
                CornerRadiusPx = src.GamingOsd.CornerRadiusPx,
                FontFamily = src.GamingOsd.FontFamily,
                CustomFontPath = src.GamingOsd.CustomFontPath,
                FontSizePt = src.GamingOsd.FontSizePt,
                FontBold = src.GamingOsd.FontBold,
                TextShadow = src.GamingOsd.TextShadow,
                BackgroundColor = src.GamingOsd.BackgroundColor,
                BackgroundOpacity = src.GamingOsd.BackgroundOpacity,
                BorderOpacity = src.GamingOsd.BorderOpacity,
                LabelColor = src.GamingOsd.LabelColor,
                ValueColor = src.GamingOsd.ValueColor,
                GroupColors = new Dictionary<string, string>(src.GamingOsd.GroupColors, StringComparer.OrdinalIgnoreCase),
                ToggleHotkey = src.GamingOsd.ToggleHotkey,
                CyclePresetHotkey = src.GamingOsd.CyclePresetHotkey,
                ResetStatsHotkey = src.GamingOsd.ResetStatsHotkey,
                ToggleBenchmarkHotkey = src.GamingOsd.ToggleBenchmarkHotkey,
                UseThresholdColors = src.GamingOsd.UseThresholdColors,
                FpsWarningThreshold = src.GamingOsd.FpsWarningThreshold,
                FpsCriticalThreshold = src.GamingOsd.FpsCriticalThreshold,
                ThresholdGoodColor = src.GamingOsd.ThresholdGoodColor,
                ThresholdWarningColor = src.GamingOsd.ThresholdWarningColor,
                ThresholdCriticalColor = src.GamingOsd.ThresholdCriticalColor,
                ShowTargetProcess = src.GamingOsd.ShowTargetProcess,
                ShowInlineBars = src.GamingOsd.ShowInlineBars,
                ShowFps = src.GamingOsd.ShowFps,
                ShowOnePercentLow = src.GamingOsd.ShowOnePercentLow,
                ShowZeroPointOnePercentLow = src.GamingOsd.ShowZeroPointOnePercentLow,
                ShowMinFps = src.GamingOsd.ShowMinFps,
                ShowAvgFps = src.GamingOsd.ShowAvgFps,
                ShowMaxFps = src.GamingOsd.ShowMaxFps,
                ShowPresentMode = src.GamingOsd.ShowPresentMode,
                ShowFrameTimeMs = src.GamingOsd.ShowFrameTimeMs,
                ShowFrameTimeGraph = src.GamingOsd.ShowFrameTimeGraph,
                GraphHeightPx = src.GamingOsd.GraphHeightPx,
                ShowGraphBackground = src.GamingOsd.ShowGraphBackground,
                GraphColor = src.GamingOsd.GraphColor,
                GraphBackgroundColor = src.GamingOsd.GraphBackgroundColor,
                ShowGpuUsage = src.GamingOsd.ShowGpuUsage,
                ShowGpuTemp = src.GamingOsd.ShowGpuTemp,
                ShowGpuClock = src.GamingOsd.ShowGpuClock,
                ShowGpuMemClock = src.GamingOsd.ShowGpuMemClock,
                ShowGpuPower = src.GamingOsd.ShowGpuPower,
                ShowVram = src.GamingOsd.ShowVram,
                ShowVramPct = src.GamingOsd.ShowVramPct,
                ShowGpuFan = src.GamingOsd.ShowGpuFan,
                ShowGpuFanPct = src.GamingOsd.ShowGpuFanPct,
                ShowCpuUsage = src.GamingOsd.ShowCpuUsage,
                ShowCpuTemp = src.GamingOsd.ShowCpuTemp,
                ShowCpuClock = src.GamingOsd.ShowCpuClock,
                ShowCpuPower = src.GamingOsd.ShowCpuPower,
                ShowCpuFan = src.GamingOsd.ShowCpuFan,
                ShowRamUsed = src.GamingOsd.ShowRamUsed,
                ShowRamPct = src.GamingOsd.ShowRamPct,
                ShowCommitUsed = src.GamingOsd.ShowCommitUsed,
                ShowDiskIo = src.GamingOsd.ShowDiskIo,
                ShowDiskTemp = src.GamingOsd.ShowDiskTemp,
                ShowNetDown = src.GamingOsd.ShowNetDown,
                ShowNetUp = src.GamingOsd.ShowNetUp,
                ShowBatteryPct = src.GamingOsd.ShowBatteryPct,
                ShowBatteryPower = src.GamingOsd.ShowBatteryPower,
                ShowSystemClock = src.GamingOsd.ShowSystemClock,
                ClockFormat = src.GamingOsd.ClockFormat,
                ShowHardwareNames = src.GamingOsd.ShowHardwareNames,
                ShowLimitIndicators = src.GamingOsd.ShowLimitIndicators,
                EnableExclusiveFullscreenHook = src.GamingOsd.EnableExclusiveFullscreenHook,
                HideFromScreenshots = src.GamingOsd.HideFromScreenshots,
                SavedPresets = new Dictionary<string, GamingOsdPresetProfile>(src.GamingOsd.SavedPresets, StringComparer.OrdinalIgnoreCase),
                PerGamePresets = new Dictionary<string, string>(src.GamingOsd.PerGamePresets, StringComparer.OrdinalIgnoreCase),
                HotkeyCyclePresets = [.. src.GamingOsd.HotkeyCyclePresets],
            },
            WindowTheme = src.WindowTheme,
        };
    }

    private const string PrimaryDisplayId = "primary";

    /// <summary>Applies values from a <see cref="SettingsDto"/> onto an <see cref="AppSettings"/> domain object.</summary>
    /// <param name="settings">The target application settings to update.</param>
    /// <param name="dto">The source DTO received from the frontend.</param>
    public static void ApplyTo(AppSettings settings, SettingsDto dto)
    {
        settings.RunAtStartup = dto.RunAtStartup;
        settings.ShowSystemTrayIcon = dto.ShowSystemTrayIcon;
        settings.EnableFileLogging = dto.EnableFileLogging;
        settings.SystemLogLevel = string.IsNullOrEmpty(dto.SystemLogLevel) ? "Info" : dto.SystemLogLevel;

        ApplyMonitoringSettings(settings.Monitoring, dto.Monitoring);
        ApplyOverlaySettings(settings, dto.Overlay);
        ApplyAlertSettings(settings.Alerts, dto.Alerts);

        settings.NetUsage.Enabled = dto.NetUsage.Enabled;
        ApplyUpdateSettings(settings.Updates, dto.Updates);
        ApplyGamingOsdSettings(settings.GamingOsd, dto.GamingOsd);
        settings.WindowTheme = dto.WindowTheme;
    }

    private static void ApplyMonitoringSettings(MonitoringConfig cfg, MonitoringDto dto)
    {
        cfg.PollIntervalMs = Math.Max(1000, dto.IntervalMs);
        cfg.UseFahrenheit = dto.UseFahrenheit;
        cfg.UseNetBits = dto.UseNetBits;
        cfg.PreferredNic = !string.IsNullOrEmpty(dto.PreferredNic) ? dto.PreferredNic : "auto";
        cfg.EnableCpu = dto.TrackCpu;
        cfg.EnableGpu = dto.TrackGpu;
        cfg.EnableRam = dto.TrackRam;
        cfg.EnableNet = dto.TrackNet;
        cfg.EnableDisk = dto.TrackDisk;
        cfg.EnableBattery = dto.TrackBattery;
        cfg.CpuFreqMode = dto.CpuFreqMode;
        cfg.CpuUsageMode = dto.CpuUsageMode;
        cfg.GpuUsageSource = dto.GpuUsageSource;
        cfg.LogCpuMode = dto.LogCpuMode;
        cfg.LogGpuMode = dto.LogGpuMode;
        cfg.LogRamMode = dto.LogRamMode;
        cfg.LogNetMode = dto.LogNetMode;
        cfg.LogDiskMode = dto.LogDiskMode;
        cfg.LogBatteryMode = dto.LogBatteryMode;
    }

    private static void ApplyOverlaySettings(AppSettings settings, OverlayDto dto)
    {
        settings.Overlay.Visible = dto.Visible;
        if (!settings.ShowSystemTrayIcon && !settings.Overlay.Visible)
        {
            settings.ShowSystemTrayIcon = true;
            Log.Warn("Cannot disable both System Tray Icon and Overlay. Retaining System Tray Icon to prevent lockout.");
        }
        settings.Overlay.DoubleClickAction = string.IsNullOrEmpty(dto.DoubleClickAction)
            ? "settings" : dto.DoubleClickAction;
        settings.Overlay.Placement = MapPositionToPlacement(dto.Position);
        settings.Overlay.PlacementOffset = dto.OffsetX;
        settings.Overlay.Opacity = dto.Opacity;
        settings.Overlay.ScalePct = dto.Scale;
        settings.Overlay.FontSizePx = dto.FontSizePx;
        settings.Overlay.FontBold = dto.FontBold;
        settings.Overlay.LabelColor = dto.LabelColor;
        settings.Overlay.BgColor = dto.BgColor;
        settings.Overlay.ValueColor = dto.TextColor;
        if (dto.MetricColors is { Count: > 0 })
        {
            settings.Overlay.MetricColors = [with(dto.MetricColors)];
        }

        if (dto.GroupColors is { Count: > 0 })
        {
            settings.Overlay.GroupColors = [with(dto.GroupColors)];
        }

        settings.Overlay.FollowWindowsTheme = dto.FollowWindowsTheme;
        settings.Overlay.UserCustomizedMetricColors = dto.UserCustomizedMetricColors is { Count: > 0 }
            ? [.. dto.UserCustomizedMetricColors] : [];
        settings.Overlay.UserCustomizedGroupColors = dto.UserCustomizedGroupColors is { Count: > 0 }
            ? [.. dto.UserCustomizedGroupColors] : [];
        settings.Overlay.DefaultMetricColors = dto.DefaultMetricColors is { Count: > 0 }
            ? new(dto.DefaultMetricColors)
            : [];
        if (!string.IsNullOrWhiteSpace(dto.LayoutPreset))
        {
            settings.Overlay.LayoutPreset = dto.LayoutPreset;
        }

        settings.Overlay.Columns = [.. dto.Columns?.Select(c => new List<string>(c)) ?? []];
        settings.Overlay.DisplayMode = string.IsNullOrEmpty(dto.DisplayMode) ? PrimaryDisplayId : dto.DisplayMode;
        settings.Overlay.EnabledDisplays = dto.EnabledDisplays is { Count: > 0 }
            ? [.. dto.EnabledDisplays]
            : [PrimaryDisplayId];
    }

    private static void ApplyAlertSettings(AlertConfig cfg, AlertsDto dto)
    {
        cfg.Enabled = dto.Enabled;
        cfg.AlertCpuTemp = dto.AlertCpuTemp;
        cfg.AlertGpuTemp = dto.AlertGpuTemp;
        cfg.AlertCpuUsage = dto.AlertCpuUsage;
        cfg.AlertRamUsage = dto.AlertRamUsage;
        cfg.AlertGpuUsage = dto.AlertGpuUsage;
        cfg.AlertGpuVram = dto.AlertGpuVram;
        cfg.AlertBatteryLow = dto.AlertBatteryLow;
        cfg.AlertCpuFreq = dto.AlertCpuFreq;
        cfg.AlertCpuPower = dto.AlertCpuPower;
        cfg.AlertGpuFreq = dto.AlertGpuFreq;
        cfg.AlertGpuPower = dto.AlertGpuPower;
        cfg.AlertGpuAwakeOnBattery = dto.AlertGpuAwakeOnBattery;
        cfg.AlertNetDaily = dto.AlertNetDaily;
        cfg.AlertNetMonthly = dto.NetMonthlyMaxGb > 0 && dto.AlertNetMonthly;
        cfg.AlertDiskTemp = dto.AlertDiskTemp;
        cfg.CpuUsageMaxPct = dto.CpuUsageMaxPct;
        cfg.RamUsageMaxPct = dto.RamUsageMaxPct;
        cfg.GpuUsageMaxPct = dto.GpuUsageMaxPct;
        cfg.GpuVramMaxMb = dto.GpuVramMaxMb;
        cfg.CpuTempMaxC = dto.CpuTempMaxC;
        cfg.GpuTempMaxC = dto.GpuTempMaxC;
        cfg.DiskTempMaxC = dto.DiskTempMaxC;
        cfg.BatteryLowPct = dto.BatteryLowPct;
        cfg.CpuFreqMinMhz = dto.CpuFreqMinMhz;
        cfg.CpuPowerMaxW = dto.CpuPowerMaxW;
        cfg.GpuFreqMinMhz = dto.GpuFreqMinMhz;
        cfg.GpuPowerMaxW = dto.GpuPowerMaxW;
        cfg.NetDailyMaxGb = dto.NetDailyMaxGb;
        cfg.NetMonthlyMaxGb = dto.NetMonthlyMaxGb;
        cfg.ShowToastNotif = dto.ShowToastNotif;
        cfg.FlashOverlay = dto.FlashOverlay;
        cfg.SustainedSecs = dto.SustainedSecs > 0 ? dto.SustainedSecs : 3;
        cfg.CooldownSecs = dto.CooldownSecs;
        cfg.FireOncePerSession = dto.FireOncePerSession;
    }

    private static void ApplyUpdateSettings(UpdateConfig cfg, UpdateConfigDto? dto)
    {
        if (dto is null)
        {
            return;
        }

        cfg.CheckFrequency = dto.CheckFrequency ?? "weekly";
        if (cfg.IncludePrereleases != dto.IncludePrereleases)
        {
            cfg.UserExplicitlySetIncludePrereleases = true;
        }
        cfg.IncludePrereleases = dto.IncludePrereleases;
    }

    private static void ApplyGamingOsdSettings(GamingOsdConfig cfg, GamingOsdDto? dto)
    {
        if (dto is null)
        {
            return;
        }

        cfg.Enabled = dto.Enabled;
        cfg.AutoShowInGames = dto.AutoShowInGames;
        cfg.PreviewOnDesktop = dto.PreviewOnDesktop;
        cfg.Preset = dto.Preset is "minimal" or "compact" or "esports" or "thermals" or "laptop" or "enthusiast" or "benchmark" or "custom"
            ? dto.Preset
            : "compact";
        cfg.RefreshIntervalMs = dto.RefreshIntervalMs is 1000 or 2000 or 5000 ? dto.RefreshIntervalMs : 1000;
        cfg.TargetProcessName = string.IsNullOrWhiteSpace(dto.TargetProcessName) ? string.Empty : dto.TargetProcessName.Trim();
        cfg.AutoDetectInstalledGames = dto.AutoDetectInstalledGames;
        cfg.DetectFullscreen3DApps = dto.DetectFullscreen3DApps;
        cfg.CustomGameFolders = dto.CustomGameFolders is { Count: > 0 }
            ? [.. dto.CustomGameFolders.Where(static p => !string.IsNullOrWhiteSpace(p)).Select(static p => p.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];
        cfg.IncludedProcesses = dto.IncludedProcesses is { Count: > 0 }
            ? [.. dto.IncludedProcesses.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];
        cfg.ExcludedProcesses = dto.ExcludedProcesses is { Count: > 0 }
            ? [.. dto.ExcludedProcesses.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];
        cfg.Corner = dto.Corner is "top-left" or "top-center" or "top-right" or "bottom-left" or "bottom-center" or "bottom-right"
            ? dto.Corner
            : "top-left";
        cfg.OffsetX = Math.Clamp(dto.OffsetX, 0, 500);
        cfg.OffsetY = Math.Clamp(dto.OffsetY, 0, 500);
        cfg.Layout = dto.Layout is "vertical" or "horizontal" or "compact-grid" ? dto.Layout : "vertical";
        cfg.Scale = Math.Clamp(dto.Scale, 0.75f, 1.75f);
        cfg.PaddingPx = Math.Clamp(dto.PaddingPx, 0, 24);
        cfg.CornerRadiusPx = Math.Clamp(dto.CornerRadiusPx, 0, 20);
        cfg.FontFamily = string.IsNullOrWhiteSpace(dto.FontFamily) ? "Segoe UI" : dto.FontFamily.Trim();
        cfg.CustomFontPath = dto.CustomFontPath?.Trim() ?? string.Empty;
        cfg.FontSizePt = Math.Clamp(dto.FontSizePt, 8.0f, 18.0f);
        cfg.FontBold = dto.FontBold;
        cfg.TextShadow = dto.TextShadow;
        cfg.BackgroundColor = string.IsNullOrWhiteSpace(dto.BackgroundColor) ? "#0E1117" : dto.BackgroundColor.Trim();
        cfg.BackgroundOpacity = Math.Clamp(dto.BackgroundOpacity, 0.0f, 1.0f);
        cfg.BorderOpacity = Math.Clamp(dto.BorderOpacity, 0.0f, 1.0f);
        cfg.LabelColor = string.IsNullOrWhiteSpace(dto.LabelColor) ? "#FFFFFF" : dto.LabelColor.Trim();
        cfg.ValueColor = string.IsNullOrWhiteSpace(dto.ValueColor) ? "#E2E8F0" : dto.ValueColor.Trim();
        cfg.GroupColors = dto.GroupColors is not null
            ? new Dictionary<string, string>(dto.GroupColors, StringComparer.OrdinalIgnoreCase)
            : [with(StringComparer.OrdinalIgnoreCase)];
        cfg.ToggleHotkey = string.IsNullOrWhiteSpace(dto.ToggleHotkey) ? "Ctrl+Shift+O" : dto.ToggleHotkey.Trim();
        cfg.CyclePresetHotkey = string.IsNullOrWhiteSpace(dto.CyclePresetHotkey) ? "Ctrl+Shift+P" : dto.CyclePresetHotkey.Trim();
        cfg.ResetStatsHotkey = string.IsNullOrWhiteSpace(dto.ResetStatsHotkey) ? "Ctrl+Shift+R" : dto.ResetStatsHotkey.Trim();
        cfg.ToggleBenchmarkHotkey = string.IsNullOrWhiteSpace(dto.ToggleBenchmarkHotkey) ? "Ctrl+Shift+B" : dto.ToggleBenchmarkHotkey.Trim();
        cfg.UseThresholdColors = dto.UseThresholdColors;
        cfg.FpsCriticalThreshold = Math.Clamp(dto.FpsCriticalThreshold, 10, 120);
        cfg.FpsWarningThreshold = Math.Clamp(dto.FpsWarningThreshold, cfg.FpsCriticalThreshold + 1, 240);
        cfg.ThresholdGoodColor = string.IsNullOrWhiteSpace(dto.ThresholdGoodColor) ? "#4ADE80" : dto.ThresholdGoodColor.Trim();
        cfg.ThresholdWarningColor = string.IsNullOrWhiteSpace(dto.ThresholdWarningColor) ? "#FACC15" : dto.ThresholdWarningColor.Trim();
        cfg.ThresholdCriticalColor = string.IsNullOrWhiteSpace(dto.ThresholdCriticalColor) ? "#F87171" : dto.ThresholdCriticalColor.Trim();
        cfg.ShowTargetProcess = dto.ShowTargetProcess;
        cfg.ShowInlineBars = dto.ShowInlineBars;
        cfg.ShowFps = dto.ShowFps;
        cfg.ShowOnePercentLow = dto.ShowOnePercentLow;
        cfg.ShowZeroPointOnePercentLow = dto.ShowZeroPointOnePercentLow;
        cfg.ShowMinFps = dto.ShowMinFps;
        cfg.ShowAvgFps = dto.ShowAvgFps;
        cfg.ShowMaxFps = dto.ShowMaxFps;
        cfg.ShowPresentMode = dto.ShowPresentMode;
        cfg.ShowFrameTimeMs = dto.ShowFrameTimeMs;
        cfg.ShowFrameTimeGraph = dto.ShowFrameTimeGraph;
        cfg.GraphHeightPx = Math.Clamp(dto.GraphHeightPx, 20, 64);
        cfg.ShowGraphBackground = dto.ShowGraphBackground;
        cfg.GraphColor = string.IsNullOrWhiteSpace(dto.GraphColor) ? "#4ADE80" : dto.GraphColor.Trim();
        cfg.GraphBackgroundColor = string.IsNullOrWhiteSpace(dto.GraphBackgroundColor) ? "#000000" : dto.GraphBackgroundColor.Trim();
        cfg.ShowGpuUsage = dto.ShowGpuUsage;
        cfg.ShowGpuTemp = dto.ShowGpuTemp;
        cfg.ShowGpuClock = dto.ShowGpuClock;
        cfg.ShowGpuMemClock = dto.ShowGpuMemClock;
        cfg.ShowGpuPower = dto.ShowGpuPower;
        cfg.ShowVram = dto.ShowVram;
        cfg.ShowVramPct = dto.ShowVramPct;
        cfg.ShowGpuFan = dto.ShowGpuFan;
        cfg.ShowGpuFanPct = dto.ShowGpuFanPct;
        cfg.ShowCpuUsage = dto.ShowCpuUsage;
        cfg.ShowCpuTemp = dto.ShowCpuTemp;
        cfg.ShowCpuClock = dto.ShowCpuClock;
        cfg.ShowCpuPower = dto.ShowCpuPower;
        cfg.ShowCpuFan = dto.ShowCpuFan;
        cfg.ShowRamUsed = dto.ShowRamUsed;
        cfg.ShowRamPct = dto.ShowRamPct;
        cfg.ShowCommitUsed = dto.ShowCommitUsed;
        cfg.ShowDiskIo = dto.ShowDiskIo;
        cfg.ShowDiskTemp = dto.ShowDiskTemp;
        cfg.ShowNetDown = dto.ShowNetDown;
        cfg.ShowNetUp = dto.ShowNetUp;
        cfg.ShowBatteryPct = dto.ShowBatteryPct;
        cfg.ShowBatteryPower = dto.ShowBatteryPower;
        cfg.ShowSystemClock = dto.ShowSystemClock;
        cfg.ClockFormat = dto.ClockFormat is "system" or "24h" or "12h" ? dto.ClockFormat : "system";
        cfg.ShowHardwareNames = dto.ShowHardwareNames;
        cfg.ShowLimitIndicators = dto.ShowLimitIndicators;
        cfg.EnableExclusiveFullscreenHook = dto.EnableExclusiveFullscreenHook;
        cfg.HideFromScreenshots = dto.HideFromScreenshots;
        cfg.SavedPresets = dto.SavedPresets is not null
            ? new Dictionary<string, GamingOsdPresetProfile>(dto.SavedPresets, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, GamingOsdPresetProfile>(StringComparer.OrdinalIgnoreCase);
        cfg.PerGamePresets = dto.PerGamePresets is not null
            ? dto.PerGamePresets
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                .ToDictionary(kv => kv.Key.Trim(), kv => kv.Value.Trim(), StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        cfg.HotkeyCyclePresets = dto.HotkeyCyclePresets is { Count: > 0 }
            ? [.. dto.HotkeyCyclePresets.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];
    }

    private const string PositionLeft = "left";
    private const string PositionRight = "right";

    private static string MapPlacementToPosition(string placement)
    {
        return placement switch
        {
            PositionLeft => PositionLeft,
            "center" => PositionLeft,
            "beside_apps" => PositionLeft,
            PositionRight => PositionRight,
            _ => PositionRight,
        };
    }

    private static string MapPositionToPlacement(string position)
    {
        return position switch
        {
            PositionLeft => PositionLeft,
            "beside_apps" => PositionLeft,
            _ => PositionRight,
        };
    }
}