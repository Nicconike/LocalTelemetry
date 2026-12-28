using AwesomeAssertions;
using LocalTelemetry.App.Settings;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using Xunit;

namespace LocalTelemetry.App.Tests.Settings;

public class SettingsDtoTests
{
    [Fact]
    public void SettingsDtoMapping_ToDto_MapsAllFieldsCorrectly()
    {
        AppSettings src = new()
        {
            RunAtStartup = true,
            ShowSystemTrayIcon = true,
            EnableFileLogging = false,
            WindowTheme = "dark",
            Monitoring = new MonitoringConfig
            {
                PollIntervalMs = 500,
                UseFahrenheit = true,
                UseNetBits = true,
                PreferredNic = "Ethernet",
                EnableCpu = false,
                EnableGpu = true,
                EnableRam = true,
                EnableNet = true,
                EnableDisk = false,
                EnableBattery = true,
                GpuUsageSource = "wddm",
                LogCpuMode = 1,
                LogGpuMode = 2,
            },
            Overlay = new OverlayConfig
            {
                Visible = true,
                DoubleClickAction = "taskmanager",
                Placement = "right",
                PlacementOffset = 15,
                Opacity = 80,
                ScalePct = 110,
                FontSizePx = 16f,
                FontBold = true,
                LabelColor = "#111111",
                BgColor = "#222222",
                ValueColor = "#333333",
                FollowWindowsTheme = false,
                Columns = [["cpu_pct", "gpu_pct"]]
            },
            Alerts = new AlertConfig
            {
                Enabled = true,
                AlertCpuTemp = true,
                CpuTempMaxC = 95f,
                AlertDiskTemp = true,
                DiskTempMaxC = 75,
                CooldownSecs = 120
            }
        };

        SettingsDto dto = SettingsDtoMapping.ToDto(src);

        _ = dto.RunAtStartup.Should().BeTrue();
        _ = dto.ShowSystemTrayIcon.Should().BeTrue();
        _ = dto.EnableFileLogging.Should().BeFalse();
        _ = dto.WindowTheme.Should().Be("dark");

        _ = dto.Monitoring.IntervalMs.Should().Be(500);
        _ = dto.Monitoring.UseFahrenheit.Should().BeTrue();
        _ = dto.Monitoring.UseNetBits.Should().BeTrue();
        _ = dto.Monitoring.PreferredNic.Should().Be("Ethernet");
        _ = dto.Monitoring.TrackCpu.Should().BeFalse();
        _ = dto.Monitoring.TrackGpu.Should().BeTrue();
        _ = dto.Monitoring.GpuUsageSource.Should().Be("wddm");

        _ = dto.Overlay.Visible.Should().BeTrue();
        _ = dto.Overlay.DoubleClickAction.Should().Be("taskmanager");
        _ = dto.Overlay.Position.Should().Be("right");
        _ = dto.Overlay.OffsetX.Should().Be(15);
        _ = dto.Overlay.Opacity.Should().Be(80);
        _ = dto.Overlay.Scale.Should().Be(110);
        _ = dto.Overlay.FontSizePx.Should().Be(16f);
        _ = dto.Overlay.FontBold.Should().BeTrue();

        _ = dto.Alerts.Enabled.Should().BeTrue();
        _ = dto.Alerts.AlertCpuTemp.Should().BeTrue();
        _ = dto.Alerts.CpuTempMaxC.Should().Be(95f);
        _ = dto.Alerts.AlertDiskTemp.Should().BeTrue();
        _ = dto.Alerts.DiskTempMaxC.Should().Be(75);
        _ = dto.Alerts.CooldownSecs.Should().Be(120);
        _ = dto.Alerts.SustainedSecs.Should().Be(3);
    }

