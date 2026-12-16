using System.Reflection;
using FluentAssertions;
using LocalTelemetry.Core.Config;
using Xunit;

namespace LocalTelemetry.Core.Tests.Config;

[Collection("TrafficHistory")]
public sealed class AppSettingsTests : IDisposable
{
    private readonly string _tempDir;

    public AppSettingsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "LocalTelemetryTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        AppSettings.InitPaths(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) { Directory.Delete(_tempDir, true); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        AppSettings.InitPaths(Path.GetTempPath());
    }

    [Fact]
    public void InitPaths_PortableMode_SetsPathsUnderExeDir()
    {
        AppSettings.InitPaths(_tempDir);

        AppSettings.ConfigPath.Should().Be(Path.Combine(_tempDir, "settings.json"));
        AppSettings.NetUsagePath.Should().Be(Path.Combine(_tempDir, "internet_usage.jsonl"));
        AppSettings.LogsDir.Should().Be(Path.Combine(_tempDir, "logs"));
        AppSettings.SystemLogPath.Should().Be(Path.Combine(_tempDir, "logs", "lt_system.log"));
        AppSettings.HardwareStatePath.Should().Be(Path.Combine(_tempDir, "hardware_state.json"));
        AppSettings.MetricsLogPath.Should().Contain("lt_");
        AppSettings.MetricsLogPath.Should().Contain("logs");
    }

    [Fact]
    public void InitPaths_NormalMode_CreatesDataDirectoryAndSetsPaths()
    {
        string subDir = Path.Combine(_tempDir, "SubExeDir");
        Directory.CreateDirectory(subDir);
        File.WriteAllText(Path.Combine(subDir, "app.mode"), "");

        AppSettings.InitPaths(subDir);

        AppSettings.ConfigPath.Should().Contain("LocalTelemetry");
        AppSettings.LogsDir.Should().Contain("LocalTelemetry");
        AppSettings.LogsDir.Should().EndWith("logs");
    }

    [Fact]
    public void Load_FileDoesNotExist_CreatesDefaultsAndSaves()
    {
        AppSettings settings = AppSettings.Load();

        settings.Should().NotBeNull();
        File.Exists(AppSettings.ConfigPath).Should().BeTrue();
        settings.Monitoring.EnableCpu.Should().BeTrue();
        settings.Overlay.Placement.Should().Be("left");
        settings.Alerts.CpuTempMaxC.Should().Be(90f);
    }

    [Fact]
    public void Load_ValidJsonFile_DeserializesCorrectly()
    {
        AppSettings custom = new()
        {
            RunAtStartup = true,
            ShowSystemTrayIcon = false,
            EnableFileLogging = false,
            WindowTheme = "dark",
            Monitoring = new MonitoringConfig { PollIntervalMs = 2000 },
            Overlay = new OverlayConfig { Visible = true }
        };
        custom.Save();

        AppSettings reloaded = AppSettings.Load();

        reloaded.RunAtStartup.Should().BeTrue();
        reloaded.ShowSystemTrayIcon.Should().BeFalse();
        reloaded.EnableFileLogging.Should().BeFalse();
        reloaded.WindowTheme.Should().Be("dark");
        reloaded.Monitoring.PollIntervalMs.Should().Be(2000);
        reloaded.Overlay.Visible.Should().BeTrue();
    }

    [Fact]
    public void Save_WhenBothTrayAndOverlayDisabled_EnforcesTrayEnabledGuardrail()
    {
        AppSettings settings = new()
        {
            ShowSystemTrayIcon = false,
            Overlay = new OverlayConfig { Visible = false }
        };
        settings.Save();

        settings.ShowSystemTrayIcon.Should().BeTrue();
        AppSettings reloaded = AppSettings.Load();
        reloaded.ShowSystemTrayIcon.Should().BeTrue();
    }

    [Fact]
    public void Load_NullJson_CreatesFreshDefaults()
    {
        File.WriteAllText(AppSettings.ConfigPath, "null");

        AppSettings loaded = AppSettings.Load();

        loaded.Should().NotBeNull();
    }

    [Fact]
    public void Load_CorruptJsonFile_BacksUpCorruptFileAndCreatesFresh()
    {
        File.WriteAllText(AppSettings.ConfigPath, "{ corrupt json ... invalid syntax }");

        AppSettings loaded = AppSettings.Load();

        loaded.Should().NotBeNull();
        File.Exists(AppSettings.ConfigPath + ".corrupt").Should().BeTrue();
        File.ReadAllText(AppSettings.ConfigPath + ".corrupt").Should().Contain("{ corrupt json");
    }

    [Fact]
    public void Load_LockedFile_BackupFailsGracefully()
    {
        using (FileStream fs = new(AppSettings.ConfigPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            fs.Write(System.Text.Encoding.UTF8.GetBytes("{ corrupt"));
            fs.Flush();

            AppSettings loaded = AppSettings.Load();
            loaded.Should().NotBeNull();
        }

        AppSettings.InitPaths(_tempDir);
    }

    [Fact]
    public void Load_CorruptJsonBackupThrows_HandlesBackupException()
    {
        File.WriteAllText(AppSettings.ConfigPath, "{ invalid json }");
        PropertyInfo? prop = typeof(AppSettings).GetProperty("ConfigPath", BindingFlags.Public | BindingFlags.Static);
        prop!.SetValue(null, "Z:\\InvalidFolder\\settings.json");

        AppSettings loaded = AppSettings.Load();
        loaded.Should().NotBeNull();

        AppSettings.InitPaths(_tempDir);
    }

    [Fact]
    public void Load_MigratesMissingMetricColorsOnly()
    {
        string json = """
    {
      "overlay": {
        "metricColors": {
          "cpu_pct": "#123456"
        },
        "groupColors": {
          "cpu": "#0068B5",
          "gpu": "#76B900",
          "ram": "#005BAB",
          "network": "#006DB6",
          "battery": "#005691",
          "disk": "#1428A0"
        }
      }
    }
    """;
        File.WriteAllText(AppSettings.ConfigPath, json);

        AppSettings settings = AppSettings.Load();

        settings.Overlay.MetricColors.Should().ContainKey("gpu_temp");
        settings.Overlay.MetricColors["cpu_pct"].Should().Be("#123456");
    }

    [Fact]
    public void Load_MigratesMissingGroupColorsOnly()
    {
        Dictionary<string, string> defaults = Core.Models.BrandColorDefaults.BuildDefaultMetricColors();
        string json = $$"""
    {
      "overlay": {
        "metricColors": {{System.Text.Json.JsonSerializer.Serialize(defaults)}},
        "groupColors": {
          "cpu": "#0068B5"
        }
      }
    }
    """;
        File.WriteAllText(AppSettings.ConfigPath, json);

        AppSettings settings = AppSettings.Load();

        settings.Overlay.GroupColors.Should().ContainKey("gpu");
    }

    [Fact]
    public void Save_HandlesFileWriteExceptionGracefully()
    {
        AppSettings settings = new();
        PropertyInfo? prop = typeof(AppSettings).GetProperty("ConfigPath", BindingFlags.Public | BindingFlags.Static);
        prop!.SetValue(null, "Z:\\InvalidDrivePath\\settings.json");

        Action act = settings.Save;
        act.Should().NotThrow();

        AppSettings.InitPaths(_tempDir);
    }

    [Fact]
    public void ConfigSubModels_AllPropertiesCoverage()
    {
        AppSettings appSettings = new()
        {
            RunAtStartup = true,
            ShowSystemTrayIcon = true,
            EnableFileLogging = false,
            WindowTheme = "custom"
        };
        appSettings.RunAtStartup.Should().BeTrue();
        appSettings.ShowSystemTrayIcon.Should().BeTrue();
        appSettings.EnableFileLogging.Should().BeFalse();
        appSettings.WindowTheme.Should().Be("custom");

        MonitoringConfig monitoring = new()
        {
            PollIntervalMs = 2000,
            EnableCpu = false,
            EnableGpu = true,
            EnableRam = true,
            EnableNet = false,
            EnableDisk = false,
            EnableBattery = false,
            UseFahrenheit = true,
            UseNetBits = true,
            PreferredNic = "eth0",
            GpuUsageSource = "wddm",
            LogCpuMode = 2,
            LogGpuMode = 0,
            LogRamMode = 1,
            LogNetMode = 0,
            LogDiskMode = 1,
            LogBatteryMode = 2
        };

        monitoring.PollIntervalMs.Should().Be(2000);
        monitoring.EnableCpu.Should().BeFalse();
        monitoring.EnableGpu.Should().BeTrue();
        monitoring.EnableRam.Should().BeTrue();
        monitoring.EnableNet.Should().BeFalse();
        monitoring.EnableDisk.Should().BeFalse();
        monitoring.EnableBattery.Should().BeFalse();
        monitoring.UseFahrenheit.Should().BeTrue();
        monitoring.UseNetBits.Should().BeTrue();
        monitoring.PreferredNic.Should().Be("eth0");
        monitoring.GpuUsageSource.Should().Be("wddm");
        monitoring.LogCpuMode.Should().Be(2);
        monitoring.LogGpuMode.Should().Be(0);
        monitoring.LogRamMode.Should().Be(1);
        monitoring.LogNetMode.Should().Be(0);
        monitoring.LogDiskMode.Should().Be(1);
        monitoring.LogBatteryMode.Should().Be(2);
        appSettings.Monitoring = monitoring;
        appSettings.Monitoring.Should().BeSameAs(monitoring);

        OverlayConfig overlay = new()
        {
            Visible = true,
            Placement = "right",
            PlacementOffset = 10,
            DoubleClickAction = "taskmanager",
            Opacity = 80,
            ScalePct = 120,
            FontSizePx = 16f,
            FontBold = true,
            LabelColor = "#000000",
            ValueColor = "#FFFFFF",
            BgColor = "#222222",
            MetricColors = new Dictionary<string, string> { ["cpu_pct"] = "#FF0000" },
            GroupColors = new Dictionary<string, string> { ["cpu"] = "#00FF00" },
            DefaultMetricColors = new Dictionary<string, string> { ["cpu_pct"] = "#0000FF" },
            FollowWindowsTheme = false,
            UserCustomizedMetricColors = ["cpu_pct"],
            UserCustomizedGroupColors = ["cpu"],
            Columns = [["cpu_pct", "gpu_pct"]]
        };

        overlay.Visible.Should().BeTrue();
        overlay.Placement.Should().Be("right");
        overlay.PlacementOffset.Should().Be(10);
        overlay.DoubleClickAction.Should().Be("taskmanager");
        overlay.Opacity.Should().Be(80);
        overlay.ScalePct.Should().Be(120);
        overlay.FontSizePx.Should().Be(16f);
        overlay.FontBold.Should().BeTrue();
        overlay.LabelColor.Should().Be("#000000");
        overlay.ValueColor.Should().Be("#FFFFFF");
        overlay.BgColor.Should().Be("#222222");
        overlay.MetricColors.Should().ContainKey("cpu_pct");
        overlay.GroupColors.Should().ContainKey("cpu");
        overlay.DefaultMetricColors.Should().ContainKey("cpu_pct");
        overlay.FollowWindowsTheme.Should().BeFalse();
        overlay.UserCustomizedMetricColors.Should().Contain("cpu_pct");
        overlay.UserCustomizedGroupColors.Should().Contain("cpu");
        overlay.Columns.Should().HaveCount(1);
        overlay.Columns[0].Should().HaveCount(2);
        appSettings.Overlay = overlay;
        appSettings.Overlay.Should().BeSameAs(overlay);

        AlertConfig alerts = new()
        {
            Enabled = true,
            AlertCpuTemp = true,
            AlertGpuTemp = true,
            AlertCpuUsage = true,
            AlertRamUsage = true,
            AlertGpuUsage = true,
            AlertGpuVram = true,
            AlertBatteryLow = true,
            AlertCpuFreq = true,
            AlertCpuPower = true,
            AlertGpuFreq = true,
            AlertGpuPower = true,
            CpuTempMaxC = 85f,
            GpuTempMaxC = 80f,
            CpuUsageMaxPct = 90f,
            RamUsageMaxPct = 95f,
            GpuUsageMaxPct = 90f,
            GpuVramMaxMb = 8000f,
            BatteryLowPct = 15f,
            CpuFreqMinMhz = 1000f,
            CpuPowerMaxW = 100f,
            GpuFreqMinMhz = 500f,
            GpuPowerMaxW = 200f,
            ShowToastNotif = false,
            FlashOverlay = false,
            CooldownSecs = 30,
            FireOncePerSession = true
        };

        alerts.Enabled.Should().BeTrue();
        alerts.AlertCpuTemp.Should().BeTrue();
        alerts.AlertGpuTemp.Should().BeTrue();
        alerts.AlertCpuUsage.Should().BeTrue();
        alerts.AlertRamUsage.Should().BeTrue();
        alerts.AlertGpuUsage.Should().BeTrue();
        alerts.AlertGpuVram.Should().BeTrue();
        alerts.AlertBatteryLow.Should().BeTrue();
        alerts.AlertCpuFreq.Should().BeTrue();
        alerts.AlertCpuPower.Should().BeTrue();
        alerts.AlertGpuFreq.Should().BeTrue();
        alerts.AlertGpuPower.Should().BeTrue();
        alerts.CpuTempMaxC.Should().Be(85f);
        alerts.GpuTempMaxC.Should().Be(80f);
        alerts.CpuUsageMaxPct.Should().Be(90f);
        alerts.RamUsageMaxPct.Should().Be(95f);
        alerts.GpuUsageMaxPct.Should().Be(90f);
        alerts.GpuVramMaxMb.Should().Be(8000f);
        alerts.BatteryLowPct.Should().Be(15f);
        alerts.CpuFreqMinMhz.Should().Be(1000f);
        alerts.CpuPowerMaxW.Should().Be(100f);
        alerts.GpuFreqMinMhz.Should().Be(500f);
        alerts.GpuPowerMaxW.Should().Be(200f);
        alerts.ShowToastNotif.Should().BeFalse();
        alerts.FlashOverlay.Should().BeFalse();
        alerts.CooldownSecs.Should().Be(30);
        alerts.FireOncePerSession.Should().BeTrue();
        appSettings.Alerts = alerts;
        appSettings.Alerts.Should().BeSameAs(alerts);

        NetUsageConfig netUsage = new() { Enabled = false };
        netUsage.Enabled.Should().BeFalse();
        appSettings.NetUsage = netUsage;
        appSettings.NetUsage.Should().BeSameAs(netUsage);
    }

    [Fact]
    public void InitPaths_LogsDirBlockedByFile_CatchesExceptionAndFallsBack()
    {
        string subDir = Path.Combine(_tempDir, "BlockedLogsDir");
        Directory.CreateDirectory(subDir);
        File.WriteAllText(Path.Combine(subDir, "logs"), "blocked by file");

        AppSettings.LastDirectoryError = null;
        AppSettings.InitPaths(subDir);

        AppSettings.LastDirectoryError.Should().NotBeNull();
        AppSettings.LogsDir.Should().Be(subDir);
    }

    [Fact]
    public void UpdateConfig_DefaultIncludePrereleases_RespectsVersionAndExplicitOverrides()
    {
        bool originalDefault = UpdateConfig.DefaultIncludePrereleases;
        try
        {
            // Test beta mode default
            UpdateConfig.DefaultIncludePrereleases = true;
            UpdateConfig betaCfg = new();
            betaCfg.IncludePrereleases.Should().BeTrue();
            betaCfg.UserExplicitlySetIncludePrereleases.Should().BeFalse();

            // Explicit user toggle
            betaCfg.IncludePrereleases = false;
            betaCfg.UserExplicitlySetIncludePrereleases = true;
            betaCfg.IncludePrereleases.Should().BeFalse();

            // Test stable mode default
            UpdateConfig.DefaultIncludePrereleases = false;
            UpdateConfig stableCfg = new();
            stableCfg.IncludePrereleases.Should().BeFalse();

            // Test config migration when running beta build
            UpdateConfig.DefaultIncludePrereleases = true;
            AppSettings appSettings = new();
            appSettings.Updates.IncludePrereleases = false;
            appSettings.Updates.UserExplicitlySetIncludePrereleases = false;
            appSettings.Save();

            AppSettings loaded = AppSettings.Load();
            loaded.Updates.IncludePrereleases.Should().BeTrue();

            // Test config migration respects explicit user setting
            loaded.Updates.IncludePrereleases = false;
            loaded.Updates.UserExplicitlySetIncludePrereleases = true;
            loaded.Save();

            AppSettings loadedExplicit = AppSettings.Load();
            loadedExplicit.Updates.IncludePrereleases.Should().BeFalse();
        }
        finally
        {
            UpdateConfig.DefaultIncludePrereleases = originalDefault;
        }
    }

    [Fact]
    public void OverlayConfig_MultiDisplay_DefaultsAndSerialization()
    {
        OverlayConfig cfg = new();
        cfg.DisplayMode.Should().Be("primary");
        cfg.EnabledDisplays.Should().ContainSingle().Which.Should().Be("primary");

        AppSettings settings = new();
        settings.Overlay.DisplayMode = "custom";
        settings.Overlay.EnabledDisplays = ["primary", "display_2", "display_3"];
        settings.Save();

        AppSettings loaded = AppSettings.Load();
        loaded.Overlay.DisplayMode.Should().Be("custom");
        loaded.Overlay.EnabledDisplays.Should().BeEquivalentTo("primary", "display_2", "display_3");
    }

    [Fact]
    public void MigrateConfig_ClampsSubSecondPollIntervalTo1000()
    {
        AppSettings settings = new();
        settings.Monitoring.PollIntervalMs = 500;
        MethodInfo method = typeof(AppSettings).GetMethod("MigrateConfig", BindingFlags.NonPublic | BindingFlags.Static)!;
        method.Invoke(null, [settings]);

        settings.Monitoring.PollIntervalMs.Should().Be(1000);
    }

    [Fact]
    public void AppSettings_CopyFrom_CopiesAllPropertiesCorrectly()
    {
        AppSettings source = new()
        {
            RunAtStartup = true,
            StartMinimized = true,
            MinimizeToTrayOnClose = false,
            ShowSystemTrayIcon = false,
            EnableFileLogging = false,
            SystemLogLevel = "Debug",
            WindowTheme = "light"
        };
        AppSettings target = new();

        target.CopyFrom(source);

        target.RunAtStartup.Should().BeTrue();
        target.StartMinimized.Should().BeTrue();
        target.MinimizeToTrayOnClose.Should().BeFalse();
        target.ShowSystemTrayIcon.Should().BeFalse();
        target.EnableFileLogging.Should().BeFalse();
        target.SystemLogLevel.Should().Be("Debug");
        target.WindowTheme.Should().Be("light");
    }

    [Fact]
    public void UpdateConfig_Properties_ReadWriteAndDefaults()
    {
        UpdateConfig cfg = new()
        {
            CheckFrequency = "daily",
            IncludePrereleases = true,
            UserExplicitlySetIncludePrereleases = true,
            LastCheckUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
        };

        cfg.CheckFrequency.Should().Be("daily");
        cfg.IncludePrereleases.Should().BeTrue();
        cfg.UserExplicitlySetIncludePrereleases.Should().BeTrue();
        cfg.LastCheckUtc.Should().Be(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
    }
}
