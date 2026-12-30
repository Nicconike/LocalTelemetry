using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.Core.Config;

// AppSettings
/// <summary>Root configuration model serialized to <c>settings.json</c>.</summary>
public sealed class AppSettings
{
    /// <summary>Full path to the application executable directory.</summary>
    [JsonIgnore] public static string ExeDir { get; private set; } = string.Empty;
    /// <summary>Full path to the user data directory (AppData in standard mode, exeDir in portable mode).</summary>
    [JsonIgnore] public static string DataDir { get; private set; } = string.Empty;
    /// <summary>Whether running in standard mode vs portable mode.</summary>
    [JsonIgnore] public static bool IsStandardMode { get; private set; }
    /// <summary>Full path to the <c>settings.json</c> config file.</summary>
    [JsonIgnore] public static string ConfigPath { get; private set; } = string.Empty;
    /// <summary>Full path to the <c>internet_usage.jsonl</c> traffic history file.</summary>
    [JsonIgnore] public static string NetUsagePath { get; private set; } = string.Empty;
    /// <summary>Full path to the dedicated logs directory (<c>logs/</c>).</summary>
    [JsonIgnore] public static string LogsDir { get; private set; } = string.Empty;
    /// <summary>Full path to the imported custom fonts directory (<c>fonts/</c>).</summary>
    [JsonIgnore] public static string FontsDir { get; private set; } = string.Empty;
    /// <summary>Full path to the metrics log file (<c>lt_DD-MM-YYYY.log</c>).</summary>
    [JsonIgnore] public static string MetricsLogPath { get; private set; } = string.Empty;
    /// <summary>Full path to the system log file (<c>lt_system.log</c>).</summary>
    [JsonIgnore] public static string SystemLogPath { get; private set; } = string.Empty;
    /// <summary>Full path to the cached hardware state file (<c>hardware_state.json</c>).</summary>
    [JsonIgnore] public static string HardwareStatePath { get; private set; } = string.Empty;
    /// <summary>Records the last error encountered during directory creation, if any.</summary>
    [JsonIgnore] public static Exception? LastDirectoryError { get; internal set; }
    /// <summary>Initializes all static paths from the application executable directory.</summary>
    public static void InitPaths(string exeDir)
    {
        ExeDir = exeDir;
        string markerFile = Path.Combine(exeDir, "app.mode");
        bool standardMode = File.Exists(markerFile);
        IsStandardMode = standardMode;

        string dataDir = standardMode
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalTelemetry")
            : exeDir;
        DataDir = dataDir;

        if (standardMode && !Directory.Exists(dataDir))
        {
            try { Directory.CreateDirectory(dataDir); }
            catch (Exception ex)
            {
                LastDirectoryError = ex;
                System.Diagnostics.Trace.WriteLine($"Failed to create data directory '{dataDir}': {ex.Message}");
                dataDir = exeDir;
            }
        }

        string logsDir = Path.Combine(dataDir, "logs");
        try { Directory.CreateDirectory(logsDir); }
        catch (Exception ex)
        {
            LastDirectoryError = ex;
            System.Diagnostics.Trace.WriteLine($"Failed to create logs directory '{logsDir}': {ex.Message}");
            logsDir = dataDir;
        }
        LogsDir = logsDir;

        ConfigPath = Path.Combine(dataDir, "settings.json");
        NetUsagePath = Path.Combine(dataDir, "internet_usage.jsonl");
        MetricsLogPath = Path.Combine(logsDir, $"lt_{DateTime.Now:dd-MM-yyyy}.log");
        SystemLogPath = Path.Combine(logsDir, "lt_system.log");
        HardwareStatePath = Path.Combine(dataDir, "hardware_state.json");
        FontsDir = Path.Combine(dataDir, "fonts");
    }