    [Fact]
    public void SettingsDtoMapping_ToDto_MapsUserCustomizedGroupColors()
    {
        AppSettings src = new();
        src.Overlay.GroupColors["cpu"] = "#FF0000";
        src.Overlay.GroupColors["gpu"] = "#00FF00";
        _ = src.Overlay.UserCustomizedGroupColors.Add("cpu");
        _ = src.Overlay.UserCustomizedGroupColors.Add("gpu");

        SettingsDto dto = SettingsDtoMapping.ToDto(src);

        _ = dto.Overlay.GroupColors.Should().Contain("cpu", "#FF0000");
        _ = dto.Overlay.GroupColors.Should().Contain("gpu", "#00FF00");
        _ = dto.Overlay.UserCustomizedGroupColors.Should().Contain("cpu");
        _ = dto.Overlay.UserCustomizedGroupColors.Should().Contain("gpu");
    }

    [Fact]
    public void SettingsDtoMapping_ApplyTo_RestoresUserCustomizedGroupColors()
    {
        AppSettings target = new();
        SettingsDto dto = new()
        {
            Overlay = new OverlayDto
            {
                GroupColors = new Dictionary<string, string>
                {
                    ["cpu"] = "#FF0000",
                    ["gpu"] = "#00FF00",
                },
                UserCustomizedGroupColors = ["cpu"],
            },
        };

        SettingsDtoMapping.ApplyTo(target, dto);

        _ = target.Overlay.GroupColors.Should().Contain("cpu", "#FF0000");
        _ = target.Overlay.GroupColors.Should().Contain("gpu", "#00FF00");
        _ = target.Overlay.UserCustomizedGroupColors.Should().Equal("cpu");
    }

    [Fact]
    public void SettingsDtoMapping_ApplyTo_UpdatesAppSettings()
    {
        AppSettings target = new();

        SettingsDto dto = new()
        {
            RunAtStartup = true,
            ShowSystemTrayIcon = true,
            EnableFileLogging = true,
            WindowTheme = "custom",
            Monitoring = new MonitoringDto
            {
                IntervalMs = 2000,
                UseFahrenheit = true,
                UseNetBits = true,
                PreferredNic = "WiFi",
                TrackCpu = true,
                TrackGpu = false,
                TrackRam = true,
                TrackNet = false,
                TrackDisk = false,
                TrackBattery = false,
                GpuUsageSource = "driver",
            },
            Overlay = new OverlayDto
            {
                Visible = true,
                DoubleClickAction = "settings",
                Position = "center",
                OffsetX = 50,
                Opacity = 90,
                Scale = 100,
                FontSizePx = 12f,
                FontBold = false,
                LabelColor = "#AAAAAA",
                BgColor = "#BBBBBB",
                TextColor = "#CCCCCC",
                FollowWindowsTheme = true,
                Columns = [["ram_pct", "ram_used"]]
            },
            Alerts = new AlertsDto
            {
                Enabled = true,
                AlertRamUsage = true,
                RamUsageMaxPct = 88f,
                SustainedSecs = 5,
                CooldownSecs = 45
            }
        };

        SettingsDtoMapping.ApplyTo(target, dto);

        _ = target.RunAtStartup.Should().BeTrue();
        _ = target.ShowSystemTrayIcon.Should().BeTrue();
        _ = target.WindowTheme.Should().Be("custom");

        _ = target.Monitoring.PollIntervalMs.Should().Be(2000);
        _ = target.Monitoring.UseFahrenheit.Should().BeTrue();
        _ = target.Monitoring.PreferredNic.Should().Be("WiFi");
        _ = target.Monitoring.EnableGpu.Should().BeFalse();

        _ = target.Overlay.Visible.Should().BeTrue();
        _ = target.Overlay.Placement.Should().Be("right");
        _ = target.Overlay.PlacementOffset.Should().Be(50);
        _ = target.Overlay.Columns.SelectMany(c => c).Should().Contain("ram_pct");

        _ = target.Alerts.Enabled.Should().BeTrue();
        _ = target.Alerts.AlertRamUsage.Should().BeTrue();
        _ = target.Alerts.RamUsageMaxPct.Should().Be(88f);
        _ = target.Alerts.SustainedSecs.Should().Be(5);
    }