    /// <summary>Loads settings from <see cref="ConfigPath"/>, creating defaults if missing or corrupt.</summary>
    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(
                    File.ReadAllText(ConfigPath), JsonOpts);
                if (loaded is not null)
                {
                    MigrateConfig(loaded);
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, $"Corrupted configuration file detected at {ConfigPath}");
            try
            {
                File.Copy(ConfigPath, ConfigPath + ".corrupt", overwrite: true);
                Log.Info($"Backed up corrupted configuration to {ConfigPath}.corrupt");
            }
            catch (Exception backupEx)
            {
                Log.Error(backupEx, "Failed to create backup of corrupted configuration");
            }
        }
        AppSettings fresh = new();
        fresh.Save();
        return fresh;
    }

    private static void MigrateConfig(AppSettings cfg)
    {
        // Ensure MetricColors has all known metric entries
        Dictionary<string, string> mc = cfg.Overlay.MetricColors;
        Dictionary<string, string> allDefaults = BrandColorDefaults.BuildDefaultMetricColors();
        cfg.Overlay.DefaultMetricColors = allDefaults;
        bool dirty = false;
        foreach ((string? k, string? v) in allDefaults)
        {
            if (!mc.ContainsKey(k))
            {
                mc[k] = v;
                dirty = true;
            }
        }
        if (dirty)
        {
            cfg.Save();
            Log.Debug($"Configuration migration completed: populated {mc.Count} metric color entries");
        }

        // Ensure GroupColors has all known group entries (from configs saved before group colors existed)
        Dictionary<string, string> gc = cfg.Overlay.GroupColors;
        bool groupDirty = false;
        foreach ((string? groupKey, string? groupColor) in BrandColorDefaults.BuildDefaultGroupColors(allDefaults).Where(kvp => !gc.ContainsKey(kvp.Key)))
        {
            gc[groupKey] = groupColor;
            groupDirty = true;
        }
        if (groupDirty)
        {
            cfg.Save();
            Log.Debug($"Configuration migration completed: populated {gc.Count} group color entries");
        }
        if (cfg.Monitoring.PollIntervalMs < 1000)
        {
            cfg.Monitoring.PollIntervalMs = 1000;
            cfg.Save();
            Log.Debug("Configuration migration: clamped polling interval to 1000ms minimum");
        }
        // unless the user explicitly configured their preference in settings.
        if (UpdateConfig.DefaultIncludePrereleases && !cfg.Updates.UserExplicitlySetIncludePrereleases && !cfg.Updates.IncludePrereleases)
        {
            cfg.Updates.IncludePrereleases = true;
            cfg.Save();
            Log.Debug("Configuration migration: enabled pre-release updates by default for pre-release build");
        }
    }

    /// <summary>Serializes this instance to <see cref="ConfigPath"/> as JSON.</summary>
    public void Save()
    {
        try
        {
            if (!ShowSystemTrayIcon && !Overlay.Visible)
            {
                ShowSystemTrayIcon = true;
                Log.Warn("Cannot disable both System Tray Icon and Overlay. System Tray Icon kept enabled to prevent lockout.");
            }

            string json = JsonSerializer.Serialize(this, JsonOpts);
            File.WriteAllText(ConfigPath, json);
            Log.Debug($"Configuration saved successfully ({json.Length} characters, Overlay Visible: {Overlay.Visible})");
        }
        catch (Exception ex) { Log.Error(ex, "Failed to save configuration settings"); }
    }

    /// <summary>Copies configuration values from another <see cref="AppSettings"/> instance.</summary>
    /// <param name="other">The source settings to copy from.</param>
    public void CopyFrom(AppSettings other)
    {
        RunAtStartup = other.RunAtStartup;
        StartMinimized = other.StartMinimized;
        MinimizeToTrayOnClose = other.MinimizeToTrayOnClose;
        ShowSystemTrayIcon = other.ShowSystemTrayIcon;
        EnableFileLogging = other.EnableFileLogging;
        SystemLogLevel = other.SystemLogLevel;
        WindowTheme = other.WindowTheme;
        Monitoring = other.Monitoring;
        Overlay = other.Overlay;
        Alerts = other.Alerts;
        NetUsage = other.NetUsage;
        Updates = other.Updates;
        GamingOsd = other.GamingOsd;
    }

    /// <summary>Whether the app is registered to run automatically at user logon.</summary>
    public bool RunAtStartup { get; set; }
    /// <summary>Whether the main window starts minimized to the tray.</summary>
    public bool StartMinimized { get; set; }
    /// <summary>Whether closing the window minimizes to tray instead of exiting.</summary>
    public bool MinimizeToTrayOnClose { get; set; }
    /// <summary>Whether the system tray notification icon is visible.</summary>
    public bool ShowSystemTrayIcon { get; set; } = true;
    /// <summary>Whether metrics file logging is enabled (<c>lt_DD-MM-YYYY.log</c>). System logging to <c>lt_system.log</c> is always on.</summary>
    public bool EnableFileLogging { get; set; } = true;
    /// <summary>System log level threshold (<c>"Off"</c>, <c>"Error"</c>, <c>"Warning"</c>, <c>"Info"</c>, <c>"Debug"</c>). Default: <c>"Info"</c>.</summary>
    public string SystemLogLevel { get; set; } = "Info";

    /// <summary>Hardware polling configuration.</summary>
    public MonitoringConfig Monitoring { get; set; } = new();
    /// <summary>Taskbar overlay appearance and layout configuration.</summary>
    public OverlayConfig Overlay { get; set; } = new();
    /// <summary>Threshold alert configuration.</summary>
    public AlertConfig Alerts { get; set; } = new();
    /// <summary>Network usage logging configuration.</summary>
    public NetUsageConfig NetUsage { get; set; } = new();
    /// <summary>Update checking configuration.</summary>
    public UpdateConfig Updates { get; set; } = new();
    /// <summary>In-game Gaming OSD overlay configuration.</summary>
    public GamingOsdConfig GamingOsd { get; set; } = new();
    /// <summary>Themes the settings window (<c>"default"</c>, <c>"dark"</c>, etc.).</summary>
    public string WindowTheme { get; set; } = "default";

    [JsonIgnore]
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}