    [Fact]
    public void ApplyTo_WhenBothTrayAndOverlayDisabled_EnforcesTrayEnabledGuardrail()
    {
        AppSettings target = new();
        SettingsDto dto = new()
        {
            ShowSystemTrayIcon = false,
            Overlay = new OverlayDto { Visible = false }
        };

        SettingsDtoMapping.ApplyTo(target, dto);

        _ = target.ShowSystemTrayIcon.Should().BeTrue("at least one entry point must remain enabled to prevent lockout");
        _ = target.Overlay.Visible.Should().BeFalse();
    }

    [Fact]
    public void SettingsDtoMapping_PlacementMapping_CenterAndCustom_MapsCorrectly()
    {
        AppSettings src1 = new();
        src1.Overlay.Placement = "center";
        SettingsDto dto1 = SettingsDtoMapping.ToDto(src1);
        _ = dto1.Overlay.Position.Should().Be("left");

        AppSettings src2 = new();
        src2.Overlay.Placement = "unknown";
        SettingsDto dto2 = SettingsDtoMapping.ToDto(src2);
        _ = dto2.Overlay.Position.Should().Be("right");
    }

    [Fact]
    public void SettingsDtoMapping_TaskbarAlignment_And_BesideApps_Roundtrip()
    {
        AppSettings src = new();
        src.Overlay.Placement = "beside_apps";

        TaskbarEmbedder.IsTaskbarCenteredOverride = () => false;
        try
        {
            SettingsDto dto = SettingsDtoMapping.ToDto(src);
            _ = dto.Overlay.Position.Should().Be("left");
            _ = dto.Overlay.TaskbarAlignment.Should().Be("left");

            AppSettings target = new();
            SettingsDtoMapping.ApplyTo(target, dto);
            _ = target.Overlay.Placement.Should().Be("left");
        }
        finally
        {
            TaskbarEmbedder.IsTaskbarCenteredOverride = null;
        }
    }

    [Fact]
    public void SettingsDtoMapping_ApplyTo_CoversNullCollectionsFallbacksAndUpdates()
    {
        AppSettings target = new();
        target.Updates.IncludePrereleases = false;

        SettingsDto dto = SettingsDtoMapping.ToDto(target);
        dto.Overlay.Position = "beside_apps";
        dto.Overlay.LayoutPreset = "";
        dto.Overlay.DisplayMode = "";
        dto.Overlay.MetricColors = [];
        dto.Overlay.GroupColors = [];
        dto.Overlay.UserCustomizedMetricColors = [];
        dto.Overlay.UserCustomizedGroupColors = [];
        dto.Overlay.DefaultMetricColors = [];
        dto.Overlay.Columns = null!;
        dto.Overlay.EnabledDisplays = [];
        dto.Alerts.SustainedSecs = 0;
        dto.Alerts.NetMonthlyMaxGb = 0;
        dto.Alerts.AlertNetMonthly = true;
        dto.Updates = new UpdateConfigDto { CheckFrequency = null!, IncludePrereleases = true };

        SettingsDtoMapping.ApplyTo(target, dto);

        _ = target.Overlay.Placement.Should().Be("left");
        _ = target.Overlay.DisplayMode.Should().Be("primary");
        _ = target.Overlay.EnabledDisplays.Should().ContainSingle().Which.Should().Be("primary");
        _ = target.Alerts.SustainedSecs.Should().Be(3);
        _ = target.Alerts.AlertNetMonthly.Should().BeFalse();
        _ = target.Updates.CheckFrequency.Should().Be("weekly");
        _ = target.Updates.IncludePrereleases.Should().BeTrue();
        _ = target.Updates.UserExplicitlySetIncludePrereleases.Should().BeTrue();

        // Null Updates DTO is handled gracefully
        dto.Updates = null!;
        SettingsDtoMapping.ApplyTo(target, dto);
        _ = target.Updates.IncludePrereleases.Should().BeTrue();
    }
}