/// <summary>Hardware monitoring poll configuration.</summary>
public sealed class MonitoringConfig
{
    /// <summary>Polling interval in milliseconds (minimum 1000).</summary>
    public int PollIntervalMs { get; set; } = 1000;
    /// <summary>Whether CPU usage/frequency monitoring is enabled.</summary>
    public bool EnableCpu { get; set; } = true;
    /// <summary>Whether GPU usage/temperature monitoring is enabled.</summary>
    public bool EnableGpu { get; set; } = true;
    /// <summary>Whether RAM usage monitoring is enabled.</summary>
    public bool EnableRam { get; set; } = true;
    /// <summary>Whether network traffic monitoring is enabled.</summary>
    public bool EnableNet { get; set; } = true;
    /// <summary>Whether disk I/O monitoring is enabled.</summary>
    public bool EnableDisk { get; set; } = true;
    /// <summary>Whether battery monitoring is enabled.</summary>
    public bool EnableBattery { get; set; } = true;
    /// <summary>CPU Frequency calculation method: "average" or "max".</summary>
    public string CpuFreqMode { get; set; } = "average";
    /// <summary>CPU Usage calculation method: "overall" or "max".</summary>
    public string CpuUsageMode { get; set; } = "overall";
    /// <summary>Display temperatures in Fahrenheit instead of Celsius.</summary>
    public bool UseFahrenheit { get; set; }
    /// <summary>Display network rates in bits/sec instead of bytes/sec.</summary>
    public bool UseNetBits { get; set; }
    /// <summary>Preferred network adapter name or <c>"auto"</c> to pick the most active one.</summary>
    public string PreferredNic { get; set; } = "auto";
    /// <summary>GPU usage source: <c>"driver"</c> (NVML/ADL, kernel busy time) or <c>"wddm"</c> (D3DKMTQueryStatistics, max engine utilisation).</summary>
    public string GpuUsageSource { get; set; } = "driver";

    // Per-category log level
    // 0 = Off, 1 = Errors only, 2 = Full (per-tick summaries + errors)
    /// <summary>CPU logging level (0=off, 1=errors, 2=full).</summary>
    public int LogCpuMode { get; set; } = 1;
    /// <summary>GPU logging level (0=off, 1=errors, 2=full).</summary>
    public int LogGpuMode { get; set; } = 1;
    /// <summary>RAM logging level (0=off, 1=errors, 2=full).</summary>
    public int LogRamMode { get; set; } = 1;
    /// <summary>Network logging level (0=off, 1=errors, 2=full).</summary>
    public int LogNetMode { get; set; } = 1;
    /// <summary>Disk logging level (0=off, 1=errors, 2=full).</summary>
    public int LogDiskMode { get; set; } = 1;
    /// <summary>Battery logging level (0=off, 1=errors, 2=full).</summary>
    public int LogBatteryMode { get; set; } = 1;
}

/// <summary>Taskbar overlay appearance and layout.</summary>
public sealed class OverlayConfig
{
    /// <summary>Whether the overlay is visible on the taskbar.</summary>
    public bool Visible { get; set; }
    /// <summary>Display targeting mode: <c>"primary"</c>, <c>"all"</c>, <c>"secondary"</c>, or <c>"custom"</c>.</summary>
    public string DisplayMode { get; set; } = "primary";
    /// <summary>List of enabled display keys when DisplayMode is <c>"custom"</c> (e.g. <c>"primary"</c>, <c>"display_2"</c>, <c>"display_3"</c>).</summary>
    public List<string> EnabledDisplays { get; set; } = ["primary"];
    /// <summary>Taskbar placement: <c>"left"</c>, <c>"center"</c> or <c>"right"</c>.</summary>
    public string Placement { get; set; } = "left";
    /// <summary>Horizontal offset in pixels from the chosen placement.</summary>
    public int PlacementOffset { get; set; }
    /// <summary>Action on double-click: <c>"none"</c>, <c>"taskmanager"</c>, <c>"settings"</c>.</summary>
    public string DoubleClickAction { get; set; } = "settings";
    /// <summary>Overlay opacity percentage (0-100).</summary>
    public int Opacity { get; set; } = 100;
    /// <summary>Overlay scale percentage (0-100).</summary>
    public int ScalePct { get; set; } = 100;
    /// <summary>Font size in pixels.</summary>
    public float FontSizePx { get; set; } = 14f;
    /// <summary>Whether overlay text is bold.</summary>
    public bool FontBold { get; set; }
    /// <summary>Label color as a hex string (e.g. <c>"#FFFFFF"</c>).</summary>
    public string LabelColor { get; set; } = "#FFFFFF";
    /// <summary>Default value color as a hex string.</summary>
    public string ValueColor { get; set; } = "#FFFFFF";
    /// <summary>Background color as a hex string.</summary>
    public string BgColor { get; set; } = "#1c1b19";

    internal const string DefaultCyanColor = "#00E5FF";
    internal const string DefaultSkyBlueColor = "#88CCFF";

    /// <summary>Per-metric value colors for the widget (overrides ValueColor).</summary>
    public Dictionary<string, string> MetricColors { get; set; } = BrandColorDefaults.BuildDefaultMetricColors();

    /// <summary>
    /// Per-group colors shown by the Appearance page group pickers ("All CPU", "All GPU", ...).
    /// Keys: <c>cpu</c>, <c>gpu</c>, <c>ram</c>, <c>network</c>, <c>battery</c>, <c>disk</c>.
    /// Defaults are hardware-aware (brand colors where detectable, fallback to theme defaults).
    /// Independent of <see cref="MetricColors"/>: changing a group color stamps all metrics in the
    /// group, but changing a single metric color does not affect the group color.
    /// </summary>
    public Dictionary<string, string> GroupColors { get; set; } = BrandColorDefaults.BuildDefaultGroupColors();

    /// <summary>Hardware-detected default colors (never saved, rebuilt on each launch).</summary>
    [JsonIgnore]
    public Dictionary<string, string> DefaultMetricColors { get; set; } = [];

    /// <summary>When true, widget background/text follows Windows taskbar theme.</summary>
    public bool FollowWindowsTheme { get; set; } = true;

    /// <summary>Metric IDs whose colors were customized by the user (skip in ApplyVendorColors).</summary>
    public HashSet<string> UserCustomizedMetricColors { get; set; } = [];

    /// <summary>Group keys whose colors were customized by the user (skip in ApplyVendorColors).</summary>
    public HashSet<string> UserCustomizedGroupColors { get; set; } = [];

    /// <summary>Active layout preset name (<c>"default"</c>, <c>"gaming"</c>, <c>"compact"</c>, <c>"micro"</c>, <c>"thermals"</c>, <c>"workstation"</c>, <c>"network"</c>, <c>"full"</c>, or <c>"custom"</c>).</summary>
    public string LayoutPreset { get; set; } = "default";

    /// <summary>Column list where each column contains 1 or 2 metric IDs (top and optional bottom row).</summary>
    public List<List<string>> Columns { get; set; } = [
        [Metrics.CpuPct, Metrics.GpuPct],
        [Metrics.CpuTemp, Metrics.GpuTemp],
        [Metrics.RamPct, Metrics.RamUsed],
        [Metrics.GpuVram, Metrics.NetTotal],
        [Metrics.NetDown, Metrics.NetUp]
    ];
}

// Alert Config
/// <summary>Threshold alert configuration.</summary>
public sealed class AlertConfig
{
    /// <summary>Whether threshold alerts are enabled.</summary>
    public bool Enabled { get; set; }

    // Per-metric toggles
    /// <summary>Alert when CPU temperature exceeds <see cref="CpuTempMaxC"/>.</summary>
    public bool AlertCpuTemp { get; set; }
    /// <summary>Alert when GPU temperature exceeds <see cref="GpuTempMaxC"/>.</summary>
    public bool AlertGpuTemp { get; set; }
    /// <summary>Alert when any disk temperature exceeds <see cref="DiskTempMaxC"/>.</summary>
    public bool AlertDiskTemp { get; set; }
    /// <summary>Alert when CPU usage exceeds <see cref="CpuUsageMaxPct"/>.</summary>
    public bool AlertCpuUsage { get; set; }
    /// <summary>Alert when RAM usage exceeds <see cref="RamUsageMaxPct"/>.</summary>
    public bool AlertRamUsage { get; set; }
    /// <summary>Alert when GPU usage exceeds <see cref="GpuUsageMaxPct"/>.</summary>
    public bool AlertGpuUsage { get; set; }
    /// <summary>Alert when GPU VRAM usage exceeds <see cref="GpuVramMaxMb"/>.</summary>
    public bool AlertGpuVram { get; set; }
    /// <summary>Alert when battery level drops below <see cref="BatteryLowPct"/>.</summary>
    public bool AlertBatteryLow { get; set; }
    /// <summary>Alert when CPU frequency drops below <see cref="CpuFreqMinMhz"/> (throttling).</summary>
    public bool AlertCpuFreq { get; set; }
    /// <summary>Alert when CPU package power exceeds <see cref="CpuPowerMaxW"/>.</summary>
    public bool AlertCpuPower { get; set; }
    /// <summary>Alert when GPU frequency drops below <see cref="GpuFreqMinMhz"/> (throttling).</summary>
    public bool AlertGpuFreq { get; set; }
    /// <summary>Alert when GPU power exceeds <see cref="GpuPowerMaxW"/>.</summary>
    public bool AlertGpuPower { get; set; }
    /// <summary>Alert when discrete GPU processes stay active while running on battery.</summary>
    public bool AlertGpuAwakeOnBattery { get; set; }
    /// <summary>Alert when today's network usage exceeds <see cref="NetDailyMaxGb"/>.</summary>
    public bool AlertNetDaily { get; set; }
    /// <summary>Alert when current month's network usage exceeds <see cref="NetMonthlyMaxGb"/>.</summary>
    public bool AlertNetMonthly { get; set; }

    // Thresholds
    /// <summary>CPU temperature threshold in Celsius.</summary>
    public float CpuTempMaxC { get; set; } = 90f;
    /// <summary>GPU temperature threshold in Celsius.</summary>
    public float GpuTempMaxC { get; set; } = 85f;
    /// <summary>Disk temperature threshold in Celsius.</summary>
    public float DiskTempMaxC { get; set; } = 70f;
    /// <summary>CPU usage threshold in percent.</summary>
    public float CpuUsageMaxPct { get; set; } = 95f;
    /// <summary>RAM usage threshold in percent.</summary>
    public float RamUsageMaxPct { get; set; } = 90f;
    /// <summary>GPU usage threshold in percent.</summary>
    public float GpuUsageMaxPct { get; set; } = 95f;
    /// <summary>GPU VRAM usage threshold in megabytes.</summary>
    public float GpuVramMaxMb { get; set; } = 6000f;
    /// <summary>Battery level threshold in percent.</summary>
    public float BatteryLowPct { get; set; } = 20f;
    /// <summary>CPU frequency threshold in MHz - alert when below (throttling).</summary>
    public float CpuFreqMinMhz { get; set; } = 800f;
    /// <summary>CPU package power threshold in watts.</summary>
    public float CpuPowerMaxW { get; set; } = 65f;
    /// <summary>GPU frequency threshold in MHz - alert when below (throttling).</summary>
    public float GpuFreqMinMhz { get; set; } = 300f;
    /// <summary>GPU power threshold in watts.</summary>
    public float GpuPowerMaxW { get; set; } = 150f;
    /// <summary>Daily network usage threshold in gigabytes.</summary>
    public float NetDailyMaxGb { get; set; } = 50f;
    /// <summary>Monthly network usage threshold in gigabytes.</summary>
    public float NetMonthlyMaxGb { get; set; } = 1000f;

    // Actions
    /// <summary>Whether to show a Windows toast notification on alert.</summary>
    public bool ShowToastNotif { get; set; } = true;
    /// <summary>Whether to flash the overlay background on alert.</summary>
    public bool FlashOverlay { get; set; } = true;
    /// <summary>Consecutive seconds a metric must continuously breach threshold before triggering alerts.</summary>
    public int SustainedSecs { get; set; } = 3;
    /// <summary>Minimum seconds between repeated alerts for the same threshold.</summary>
    public int CooldownSecs { get; set; } = 60;
    /// <summary>When true, alerts fire only once per app session (cooldown is ignored).</summary>
    public bool FireOncePerSession { get; set; }
}

// NetUsage Config
/// <summary>Network usage history logging configuration.</summary>
public sealed class NetUsageConfig
{
    /// <summary>Whether daily network usage tracking is enabled.</summary>
    public bool Enabled { get; set; } = true;
}

// Update Config
/// <summary>Update checking configuration.</summary>
public sealed class UpdateConfig
{
    private bool? _includePrereleases;

    /// <summary>Update check frequency: "weekly", "monthly", or "manual". Default is "manual" for new installs.</summary>
    public string CheckFrequency { get; set; } = "manual";

    /// <summary>Whether to include pre-release and Release Candidate (RC) builds when checking for updates.</summary>
    public bool IncludePrereleases
    {
        get => _includePrereleases ?? DefaultIncludePrereleases;
        set => _includePrereleases = value;
    }

    /// <summary>Whether the user has explicitly changed the pre-release setting in the UI.</summary>
    public bool UserExplicitlySetIncludePrereleases { get; set; }

    /// <summary>Default value for IncludePrereleases based on whether the running version is a pre-release build.</summary>
    public static bool DefaultIncludePrereleases { get; set; } = DetectPrereleaseBuild();

    private static bool DetectPrereleaseBuild()
    {
        try
        {
            Assembly asm = System.Reflection.Assembly.GetEntryAssembly() ?? typeof(AppSettings).Assembly;
            AssemblyInformationalVersionAttribute? infoAttr = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            string ver = infoAttr?.InformationalVersion ?? asm.GetName().Version?.ToString() ?? string.Empty;
            int plusIdx = ver.IndexOf('+');
            if (plusIdx > 0)
            {
                ver = ver[..plusIdx];
            }

            return ver.Contains('-');
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to parse assembly product version for pre-release check");
            return false;
        }
    }

    /// <summary>UTC timestamp of the last update check.</summary>
    public DateTime LastCheckUtc { get; set; } = DateTime.MinValue;
}

// Gaming OSD Config
/// <summary>In-game On-Screen Display (OSD) overlay configuration.</summary>
public sealed class GamingOsdConfig
{
    /// <summary>Whether the On-Screen Display (OSD) is enabled.</summary>
    public bool Enabled { get; set; }

    /// <summary>Whether to show the OSD automatically when an active game is detected.</summary>
    public bool AutoShowInGames { get; set; } = true;

    /// <summary>Whether to show the OSD on the desktop and non-game apps for live previewing.</summary>
    public bool PreviewOnDesktop { get; set; }

    /// <summary>Active OSD preset (<c>"minimal"</c>, <c>"compact"</c>, <c>"enthusiast"</c>, <c>"benchmark"</c>, or <c>"custom"</c>).</summary>
    public string Preset { get; set; } = "compact";

    /// <summary>Independent OSD refresh interval in milliseconds (250, 500, or 1000).</summary>
    public int RefreshIntervalMs { get; set; } = 1000;

    /// <summary>Optional specific target process name (empty = Auto Foreground).</summary>
    public string TargetProcessName { get; set; } = string.Empty;

    /// <summary>Whether to auto-discover installed games from Steam, Epic, GOG, Xbox, Riot, Ubisoft, EA, and Registry.</summary>
    public bool AutoDetectInstalledGames { get; set; } = true;

    /// <summary>Whether to also detect unknown fullscreen/borderless 3D apps presenting frames via ETW.</summary>
    public bool DetectFullscreen3DApps { get; set; } = true;

    /// <summary>Custom user-specified directories to scan for game executables.</summary>
    public List<string> CustomGameFolders { get; set; } = [];

    /// <summary>Process names explicitly included for OSD display.</summary>
    public List<string> IncludedProcesses { get; set; } = [];

    /// <summary>Process names explicitly excluded from OSD display.</summary>
    public List<string> ExcludedProcesses { get; set; } = [];

    /// <summary>Screen corner placement: <c>"top-left"</c>, <c>"top-right"</c>, <c>"bottom-left"</c>, or <c>"bottom-right"</c>.</summary>
    public string Corner { get; set; } = "top-left";

    /// <summary>Horizontal margin/offset in pixels from the chosen corner.</summary>
    public int OffsetX { get; set; }

    /// <summary>Vertical margin/offset in pixels from the chosen corner.</summary>
    public int OffsetY { get; set; }

    /// <summary>OSD layout direction: <c>"vertical"</c>, <c>"horizontal"</c>, or <c>"compact-grid"</c>.</summary>
    public string Layout { get; set; } = "vertical";

    /// <summary>UI scale factor (0.75 to 1.75).</summary>
    public float Scale { get; set; } = 1.0f;

    /// <summary>Card internal padding in pixels (0 to 24).</summary>
    public int PaddingPx { get; set; }

    /// <summary>Card corner radius in pixels (0 to 20).</summary>
    public int CornerRadiusPx { get; set; } = 8;

    /// <summary>OSD font family name.</summary>
    public string FontFamily { get; set; } = "Segoe UI";

    /// <summary>Optional path to an imported custom .ttf or .otf font file.</summary>
    public string CustomFontPath { get; set; } = string.Empty;

    /// <summary>Base font size in points (8 to 18).</summary>
    public float FontSizePt { get; set; } = 11.0f;

    /// <summary>Whether to render OSD text in bold.</summary>
    public bool FontBold { get; set; } = true;

    /// <summary>Whether to draw a crisp drop shadow behind OSD text for readability.</summary>
    public bool TextShadow { get; set; } = true;

    /// <summary>Background hex color (e.g. <c>"#0E1117"</c>).</summary>
    public string BackgroundColor { get; set; } = "#0E1117";

    /// <summary>Background opacity (0.0 to 1.0). Default 0.0 (transparent, text-only).</summary>
    public float BackgroundOpacity { get; set; }

    /// <summary>Card border opacity (0.0 to 1.0). Default 0.0 (no border).</summary>
    public float BorderOpacity { get; set; }

    /// <summary>Metric label hex color.</summary>
    public string LabelColor { get; set; } = "#FFFFFF";

    /// <summary>Default metric value hex color.</summary>
    public string ValueColor { get; set; } = "#E2E8F0";

    /// <summary>Optional per-group OSD color overrides (<c>cpu</c>, <c>gpu</c>, <c>ram</c>, <c>network</c>, <c>battery</c>, <c>fps</c>, <c>frametime</c>).</summary>
    public Dictionary<string, string> GroupColors { get; set; } = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Global toggle hotkey string (e.g. <c>"Ctrl+Shift+O"</c>).</summary>
    public string ToggleHotkey { get; set; } = "Ctrl+Shift+O";

    /// <summary>Global preset-cycle hotkey string (e.g. <c>"Ctrl+Shift+P"</c>).</summary>
    public string CyclePresetHotkey { get; set; } = "Ctrl+Shift+P";

    /// <summary>Global reset-benchmark-stats hotkey string (e.g. <c>"Ctrl+Shift+R"</c>).</summary>
    public string ResetStatsHotkey { get; set; } = "Ctrl+Shift+R";

    /// <summary>Global toggle-benchmark-recording hotkey string (e.g. <c>"Ctrl+Shift+B"</c>).</summary>
    public string ToggleBenchmarkHotkey { get; set; } = "Ctrl+Shift+B";

    /// <summary>Whether to dynamically color-code temperatures, load, and FPS dips.</summary>
    public bool UseThresholdColors { get; set; } = true;

    /// <summary>FPS value below which the warning color is used (default 40).</summary>
    public int FpsWarningThreshold { get; set; } = 40;

    /// <summary>FPS value below which the critical color is used (default 30).</summary>
    public int FpsCriticalThreshold { get; set; } = 30;

    /// <summary>Threshold color for good/healthy values (default green).</summary>
    public string ThresholdGoodColor { get; set; } = "#4ADE80";

    /// <summary>Threshold color for warning values (default yellow).</summary>
    public string ThresholdWarningColor { get; set; } = "#FACC15";

    /// <summary>Threshold color for critical values (default red).</summary>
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

    /// <summary>Whether to display the active graphics presentation API (<c>DXGI</c>, <c>DxgKrnl</c>, <c>D3D9</c>).</summary>
    public bool ShowPresentMode { get; set; }

    /// <summary>Whether to display average frame time in milliseconds.</summary>
    public bool ShowFrameTimeMs { get; set; }

    /// <summary>Whether to display the real-time frame-time sparkline graph.</summary>
    public bool ShowFrameTimeGraph { get; set; }

    /// <summary>Frame-time sparkline height in pixels (20 to 64).</summary>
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

    /// <summary>Whether to display CPU fan speed in RPM (when supported by OEM firmware).</summary>
    public bool ShowCpuFan { get; set; }

    /// <summary>Whether to display system RAM used in GB.</summary>
    public bool ShowRamUsed { get; set; } = true;

    /// <summary>Whether to display system RAM utilization percentage.</summary>
    public bool ShowRamPct { get; set; } = true;

    /// <summary>Whether to display Windows commit charge (physical RAM + pagefile) used in GB.</summary>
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

    /// <summary>Clock format: "system" (Windows default), "24h", or "12h".</summary>
    public string ClockFormat { get; set; } = "system";

    /// <summary>Whether to display short hardware model names instead of generic GPU/CPU/RAM labels.</summary>
    public bool ShowHardwareNames { get; set; }

    /// <summary>Whether to display CPU/GPU thermal, power, and voltage throttle indicators (<c>THRM</c>, <c>PWR</c>, <c>VLT</c>).</summary>
    public bool ShowLimitIndicators { get; set; }

    /// <summary>Whether to inject <c>LocalTelemetry.OsdHook.dll</c> into Exclusive Fullscreen games (experimental).</summary>
    public bool EnableExclusiveFullscreenHook { get; set; }

    /// <summary>Whether to exclude the OSD from screenshots and screen capture.</summary>
    public bool HideFromScreenshots { get; set; }

    /// <summary>User-saved custom OSD presets keyed by preset name.</summary>
    public Dictionary<string, GamingOsdPresetProfile> SavedPresets { get; set; } = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Per-game OSD preset overrides keyed by process name without extension.</summary>
    public Dictionary<string, string> PerGamePresets { get; set; } = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Ordered list of preset keys cycled by the preset hotkey (empty uses built-in order).</summary>
    public List<string> HotkeyCyclePresets { get; set; } = [];

    /// <summary>Creates a shallow copy of this configuration for temporary per-game overrides.</summary>
    public GamingOsdConfig Clone()
    {
        return (GamingOsdConfig)MemberwiseClone();
    }
}

/// <summary>Snapshot of layout and metric flags for a user-saved Gaming OSD preset.</summary>
public sealed class GamingOsdPresetProfile
{
    /// <summary>Layout mode (<c>vertical</c>, <c>horizontal</c>, <c>compact-grid</c>).</summary>
    public string Layout { get; set; } = "vertical";
    /// <summary>Sparkline height in pixels.</summary>
    public int GraphHeightPx { get; set; } = 32;
    /// <summary>Show active target process name.</summary>
    public bool ShowTargetProcess { get; set; }
    /// <summary>Show inline usage bars.</summary>
    public bool ShowInlineBars { get; set; }
    /// <summary>Show current FPS.</summary>
    public bool ShowFps { get; set; } = true;
    /// <summary>Show 1% Low FPS.</summary>
    public bool ShowOnePercentLow { get; set; }
    /// <summary>Show 0.1% Low FPS.</summary>
    public bool ShowZeroPointOnePercentLow { get; set; }
    /// <summary>Show Min FPS.</summary>
    public bool ShowMinFps { get; set; }
    /// <summary>Show Avg FPS.</summary>
    public bool ShowAvgFps { get; set; }
    /// <summary>Show Max FPS.</summary>
    public bool ShowMaxFps { get; set; }
    /// <summary>Show Graphics API label.</summary>
    public bool ShowPresentMode { get; set; }
    /// <summary>Show frame time (ms).</summary>
    public bool ShowFrameTimeMs { get; set; }
    /// <summary>Show frame-time sparkline.</summary>
    public bool ShowFrameTimeGraph { get; set; }
    /// <summary>Show GPU usage %.</summary>
    public bool ShowGpuUsage { get; set; } = true;
    /// <summary>Show GPU temperature.</summary>
    public bool ShowGpuTemp { get; set; } = true;
    /// <summary>Show GPU core clock.</summary>
    public bool ShowGpuClock { get; set; }
    /// <summary>Show GPU memory clock.</summary>
    public bool ShowGpuMemClock { get; set; }
    /// <summary>Show GPU power draw.</summary>
    public bool ShowGpuPower { get; set; } = true;
    /// <summary>Show GPU VRAM used.</summary>
    public bool ShowVram { get; set; }
    /// <summary>Show GPU VRAM %.</summary>
    public bool ShowVramPct { get; set; }
    /// <summary>Show GPU fan RPM.</summary>
    public bool ShowGpuFan { get; set; }
    /// <summary>Show GPU fan %.</summary>
    public bool ShowGpuFanPct { get; set; }
    /// <summary>Show CPU usage %.</summary>
    public bool ShowCpuUsage { get; set; } = true;
    /// <summary>Show CPU temperature.</summary>
    public bool ShowCpuTemp { get; set; } = true;
    /// <summary>Show CPU clock.</summary>
    public bool ShowCpuClock { get; set; }
    /// <summary>Show CPU power draw.</summary>
    public bool ShowCpuPower { get; set; } = true;
    /// <summary>Show CPU fan RPM.</summary>
    public bool ShowCpuFan { get; set; }
    /// <summary>Show RAM used GB.</summary>
    public bool ShowRamUsed { get; set; } = true;
    /// <summary>Show RAM usage %.</summary>
    public bool ShowRamPct { get; set; } = true;
    /// <summary>Show Windows commit charge GB.</summary>
    public bool ShowCommitUsed { get; set; }
    /// <summary>Show disk read/write MB/s.</summary>
    public bool ShowDiskIo { get; set; }
    /// <summary>Show disk temperature.</summary>
    public bool ShowDiskTemp { get; set; }
    /// <summary>Show network download.</summary>
    public bool ShowNetDown { get; set; }
    /// <summary>Show network upload.</summary>
    public bool ShowNetUp { get; set; }
    /// <summary>Show battery %.</summary>
    public bool ShowBatteryPct { get; set; }
    /// <summary>Show battery power W.</summary>
    public bool ShowBatteryPower { get; set; }
    /// <summary>Show system clock.</summary>
    public bool ShowSystemClock { get; set; }
    /// <summary>Show hardware limit indicators.</summary>
    public bool ShowLimitIndicators { get; set; }

    /// <summary>Captures layout and metric flags from a <see cref="GamingOsdConfig"/>.</summary>
    public static GamingOsdPresetProfile FromConfig(GamingOsdConfig osd)
    {
        return new()
        {
            Layout = osd.Layout,
            GraphHeightPx = osd.GraphHeightPx,
            ShowTargetProcess = osd.ShowTargetProcess,
            ShowInlineBars = osd.ShowInlineBars,
            ShowFps = osd.ShowFps,
            ShowOnePercentLow = osd.ShowOnePercentLow,
            ShowZeroPointOnePercentLow = osd.ShowZeroPointOnePercentLow,
            ShowMinFps = osd.ShowMinFps,
            ShowAvgFps = osd.ShowAvgFps,
            ShowMaxFps = osd.ShowMaxFps,
            ShowPresentMode = osd.ShowPresentMode,
            ShowFrameTimeMs = osd.ShowFrameTimeMs,
            ShowFrameTimeGraph = osd.ShowFrameTimeGraph,
            ShowGpuUsage = osd.ShowGpuUsage,
            ShowGpuTemp = osd.ShowGpuTemp,
            ShowGpuClock = osd.ShowGpuClock,
            ShowGpuMemClock = osd.ShowGpuMemClock,
            ShowGpuPower = osd.ShowGpuPower,
            ShowVram = osd.ShowVram,
            ShowVramPct = osd.ShowVramPct,
            ShowGpuFan = osd.ShowGpuFan,
            ShowGpuFanPct = osd.ShowGpuFanPct,
            ShowCpuUsage = osd.ShowCpuUsage,
            ShowCpuTemp = osd.ShowCpuTemp,
            ShowCpuClock = osd.ShowCpuClock,
            ShowCpuPower = osd.ShowCpuPower,
            ShowCpuFan = osd.ShowCpuFan,
            ShowRamUsed = osd.ShowRamUsed,
            ShowRamPct = osd.ShowRamPct,
            ShowCommitUsed = osd.ShowCommitUsed,
            ShowDiskIo = osd.ShowDiskIo,
            ShowDiskTemp = osd.ShowDiskTemp,
            ShowNetDown = osd.ShowNetDown,
            ShowNetUp = osd.ShowNetUp,
            ShowBatteryPct = osd.ShowBatteryPct,
            ShowBatteryPower = osd.ShowBatteryPower,
            ShowSystemClock = osd.ShowSystemClock,
            ShowLimitIndicators = osd.ShowLimitIndicators,
        };
    }

    /// <summary>Applies this saved profile's layout and metric flags to <paramref name="osd"/>.</summary>
    public void ApplyTo(GamingOsdConfig osd)
    {
        osd.Layout = Layout is "vertical" or "horizontal" or "compact-grid" ? Layout : "vertical";
        osd.GraphHeightPx = Math.Clamp(GraphHeightPx, 20, 64);
        osd.ShowTargetProcess = ShowTargetProcess;
        osd.ShowInlineBars = ShowInlineBars;
        osd.ShowFps = ShowFps;
        osd.ShowOnePercentLow = ShowOnePercentLow;
        osd.ShowZeroPointOnePercentLow = ShowZeroPointOnePercentLow;
        osd.ShowMinFps = ShowMinFps;
        osd.ShowAvgFps = ShowAvgFps;
        osd.ShowMaxFps = ShowMaxFps;
        osd.ShowPresentMode = ShowPresentMode;
        osd.ShowFrameTimeMs = ShowFrameTimeMs;
        osd.ShowFrameTimeGraph = ShowFrameTimeGraph;
        osd.ShowGpuUsage = ShowGpuUsage;
        osd.ShowGpuTemp = ShowGpuTemp;
        osd.ShowGpuClock = ShowGpuClock;
        osd.ShowGpuMemClock = ShowGpuMemClock;
        osd.ShowGpuPower = ShowGpuPower;
        osd.ShowVram = ShowVram;
        osd.ShowVramPct = ShowVramPct;
        osd.ShowGpuFan = ShowGpuFan;
        osd.ShowGpuFanPct = ShowGpuFanPct;
        osd.ShowCpuUsage = ShowCpuUsage;
        osd.ShowCpuTemp = ShowCpuTemp;
        osd.ShowCpuClock = ShowCpuClock;
        osd.ShowCpuPower = ShowCpuPower;
        osd.ShowCpuFan = ShowCpuFan;
        osd.ShowRamUsed = ShowRamUsed;
        osd.ShowRamPct = ShowRamPct;
        osd.ShowCommitUsed = ShowCommitUsed;
        osd.ShowDiskIo = ShowDiskIo;
        osd.ShowDiskTemp = ShowDiskTemp;
        osd.ShowNetDown = ShowNetDown;
        osd.ShowNetUp = ShowNetUp;
        osd.ShowBatteryPct = ShowBatteryPct;
        osd.ShowBatteryPower = ShowBatteryPower;
        osd.ShowSystemClock = ShowSystemClock;
        osd.ShowLimitIndicators = ShowLimitIndicators;
    }
}