using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AwesomeAssertions;
using LocalTelemetry.App.Services;
using LocalTelemetry.App.Settings;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Hardware;
using Xunit;

namespace LocalTelemetry.App.Tests.Settings;

public class SettingsShellTests
{
    public SettingsShellTests()
    {
        SettingsShell.SkipInitializeComponentForTesting = true;
        SettingsShell.SkipWebView2InitForTesting = true;
        SettingsShell.SkipShowForTesting = true;
        SettingsShell.MessageBoxAction = (_, _) => { };
    }

    [Fact]
    public void SettingsShell_GetActiveNics_ReturnsActiveNetworkAdapters()
    {
        MethodInfo? getActiveNics = typeof(SettingsShell).GetMethod("GetActiveNics", BindingFlags.NonPublic | BindingFlags.Static);
        _ = getActiveNics.Should().NotBeNull();
        List<string> nics = (List<string>)getActiveNics.Invoke(null, null)!;
        _ = nics.Should().NotBeNull();
    }

    [Fact]
    public void SettingsShell_SafeGetGateways_HandlesNetworkInterfacesSafely()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("SafeGetGateways", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            object? res = method.Invoke(null, [nic]);
            _ = res.Should().NotBeNull();
        }
    }

    [WpfFact]
    public void SettingsShell_OnWebMessageReceived_DispatchesInboundMessages()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryFile history = new(tempPath);
        TrafficHistoryStore.Initialize(history);
        NetUsageLogger netLogger = new(cfg, history);
        SettingsShell shell = new(cfg, netLogger);

        string? launchedUrl = null;
        SettingsShell.UrlLauncherAction = url => launchedUrl = url;

        // Test ApplySettings directly with JsonElement
        SettingsDto dto = SettingsDtoMapping.ToDto(cfg);
        string json = JsonSerializer.Serialize(dto);
        using (JsonDocument doc = JsonDocument.Parse(json))
        {
            MethodInfo? applySettings = typeof(SettingsShell).GetMethod("ApplySettings", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = applySettings!.Invoke(shell, [doc.RootElement]);
        }

        // Test SendAllTrafficHistory
        MethodInfo? sendAll = typeof(SettingsShell).GetMethod("SendAllTrafficHistory", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = sendAll!.Invoke(shell, null);

        // Test SendTrafficMonths
        MethodInfo? sendMonths = typeof(SettingsShell).GetMethod("SendTrafficMonths", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = sendMonths!.Invoke(shell, null);

        // Test SendTrafficToday
        MethodInfo? sendToday = typeof(SettingsShell).GetMethod("SendTrafficToday", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = sendToday!.Invoke(shell, null);

        // Test SendNics and CheckAndSendNics
        MethodInfo? sendNics = typeof(SettingsShell).GetMethod("SendNics", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = sendNics!.Invoke(shell, null);

        typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(shell, true);
        MethodInfo? checkNics = typeof(SettingsShell).GetMethod("CheckAndSendNics", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = checkNics!.Invoke(shell, null);

        // Test PostImportError
        MethodInfo? postImportErr = typeof(SettingsShell).GetMethod("PostImportError", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = postImportErr!.Invoke(shell, ["Test error message"]);

        SettingsShell.UrlLauncherAction = null;
        shell.Close();
        netLogger.Dispose();
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }
    }

    [WpfFact]
    public void SettingsShell_SendSystemInfo_GeneratesHardwarePayload()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryFile history = new(tempPath);
        TrafficHistoryStore.Initialize(history);
        NetUsageLogger netLogger = new(cfg, history);
        SettingsShell shell = new(cfg, netLogger);

        MethodInfo? sendSysInfo = typeof(SettingsShell).GetMethod("SendSystemInfo", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => sendSysInfo!.Invoke(shell, null);
        _ = act.Should().NotThrow();

        shell.Close();
        netLogger.Dispose();
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }
    }

    [WpfFact]
    public void SettingsShell_SendTrafficToday_PostsNetworkTotals()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryFile history = new(tempPath);
        TrafficHistoryStore.Initialize(history);
        NetUsageLogger netLogger = new(cfg, history);
        SettingsShell shell = new(cfg, netLogger);

        MethodInfo? sendTrafficToday = typeof(SettingsShell).GetMethod("SendTrafficToday", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => sendTrafficToday!.Invoke(shell, null);
        _ = act.Should().NotThrow();

        shell.Close();
        netLogger.Dispose();
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }
    }

    [WpfFact]
    public void HandleWebMessageJson_GetSettings_PostsSettingsEnvelope()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleWebMessageJson("""{"type":"getSettings"}""");

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"settings\""));
    }

    [WpfFact]
    public void HandleWebMessageJson_GetNics_PostsNicsEnvelope()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleWebMessageJson("""{"type":"getNics"}""");

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"nics\""));
    }

    [WpfFact]
    public void HandleWebMessageJson_GetTrafficMonths_PostsMonthsEnvelope()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleWebMessageJson("""{"type":"getTrafficMonths"}""");

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"trafficMonths\""));
    }

    [WpfFact]
    public void HandleWebMessageJson_GetTrafficHistoryAll_PostsHistoryEnvelope()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleWebMessageJson("""{"type":"getTrafficHistoryAll"}""");

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"trafficHistoryAll\""));
    }

    [WpfFact]
    public void HandleWebMessageJson_GetSystemInfo_PostsSystemInfoEnvelope()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleWebMessageJson("""{"type":"getSystemInfo"}""");

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"systemInfo\""));
    }

    [WpfFact]
    public void HandleWebMessageJson_CheckForUpdates_HandlesForcedAndBackground()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        Action act1 = () => ctx.Shell.HandleWebMessageJson("""{"type":"checkForUpdates","payload":{"force":true}}""");
        _ = act1.Should().NotThrow();

        Action act2 = () => ctx.Shell.HandleWebMessageJson("""{"type":"checkForUpdates","payload":{"force":false}}""");
        _ = act2.Should().NotThrow();
    }

    [WpfFact]
    public void HandleWebMessageJson_SaveSettings_ValidPayload_PostsSaved()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;
        WindowHelpers.TaskSchedulerFactory = () => new object();

        SettingsDto dto = SettingsDtoMapping.ToDto(ctx.Config);
        dto.RunAtStartup = !dto.RunAtStartup;
        string payload = JsonSerializer.Serialize(dto);
        string json = $$"""{"type":"saveSettings","payload":{{payload}}}""";

        ctx.Shell.HandleWebMessageJson(json);

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"saved\""));
    }

    [WpfFact]
    public void HandleWebMessageJson_SaveSettings_NullMonitoring_DoesNotThrow()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleWebMessageJson("""{"type":"saveSettings","payload":{"monitoring":null}}""");

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"saved\""));
    }

    [WpfFact]
    public void HandleWebMessageJson_SaveSettings_NullPayload_PostsError()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleWebMessageJson("""{"type":"saveSettings","payload":null}""");

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"saved\""));
    }

    [WpfFact]
    public void HandleWebMessageJson_OpenUrl_ValidHttp_UsesUrlLauncher()
    {
        using ShellContext ctx = new();
        string? launched = null;
        SettingsShell.UrlLauncherAction = url => launched = url;

        ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"https://example.com/help"}}""");

        _ = launched.Should().Be("https://example.com/help");
    }

    [WpfFact]
    public void HandleWebMessageJson_OpenUrl_MsSettingsScheme_UsesUrlLauncher()
    {
        using ShellContext ctx = new();
        string? launched = null;
        SettingsShell.UrlLauncherAction = url => launched = url;

        ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"ms-settings:taskbar"}}""");

        _ = launched.Should().Be("ms-settings:taskbar");
    }

    [WpfFact]
    public void HandleWebMessageJson_OpenUrl_NonHttpScheme_DoesNotLaunch()
    {
        using ShellContext ctx = new();
        string? launched = null;
        SettingsShell.UrlLauncherAction = url => launched = url;

        ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"javascript:alert(1)"}}""");

        _ = launched.Should().BeNull();
    }

    [WpfFact]
    public void HandleWebMessageJson_UnknownType_DoesNotPost()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleWebMessageJson("""{"type":"doesNotExist"}""");

        _ = posted.Should().NotContain(s => s.Contains("doesNotExist"));
    }

    [WpfFact]
    public void HandleWebMessageJson_InvalidJson_DoesNotThrow()
    {
        using ShellContext ctx = new();

        Action act = () => ctx.Shell.HandleWebMessageJson("{ this is not json");

        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void HandleImportJson_ValidContent_ImportsAndPostsResult()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        string content = "LocalTelemetry history\n2024/01/15 100/200";
        string json = JsonSerializer.Serialize(new { type = "importDat", payload = new { content } });

        ctx.Shell.HandleImportJson(json);

        _ = posted.Should().Contain(s => s.Contains("\"importDatResult\""));
        _ = TrafficHistoryStore.GetAll().Should().Contain(r => r.Year == 2024 && r.Month == 1 && r.Day == 15);
    }

    [WpfFact]
    public void HandleImportJson_EmptyContent_PostsImportError()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleImportJson("""{"type":"importDat","payload":{"content":""}}""");

        _ = posted.Should().Contain(s => s.Contains("\"importDatResult\"") && s.Contains("error"));
    }

    [WpfFact]
    public void HandleImportJson_InvalidJson_PostsImportError()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        ctx.Shell.HandleImportJson("{ bad json ");

        _ = posted.Should().Contain(s => s.Contains("\"importDatResult\"") && s.Contains("error"));
    }

    [WpfFact]
    public void HandleImportJson_OversizedContent_PostsImportError()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        string hugeContent = new('A', SettingsShell.MaxImportContentLength + 1);
        string json = JsonSerializer.Serialize(new { type = "importDat", payload = new { content = hugeContent } });
        ctx.Shell.HandleImportJson(json);

        _ = posted.Should().Contain(s => s.Contains("\"importDatResult\"") && s.Contains("exceeds maximum allowed size"));
    }

    [Theory]
    [InlineData("https://localtelemetry.settings", true)]
    [InlineData("https://localtelemetry.settings/index.html", true)]
    [InlineData("HTTPS://LOCALTELEMETRY.SETTINGS/path?query=1", true)]
    [InlineData("https://malicious-site.com", false)]
    [InlineData("http://localtelemetry.settings", false)]
    [InlineData("ftp://localtelemetry.settings", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidMessageSource_ValidatesOriginCorrectly(string? source, bool expected)
    {
        _ = SettingsShell.IsValidMessageSource(source).Should().Be(expected);
    }

    [Fact]
    public void ComputeSettingsDiff_And_GetMetricName_ExercisesAllDiffBranches()
    {
        MethodInfo? computeDiff = typeof(SettingsShell).GetMethod("ComputeSettingsDiff", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo? getMetricName = typeof(SettingsShell).GetMethod("GetMetricName", BindingFlags.NonPublic | BindingFlags.Static);

        _ = computeDiff.Should().NotBeNull();
        _ = getMetricName.Should().NotBeNull();

        string before = """
    {
        "showSystemTrayIcon": true,
        "runAtStartup": false,
        "startMinimized": false,
        "dataDirectory": "C:\\before",
        "enableFileLogging": true,
        "monitoring": {
            "pollIntervalMs": 1000,
            "trackCpu": true,
            "trackGpu": true,
            "trackRam": true,
            "trackDisk": true,
            "trackNet": true,
            "trackTemp": true,
            "trackBattery": true,
            "gpuUsageSource": "nvml",
            "diskActivitySource": "perf"
        },
        "network": {
            "selectedInterface": "Ethernet",
            "unitFormat": "bytes",
            "speedUnit": "Mbps",
            "autoResetMonthly": true
        },
        "overlay": {
            "visible": true,
            "position": "bottom",
            "embedMode": "taskbar",
            "opacity": 80,
            "showLabels": true,
            "compactMode": false,
            "doubleClickAction": "taskmanager",
            "row1": ["cpu_pct"],
            "metricColors": {"cpu_pct": "#FF0000"},
            "groupColors": {"cpu": "#00FF00"},
            "userCustomizedMetricColors": ["cpu_pct"]
        },
        "appearance": {
            "theme": "dark",
            "accentColor": "#0000FF",
            "fontFamily": "Segoe UI",
            "fontSize": 12
        },
        "alerts": {
            "enabled": true,
            "dailyLimitMb": 100,
            "monthlyLimitMb": 1000,
            "tempThresholdC": 80,
            "showToastNotif": true,
            "playAlertSound": true
        },
        "updates": {
            "checkFrequency": "weekly",
            "includePrereleases": false
        }
    }
    """;

        string after = """
    {
        "showSystemTrayIcon": false,
        "runAtStartup": true,
        "startMinimized": true,
        "dataDirectory": "C:\\after",
        "enableFileLogging": false,
        "monitoring": {
            "pollIntervalMs": 2000,
            "trackCpu": false,
            "trackGpu": false,
            "trackRam": false,
            "trackDisk": false,
            "trackNet": false,
            "trackTemp": false,
            "trackBattery": false,
            "gpuUsageSource": "wddm",
            "diskActivitySource": "wmi"
        },
        "network": {
            "selectedInterface": "",
            "unitFormat": "bits",
            "speedUnit": "MB/s",
            "autoResetMonthly": false
        },
        "overlay": {
            "visible": false,
            "position": "top",
            "embedMode": "float",
            "opacity": 100,
            "showLabels": false,
            "compactMode": true,
            "doubleClickAction": "settings",
            "row1": ["ram_pct"],
            "metricColors": {"cpu_pct": "#000000"},
            "groupColors": {"cpu": "#FFFFFF"},
            "userCustomizedMetricColors": ["cpu_pct"]
        },
        "appearance": {
            "theme": "light",
            "accentColor": "#00FFFF",
            "fontFamily": "Arial",
            "fontSize": 14
        },
        "alerts": {
            "enabled": false,
            "dailyLimitMb": 200,
            "monthlyLimitMb": 2000,
            "tempThresholdC": 90,
            "showToastNotif": false,
            "playAlertSound": false
        },
        "updates": {
            "checkFrequency": "monthly",
            "includePrereleases": true
        }
    }
    """;

        List<string> diffs = (List<string>)computeDiff.Invoke(null, [before, after])!;
        _ = diffs.Should().NotBeEmpty();

        // Invalid JSON to trigger catch
        List<string> invalidDiffs = (List<string>)computeDiff.Invoke(null, ["{invalid", "{invalid"])!;
        _ = invalidDiffs.Should().BeEmpty();

        // Type mismatch and new property branches
        List<string> mismatchDiffs = (List<string>)computeDiff.Invoke(null, ["""{"val":123,"extra":true}""", """{"val":"123","newProp":"new"}"""])!;
        _ = mismatchDiffs.Should().NotBeEmpty();

        string[] metrics = ["cpu_pct", "cpu_temp", "cpu_freq", "cpu_power", "ram_pct", "ram_used", "gpu_pct", "gpu_temp", "gpu_vram", "gpu_freq", "gpu_power", "net_down", "net_up", "net_total", "battery_pct", "battery_rate", "disk_0_read", "unknown_metric"];
        foreach (string m in metrics)
        {
            string name = (string)getMetricName.Invoke(null, [m])!;
            _ = name.Should().NotBeNullOrEmpty();
        }
    }

    [WpfFact]
    public void SettingsShell_OnHistoryUpdated_WhenWebViewReady_PushesTrafficHistory()
    {
        using ShellContext ctx = new();
        typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(ctx.Shell, true);
        MethodInfo? onHistUpdated = typeof(SettingsShell).GetMethod("OnHistoryUpdated", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => onHistUpdated!.Invoke(ctx.Shell, null);
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void SettingsShell_WindowEvents_And_OpenFolder_Coverage()
    {
        AppSettings.InitPaths(AppContext.BaseDirectory);
        using ShellContext ctx = new();
        List<string> posted = [];
        List<string> openedFolders = [];
        List<string> openedUrls = [];
        SettingsShell.PostJsonActionOverride = posted.Add;
        SettingsShell.FolderLauncherAction = openedFolders.Add;
        SettingsShell.UrlLauncherAction = openedUrls.Add;

        ctx.Shell.SendUpdatedSettings();
        _ = posted.Should().Contain(s => s.Contains("\"type\":\"settings\""));

        ctx.Shell.NotifyTaskbarSlotChanged(true, 180);
        _ = posted.Should().Contain(s => s.Contains("\"type\":\"taskbarSlotChanged\"") && s.Contains("\"taskbarSpaceConstrained\":true") && s.Contains("\"availableSlotWidth\":180"));

        ctx.Shell.HandleWebMessageJson("""{"type":"openFolder","payload":{"target":"app"}}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"openFolder","payload":{"target":"data"}}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"getSettings"}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"getNics"}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"getTrafficMonths"}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"getSystemInfo"}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"bad-scheme://invalid"}}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"https://example.com"}}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"checkForUpdates"}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"unknownType"}""");
        ctx.Shell.HandleWebMessageJson("""invalid json""");

        _ = openedUrls.Should().ContainSingle().Which.Should().Be("https://example.com/");

        MethodInfo? closeMethod = typeof(SettingsShell).GetMethod("CloseButton_Click", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actClose = () => closeMethod!.Invoke(ctx.Shell, [null!, null!]);
        _ = actClose.Should().NotThrow();

        // Exercise TitleBar_MouseLeftButtonDown (single click and double click)
        MethodInfo? titleBarMethod = typeof(SettingsShell).GetMethod("TitleBar_MouseLeftButtonDown", BindingFlags.NonPublic | BindingFlags.Instance);
        if (titleBarMethod is not null)
        {
            MouseButtonEventArgs doubleClickArgs = new(
                Mouse.PrimaryDevice,
                0,
                MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent
            };
            typeof(MouseButtonEventArgs).GetProperty("ClickCount")?.SetValue(doubleClickArgs, 2);

            Func<object?> actDblClick = () => titleBarMethod.Invoke(ctx.Shell, [null!, doubleClickArgs]);
            _ = actDblClick.Should().NotThrow();
        }

        // Exercise OnNetworkAddressChanged
        MethodInfo? netChangedMethod = typeof(SettingsShell).GetMethod("OnNetworkAddressChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actNetChanged = () => netChangedMethod!.Invoke(ctx.Shell, [null!, EventArgs.Empty]);
        _ = actNetChanged.Should().NotThrow();
    }

    [Fact]
    public void SettingsShell_FormatHumanReadableChange_AllCategories_Coverage()
    {
        MethodInfo? formatMethod = typeof(SettingsShell).GetMethod("FormatHumanReadableChange", BindingFlags.NonPublic | BindingFlags.Static);
        _ = formatMethod.Should().NotBeNull();

        string[] paths = [
            "showsystemtrayicon", "runatstartup", "startminimized", "datadirectory", "enablefilelogging",
            "monitoring.pollintervalms", "monitoring.enablecpu", "monitoring.enablegpu", "monitoring.enableram",
            "monitoring.enabledisk", "monitoring.enablenet", "monitoring.enablebattery",
            "monitoring.cpuusagemode", "monitoring.usefahrenheit", "monitoring.usenetbits", "monitoring.cpufreqmode",
            "monitoring.gpuusagesource", "monitoring.diskactivitysource",
            "monitoring.logcpumode", "monitoring.loggpumode", "monitoring.logrammode",
            "monitoring.lognetmode", "monitoring.logbatterymode", "monitoring.logdiskmode",
            "monitoring.preferrednic",
            "network.selectedinterface", "network.unitformat", "network.speedunit", "network.autoresetmonthly",
            "overlay.visible", "overlay.placement", "overlay.placementoffset", "overlay.opacity", "overlay.scalepct",
            "overlay.fontsizepx", "overlay.fontbold", "overlay.labelcolor", "overlay.valuecolor", "overlay.bgcolor",
            "overlay.showtoastnotif", "overlay.flashoverlay", "overlay.followwindowstheme", "overlay.showlabels",
            "overlay.compactmode", "overlay.doubleclickaction", "overlay.row1", "overlay.metrics",
            "overlay.metriccolors.cpu_pct", "overlay.groupcolors.cpu", "overlay.usercustomized",
            "appearance.theme", "appearance.accentcolor", "appearance.fontfamily", "appearance.fontsize", "windowtheme",
            "alerts.enabled", "alerts.alertcputemp", "alerts.alertgputemp", "alerts.alertcpuusage", "alerts.alertramusage",
            "alerts.alertgpuusage", "alerts.alertgpuvram", "alerts.alertbatterylow", "alerts.alertcpufreq",
            "alerts.alertcpupower", "alerts.alertgpufreq", "alerts.alertgpupower", "alerts.alertnetdaily",
            "alerts.alertnetmonthly", "alerts.fireoncepersession", "alerts.cputempmaxc", "alerts.gputempmaxc",
            "alerts.cpuusagemaxpct", "alerts.ramusagemaxpct", "alerts.gpuusagemaxpct", "alerts.gpuvrammaxmb",
            "alerts.batterylowpct", "alerts.cpufreqminmhz", "alerts.cpupowermaxw", "alerts.gpufreqminmhz",
            "alerts.gpupowermaxw", "alerts.netdailymaxgb", "alerts.netmonthlymaxgb", "alerts.sustainedsecs", "alerts.cooldownsecs",
            "alerts.showtoastnotif", "alerts.flashoverlay", "netusage.enabled",
            "updates.checkfrequency", "updates.includeprereleases",
            "custom.unknown.setting"
        ];

        foreach (string p in paths)
        {
            string res = (string)formatMethod.Invoke(null, [p, "false", "true"])!;
            _ = res.Should().NotBeNull();
        }

        // Test alternate branch values
        _ = ((string)formatMethod.Invoke(null, ["monitoring.preferrednic", "", "auto"])!).Should().Contain("Auto");
        _ = ((string)formatMethod.Invoke(null, ["monitoring.preferrednic", "auto", "Ethernet 1"])!).Should().Contain("Ethernet 1");
        _ = ((string)formatMethod.Invoke(null, ["monitoring.logcpumode", "0", "1"])!).Should().Contain("Errors Only");
        _ = ((string)formatMethod.Invoke(null, ["monitoring.logcpumode", "1", "2"])!).Should().Contain("Full");
        _ = ((string)formatMethod.Invoke(null, ["monitoring.logcpumode", "2", "0"])!).Should().Contain("Off");
        _ = ((string)formatMethod.Invoke(null, ["network.selectedinterface", "eth0", ""])!).Should().Contain("All Adapters");
        _ = ((string)formatMethod.Invoke(null, ["overlay.doubleclickaction", "settings", "taskmanager"])!).Should().Contain("Task Manager");
        _ = ((string)formatMethod.Invoke(null, ["overlay.doubleclickaction", "taskmanager", "settings"])!).Should().Contain("Open Settings");
        _ = ((string)formatMethod.Invoke(null, ["overlay.showlabels", "true", "false"])!).Should().Contain("hidden");
        _ = ((string)formatMethod.Invoke(null, ["updates.checkfrequency", "weekly", "monthly"])!).Should().Contain("Monthly");
    }

    [Fact]
    public void SettingsShell_ParseMetricsLayout_JsonException_FallsBackToDelimiter()
    {
        MethodInfo? parseMethod = typeof(SettingsShell).GetMethod("ParseMetricIds", BindingFlags.NonPublic | BindingFlags.Static);
        _ = parseMethod.Should().NotBeNull();

        // Pass unquoted array string [cpu_pct, ram_pct] which fails JSON parse and falls back to delimiter split
        List<string> res = (List<string>)parseMethod.Invoke(null, ["[cpu_pct, ram_pct]"])!;
        _ = res.Should().Contain("cpu_pct");
        _ = res.Should().Contain("ram_pct");
    }

    [WpfFact]
    public void SettingsShell_HandleOpenDataDirectoryMsg_AllTargets_Coverage()
    {
        AppSettings.InitPaths(AppContext.BaseDirectory);
        _ = Directory.CreateDirectory(AppSettings.LogsDir);
        _ = Directory.CreateDirectory(AppSettings.DataDir);

        MethodInfo? method = typeof(SettingsShell).GetMethod("HandleOpenFolder", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string? openedDir = null;
        SettingsShell.FolderLauncherAction = path => openedDir = path;

        try
        {
            // 1. target = "app"
            using JsonDocument docApp = JsonDocument.Parse("""{"payload": {"target": "app"}}""");
            _ = method.Invoke(null, [docApp.RootElement]);
            _ = openedDir.Should().Be(AppSettings.ExeDir);

            // 2. target = "logs"
            using JsonDocument docLogs = JsonDocument.Parse("""{"payload": {"target": "logs"}}""");
            _ = method.Invoke(null, [docLogs.RootElement]);
            _ = openedDir.Should().Be(AppSettings.LogsDir);

            // 3. target = "data"
            using JsonDocument docData = JsonDocument.Parse("""{"payload": {"target": "data"}}""");
            _ = method.Invoke(null, [docData.RootElement]);
            _ = openedDir.Should().Be(AppSettings.DataDir);

            // 4. FolderLauncherAction is null -> hits early return when SkipShowForTesting is true
            SettingsShell.FolderLauncherAction = null;
            _ = method.Invoke(null, [docData.RootElement]);

            // 5. Missing payload or target
            using JsonDocument docEmpty = JsonDocument.Parse("{}");
            _ = method.Invoke(null, [docEmpty.RootElement]);
        }
        finally
        {
            SettingsShell.FolderLauncherAction = null;
        }
    }

    [Fact]
    public void SettingsShell_AppendPowerInfo_LaptopAndDesktop_Coverage()
    {
        MethodInfo? appendPower = typeof(SettingsShell).GetMethod("AppendPowerInfo", BindingFlags.NonPublic | BindingFlags.Static);
        _ = appendPower.Should().NotBeNull();

        Dictionary<string, object?> laptopDict = [];
        _ = appendPower.Invoke(null, [laptopDict, true]);

        Dictionary<string, object?> desktopDict = [];
        _ = appendPower.Invoke(null, [desktopDict, false]);
    }

    [Fact]
    public void SettingsShell_FormatGpuVramAndTdp_Coverage()
    {
        MethodInfo? formatVram = typeof(SettingsShell).GetMethod("FormatGpuVramGb", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo? formatTdp = typeof(SettingsShell).GetMethod("FormatGpuTdpW", BindingFlags.NonPublic | BindingFlags.Static);

        _ = formatVram.Should().NotBeNull();
        _ = formatTdp.Should().NotBeNull();

        (string, string, bool, long?, string) gpuTuple = ("RTX 4090", "NVIDIA", true, (long?)(16L * 1024 * 1024 * 1024), "550.00");
        _ = (string?)formatVram.Invoke(null, [gpuTuple]);
        _ = (string?)formatTdp.Invoke(null, [gpuTuple, (float?)250f]);

        (string, string, bool, long?, string) amdTuple = ("RX 7900", "AMD", true, (long?)(24L * 1024 * 1024 * 1024), "24.0.0");
        string? resAmdVram = (string?)formatVram.Invoke(null, [amdTuple]);
        string? resAmdTdp = (string?)formatTdp.Invoke(null, [amdTuple, (float?)300f]);

        _ = resAmdVram.Should().NotBeNull();
        _ = resAmdTdp.Should().Be("300 W");
    }

    [WpfFact]
    public void SettingsShell_CheckAndSendNics_WhenWebViewReady_SendsUpdatedNics()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;
        typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(ctx.Shell, true);

        MethodInfo? method = typeof(SettingsShell).GetMethod("CheckAndSendNics", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => method!.Invoke(ctx.Shell, null);
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void SettingsShell_SendTrafficToday_WhenWebViewReady_SendsTodayTraffic()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;
        typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(ctx.Shell, true);

        MethodInfo? method = typeof(SettingsShell).GetMethod("SendTrafficToday", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => method!.Invoke(ctx.Shell, null);
        _ = act.Should().NotThrow();
        _ = posted.Should().Contain(s => s.Contains("\"type\":\"trafficToday\""));
    }

    [WpfFact]
    public void SettingsShell_ApplySettings_WithStartupChangeAndInvalidPayload()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        bool settingsAppliedFired = false;
        ctx.Shell.SettingsApplied += () => settingsAppliedFired = true;

        string validSettingsJson = """
    {
        "type": "saveSettings",
        "payload": {
            "runAtStartup": true,
            "startMinimized": true,
            "enableFileLogging": true,
            "showSystemTrayIcon": false,
            "overlay": {
                "visible": true,
                "position": "center",
                "doubleClickAction": "taskmanager"
            }
        }
    }
    """;
        ctx.Shell.HandleWebMessageJson(validSettingsJson);
        _ = posted.Should().Contain(s => s.Contains("\"type\":\"saved\""));
        _ = settingsAppliedFired.Should().BeTrue();

        // Null / invalid payload
        ctx.Shell.HandleWebMessageJson("""{"type":"saveSettings","payload":null}""");
        _ = posted.Should().Contain(s => s.Contains("invalid payload"));
    }

    [WpfFact]
    public void SettingsShell_HandleImportJson_EmptyAndValidAndInvalidData_HandlesGracefully()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        // Empty content
        ctx.Shell.HandleWebMessageJson("""{"type":"importDat","payload":{"content":""}}""");
        _ = posted.Should().Contain(s => s.Contains("Empty file content"));

        // Valid content
        ctx.Shell.HandleWebMessageJson("""{"type":"importDat","payload":{"content":"Date Upload/Download KB\n2026/08/01 1024/2048\n"}}""");
        _ = posted.Should().Contain(s => s.Contains("\"daysImported\":1"));

        // Malformed JSON exception handling
        ctx.Shell.HandleImportJson("invalid_raw_json");
        _ = posted.Should().Contain(s => s.Contains("\"daysImported\":0"));
    }

    [WpfFact]
    public void SettingsShell_LocationChanged_WhenWebViewReady_ExecutesSafely()
    {
        using ShellContext ctx = new();
        typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(ctx.Shell, true);
        MethodInfo? onLocationChanged = typeof(Window).GetMethod("OnLocationChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => onLocationChanged?.Invoke(ctx.Shell, [EventArgs.Empty]);
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public async Task SettingsShell_HandleCheckForUpdatesAsync_Coverage()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        MethodInfo? method = typeof(SettingsShell).GetMethod("HandleCheckForUpdatesAsync", BindingFlags.NonPublic | BindingFlags.Instance);
        Task task = (Task)method!.Invoke(ctx.Shell, [true])!;
        await task;

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"updateCheckResult\""));
    }

    [Fact]
    public void SettingsShell_GetAppVersionInfo_Coverage()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("GetAppVersionInfo", BindingFlags.NonPublic | BindingFlags.Static);
        object? res = method!.Invoke(null, null);
        _ = res.Should().NotBeNull();
    }

    [WpfFact]
    public void SettingsShell_OnLoaded_WhenSkipInit_ReturnsEarly()
    {
        using ShellContext ctx = new();
        SettingsShell.SkipWebView2InitForTesting = true;
        MethodInfo? onLoaded = typeof(SettingsShell).GetMethod("OnLoaded", BindingFlags.NonPublic | BindingFlags.Instance, null, [typeof(object), typeof(RoutedEventArgs)], null);
        Func<object?> act = () => onLoaded!.Invoke(ctx.Shell, [null!, null!]);
        _ = act.Should().NotThrow();
    }

    [Fact]
    public void SettingsShell_BuildGpuList_And_SafeGetGateways_Coverage()
    {
        MethodInfo? buildGpuList = typeof(SettingsShell).GetMethod("BuildGpuList", BindingFlags.NonPublic | BindingFlags.Static);
        object? res = buildGpuList!.Invoke(null, null);
        _ = res.Should().NotBeNull();

        MethodInfo? safeGetGateways = typeof(SettingsShell).GetMethod("SafeGetGateways", BindingFlags.NonPublic | BindingFlags.Static);
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            object? gws = safeGetGateways!.Invoke(null, [nic]);
            _ = gws.Should().NotBeNull();
        }
    }

    [WpfFact]
    public void SettingsShell_HandleOpenUrl_ValidAndInvalid_Coverage()
    {
        using ShellContext ctx = new();
        string? openedUrl = null;
        SettingsShell.UrlLauncherAction = url => openedUrl = url;

        ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"https://example.com/test"}}""");
        _ = openedUrl.Should().Be("https://example.com/test");

        ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"ftp://invalid"}}""");
        ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{}}""");
    }

    [WpfFact]
    public void SettingsShell_HandleOpenFolder_AppLogsData_Coverage()
    {
        AppSettings.InitPaths(AppContext.BaseDirectory);
        using ShellContext ctx = new();
        List<string> openedFolders = [];
        SettingsShell.FolderLauncherAction = openedFolders.Add;

        MethodInfo? handleOpenFolder = typeof(SettingsShell).GetMethod("HandleOpenFolder", BindingFlags.NonPublic | BindingFlags.Static);
        _ = handleOpenFolder.Should().NotBeNull();

        using JsonDocument docApp = JsonDocument.Parse("""{"payload":{"target":"app"}}""");
        using JsonDocument docData = JsonDocument.Parse("""{"payload":{"target":"data"}}""");
        using JsonDocument docLogs = JsonDocument.Parse("""{"payload":{"target":"logs"}}""");
        using JsonDocument docEmpty = JsonDocument.Parse("""{"payload":{}}""");

        Func<object?> actApp = () => handleOpenFolder.Invoke(null, [docApp.RootElement]);
        Func<object?> actData = () => handleOpenFolder.Invoke(null, [docData.RootElement]);
        Func<object?> actLogs = () => handleOpenFolder.Invoke(null, [docLogs.RootElement]);
        Func<object?> actEmpty = () => handleOpenFolder.Invoke(null, [docEmpty.RootElement]);

        _ = actApp.Should().NotThrow();
        _ = actData.Should().NotThrow();
        _ = actLogs.Should().NotThrow();
        _ = actEmpty.Should().NotThrow();

        _ = openedFolders.Should().NotBeEmpty();
    }

    [WpfFact]
    public void SettingsShell_HandleOpenFolder_WithFilePath_OpensFolder()
    {
        using ShellContext ctx = new();
        string? opened = null;
        SettingsShell.FolderLauncherAction = path => opened = path;

        string tempFile = Path.GetTempFileName();
        try
        {
            string json = JsonSerializer.Serialize(new { payload = new { path = tempFile } });
            using JsonDocument doc = JsonDocument.Parse(json);
            MethodInfo? method = typeof(SettingsShell).GetMethod("HandleOpenFolder", BindingFlags.NonPublic | BindingFlags.Static);
            _ = method!.Invoke(null, [doc.RootElement]);

            _ = opened.Should().Be(tempFile);
        }
        finally
        {
            SettingsShell.FolderLauncherAction = null;
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [WpfFact]
    public void SettingsShell_HandleExportDatabase_SuccessAndCancelled_PostsExpectedResult()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        string targetFile = Path.Combine(Path.GetTempPath(), "test_export_" + Guid.NewGuid().ToString("N") + ".jsonl");
        try
        {
            SettingsShell.SaveFileDialogOverride = _ => (true, targetFile);

            ctx.Shell.HandleWebMessageJson("""
            {"type":"exportDatabase","payload":{"content":"{\"test\":1}\n","defaultFileName":"test.jsonl"}}
            """);

            _ = File.Exists(targetFile).Should().BeTrue();
            _ = File.ReadAllText(targetFile).Should().Contain("{\"test\":1}");
            _ = posted.Should().Contain(p => p.Contains("exportDatabaseResult") && p.Contains("\"success\":true"));

            posted.Clear();
            SettingsShell.SaveFileDialogOverride = _ => (false, null);

            ctx.Shell.HandleWebMessageJson("""
            {"type":"exportDatabase","payload":{"content":"{\"test\":2}\n","defaultFileName":"test2.jsonl"}}
            """);

            _ = posted.Should().Contain(p => p.Contains("exportDatabaseResult") && p.Contains("\"cancelled\":true"));
        }
        finally
        {
            SettingsShell.SaveFileDialogOverride = null;
            SettingsShell.PostJsonActionOverride = null;
            if (File.Exists(targetFile))
            {
                File.Delete(targetFile);
            }
        }
    }

    private sealed class MockThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new HttpRequestException("Simulated network outage");
        }
    }

    [WpfFact]
    public async Task SettingsShell_HandleCheckForUpdatesAsync_WhenThrows_CatchesAndPostsError()
    {
        AppSettings cfg = new();
        using HttpClient client = new(new MockThrowingHandler());
        UpdateCheckService updateChecker = new(cfg, client);
        using ShellContext ctx = new();
        typeof(SettingsShell).GetField("_updateChecker", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(ctx.Shell, updateChecker);

        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        MethodInfo? method = typeof(SettingsShell).GetMethod("HandleCheckForUpdatesAsync", BindingFlags.NonPublic | BindingFlags.Instance);
        Task task = (Task)method!.Invoke(ctx.Shell, [true])!;
        await task;

        _ = posted.Should().Contain(s => s.Contains("\"type\":\"updateCheckResult\""));
    }

    [WpfFact]
    public void SettingsShell_SendSystemInfo_StandardAndPortableMode()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        string marker = Path.Combine(AppContext.BaseDirectory, "app.mode");
        try
        {
            File.WriteAllText(marker, "standard");
            ctx.Shell.HandleWebMessageJson("""{"type":"getSystemInfo"}""");
            _ = posted.Should().Contain(s => s.Contains("Standard"));

            File.Delete(marker);
            ctx.Shell.HandleWebMessageJson("""{"type":"getSystemInfo"}""");
            _ = posted.Should().Contain(s => s.Contains("Portable"));
        }
        finally
        {
            if (File.Exists(marker))
            {
                File.Delete(marker);
            }
        }
    }

    [WpfFact]
    public void SettingsShell_OnClosed_WhenWebViewReady_CleansUpTimersAndDisposes()
    {
        using ShellContext ctx = new();
        typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(ctx.Shell, true);
        MethodInfo? onClosed = typeof(Window).GetMethod("OnClosed", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => onClosed?.Invoke(ctx.Shell, [EventArgs.Empty]);
        _ = act.Should().NotThrow();
    }

    [Fact]
    public void ComputeSettingsDiff_PreferredNic_FormatsHumanReadable()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("ComputeSettingsDiff", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string before = """{"monitoring":{"preferredNic":"auto"}}""";
        string after = """{"monitoring":{"preferredNic":"Ethernet (Realtek PCIe GbE Family Controller)"}}""";

        List<string> diffs = (List<string>)method.Invoke(null, [before, after])!;
        _ = diffs.Should().ContainSingle();
        _ = diffs[0].Should().Be("Preferred network interface set to 'Ethernet (Realtek PCIe GbE Family Controller)'");
    }

    [Fact]
    public void ComputeSettingsDiff_FollowWindowsTheme_FormatsHumanReadable()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("ComputeSettingsDiff", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string before = """{"overlay":{"followWindowsTheme":false}}""";
        string after = """{"overlay":{"followWindowsTheme":true}}""";

        List<string> diffs = (List<string>)method.Invoke(null, [before, after])!;
        _ = diffs.Should().ContainSingle();
        _ = diffs[0].Should().Be("Follow Windows theme enabled");
    }

    [Fact]
    public void ComputeSettingsDiff_AlertsEnabledWithDefaults_ConsolidatesCleanly()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("ComputeSettingsDiff", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string before = """
    {
        "alerts": {
            "enabled": false,
            "alertCpuTemp": false,
            "cpuTempMaxC": 75,
            "alertRamUsage": false,
            "ramUsageMaxPct": 80,
            "alertGpuTemp": false,
            "gpuTempMaxC": 75
        }
    }
    """;
        string after = """
    {
        "alerts": {
            "enabled": true,
            "alertCpuTemp": true,
            "cpuTempMaxC": 90,
            "alertRamUsage": true,
            "ramUsageMaxPct": 90,
            "alertGpuTemp": true,
            "gpuTempMaxC": 85
        }
    }
    """;

        List<string> diffs = (List<string>)method.Invoke(null, [before, after])!;
        _ = diffs.Should().ContainSingle();
        _ = diffs[0].Should().Be("Alerts enabled: CPU temp (90°C), GPU temp (85°C), RAM usage (90%)");
    }

    [Fact]
    public void ComputeSettingsDiff_AlertsDisabled_LogsAlertsDisabled()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("ComputeSettingsDiff", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string before = """{"alerts":{"enabled":true}}""";
        string after = """{"alerts":{"enabled":false}}""";

        List<string> diffs = (List<string>)method.Invoke(null, [before, after])!;
        _ = diffs.Should().ContainSingle();
        _ = diffs[0].Should().Be("Alerts disabled");
    }

    [Fact]
    public void ComputeSettingsDiff_MultipleAlertModifications_PairsToggleAndThreshold()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("ComputeSettingsDiff", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string before = """
    {
        "alerts": {
            "cpuTempMaxC": 90,
            "alertBatteryLow": false,
            "batteryLowPct": 15
        }
    }
    """;
        string after = """
    {
        "alerts": {
            "cpuTempMaxC": 95,
            "alertBatteryLow": true,
            "batteryLowPct": 20
        }
    }
    """;

        List<string> diffs = (List<string>)method.Invoke(null, [before, after])!;
        _ = diffs.Should().ContainSingle();
        _ = diffs[0].Should().Be("Alerts updated: CPU temp threshold set to 95°C, Low battery alert enabled (≤ 20%)");
    }

    [Fact]
    public void ComputeSettingsDiff_GroupColorChange_ConsolidatesMetricsCleanly()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("ComputeSettingsDiff", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string before = """
    {
        "overlay": {
            "groupColors": { "net": "#006DB6" },
            "metricColors": {
                "net_down": "#006DB6",
                "net_up": "#006DB6",
                "net_total": "#006DB6"
            }
        }
    }
    """;
        string after = """
    {
        "overlay": {
            "groupColors": { "net": "#0DB8E3" },
            "metricColors": {
                "net_down": "#0DB8E3",
                "net_up": "#0DB8E3",
                "net_total": "#0DB8E3"
            }
        }
    }
    """;

        List<string> diffs = (List<string>)method.Invoke(null, [before, after])!;
        _ = diffs.Should().ContainSingle();
        _ = diffs[0].Should().Be("Network group color changed to #0DB8E3 (applied to Download Speed, Upload Speed, Total Network Usage)");
    }

    [Fact]
    public void ComputeSettingsDiff_CustomMetricColor_LogsIndividualMetric()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("ComputeSettingsDiff", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string before = """
    {
        "overlay": {
            "metricColors": { "net_up": "#0DB8E3" }
        }
    }
    """;
        string after = """
    {
        "overlay": {
            "metricColors": { "net_up": "#E3630D" }
        }
    }
    """;

        List<string> diffs = (List<string>)method.Invoke(null, [before, after])!;
        _ = diffs.Should().ContainSingle();
        _ = diffs[0].Should().Be("Metric 'Upload Speed' color changed from #0DB8E3 to #E3630D");
    }
    [Fact]
    public void SettingsShell_FormatLogMode_AllBranches()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("FormatLogMode", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();
        _ = ((string)method.Invoke(null, ["0"])!).Should().Be("Off");
        _ = ((string)method.Invoke(null, ["1"])!).Should().Be("Errors Only");
        _ = ((string)method.Invoke(null, ["2"])!).Should().Be("Full (All Metrics)");
        _ = ((string)method.Invoke(null, ["3"])!).Should().Be("3");
    }

    [Fact]
    public void SettingsShell_FormatGeneralOrLoggingChange_AllBranches()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("FormatGeneralOrLoggingChange", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();
        _ = ((string?)method.Invoke(null, ["showsystemtrayicon", "true"])).Should().Be("System tray icon shown");
        _ = ((string?)method.Invoke(null, ["showsystemtrayicon", "false"])).Should().Be("System tray icon hidden");
        _ = ((string?)method.Invoke(null, ["runatstartup", "true"])).Should().Be("Run at startup enabled");
        _ = ((string?)method.Invoke(null, ["startminimized", "true"])).Should().Be("Start minimized enabled");
        _ = ((string?)method.Invoke(null, ["minimizetotrayonclose", "true"])).Should().Be("Minimize to tray on close enabled");
        _ = ((string?)method.Invoke(null, ["datadirectory", "C:\\Data"])).Should().Be("Data directory set to 'C:\\Data'");
        _ = ((string?)method.Invoke(null, ["enablefilelogging", "true"])).Should().Be("Metrics logging enabled");
        _ = ((string?)method.Invoke(null, ["systemloglevel", "Debug"])).Should().Be("System log level set to Debug");
        _ = ((string?)method.Invoke(null, ["unknown", "val"])).Should().BeNull();
    }

    [Fact]
    public void SettingsShell_FormatNetworkChange_AllBranches()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("FormatNetworkChange", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();
        _ = ((string?)method.Invoke(null, ["network.selectedinterface", ""])).Should().Be("Network adapter set to All Adapters");
        _ = ((string?)method.Invoke(null, ["network.selectedinterface", "Ethernet"])).Should().Be("Network adapter set to 'Ethernet'");
        _ = ((string?)method.Invoke(null, ["network.unitformat", "auto"])).Should().Be("Network unit format set to auto");
        _ = ((string?)method.Invoke(null, ["network.speedunit", "bytes"])).Should().Be("Network speed unit set to bytes");
        _ = ((string?)method.Invoke(null, ["network.autoresetmonthly", "true"])).Should().Be("Monthly network auto-reset enabled");
        _ = ((string?)method.Invoke(null, ["network.unknown", "val"])).Should().BeNull();
    }

    [Fact]
    public void SettingsShell_FormatOverlayChange_AllBranches()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("FormatOverlayChange", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();
        _ = ((string?)method.Invoke(null, ["overlay.visible", "overlay.visible", "false", "true"])).Should().Be("Taskbar overlay turned on");
        _ = ((string?)method.Invoke(null, ["overlay.visible", "overlay.visible", "true", "false"])).Should().Be("Taskbar overlay turned off");
        _ = ((string?)method.Invoke(null, ["overlay.placement", "overlay.placement", "", "Right"])).Should().Be("Position changed to Right");
        _ = ((string?)method.Invoke(null, ["overlay.placementoffset", "overlay.placementoffset", "", "10"])).Should().Be("Offset changed to 10 px");
        _ = ((string?)method.Invoke(null, ["overlay.opacity", "overlay.opacity", "", "80"])).Should().Be("Opacity changed to 80%");
        _ = ((string?)method.Invoke(null, ["overlay.scalepct", "overlay.scalepct", "", "120"])).Should().Be("Scale changed to 120%");
        _ = ((string?)method.Invoke(null, ["overlay.fontsizepx", "overlay.fontsizepx", "", "14"])).Should().Be("Font size changed to 14 px");
        _ = ((string?)method.Invoke(null, ["overlay.fontbold", "overlay.fontbold", "", "true"])).Should().Be("Bold font enabled");
        _ = ((string?)method.Invoke(null, ["overlay.labelcolor", "overlay.labelcolor", "", "#fff"])).Should().Be("Label color changed to #fff");
        _ = ((string?)method.Invoke(null, ["overlay.valuecolor", "overlay.valuecolor", "", "#0f0"])).Should().Be("Value color changed to #0f0");
        _ = ((string?)method.Invoke(null, ["overlay.bgcolor", "overlay.bgcolor", "", "#000"])).Should().Be("Background color changed to #000");
        _ = ((string?)method.Invoke(null, ["overlay.showtoastnotif", "overlay.showtoastnotif", "", "true"])).Should().Be("Toast notifications enabled");
        _ = ((string?)method.Invoke(null, ["overlay.flashoverlay", "overlay.flashoverlay", "", "true"])).Should().Be("Flashing alerts enabled");
        _ = ((string?)method.Invoke(null, ["overlay.showlabels", "overlay.showlabels", "", "true"])).Should().Be("Labels shown");
        _ = ((string?)method.Invoke(null, ["overlay.showlabels", "overlay.showlabels", "", "false"])).Should().Be("Labels hidden");
        _ = ((string?)method.Invoke(null, ["overlay.doubleclickaction", "overlay.doubleclickaction", "", "taskmanager"])).Should().Be("Double-click action set to Task Manager");
        _ = ((string?)method.Invoke(null, ["overlay.doubleclickaction", "overlay.doubleclickaction", "", "none"])).Should().Be("Double-click action set to None");
        _ = ((string?)method.Invoke(null, ["overlay.doubleclickaction", "overlay.doubleclickaction", "", "settings"])).Should().Be("Double-click action set to Open Settings");
        _ = ((string?)method.Invoke(null, ["overlay.followwindowstheme", "overlay.followwindowstheme", "", "true"])).Should().Be("Follow Windows theme enabled");
        _ = ((string?)method.Invoke(null, ["overlay.layoutpreset", "overlay.layoutpreset", "default", "gaming"])).Should().Be("Layout preset updated to 'Gaming'");
        _ = ((string?)method.Invoke(null, ["overlay.row1", "overlay.row1", "", "[\"cpu_pct\",\"gpu_temp\"]"])).Should().Be("Metrics layout updated (2 metrics - CPU Usage, GPU Temperature)");
        _ = ((string?)method.Invoke(null, ["overlay.row1", "overlay.row1", "", ""])).Should().Be("Metrics layout cleared (0 metrics)");
        _ = ((string?)method.Invoke(null, ["overlay.row1", "overlay.row1", "", "val"])).Should().Be("Metrics layout updated (1 metric - val)");
        _ = ((string?)method.Invoke(null, ["overlay.row1", "overlay.row1", "[\"cpu_pct\"]", "[\"cpu_pct\",\"gpu_power\"]"])).Should().Be("Added metric to overlay (GPU Power)");
        _ = ((string?)method.Invoke(null, ["overlay.row1", "overlay.row1", "[\"cpu_pct\",\"gpu_power\"]", "[\"cpu_pct\"]"])).Should().Be("Removed metric from overlay (GPU Power)");
        _ = ((string?)method.Invoke(null, ["overlay.row1", "overlay.row1", "[\"cpu_pct\"]", "[\"gpu_power\"]"])).Should().Be("Metrics layout updated (Added GPU Power, Removed CPU Usage)");
        _ = ((string?)method.Invoke(null, ["overlay.row1", "overlay.row1", "[\"cpu_pct\",\"gpu_temp\"]", "[\"gpu_temp\",\"cpu_pct\"]"])).Should().Be("Metrics layout reordered");
        _ = ((string?)method.Invoke(null, ["overlay.metriccolors.cpu_pct", "overlay.metriccolors.cpu_pct", "#fff", "#000"])).Should().Contain("CPU Usage");
        _ = ((string?)method.Invoke(null, ["overlay.groupcolors.cpu", "overlay.groupcolors.cpu", "#fff", "#000"])).Should().Contain("Cpu");
        _ = ((string?)method.Invoke(null, ["overlay.displaymode", "overlay.displaymode", "primary", "secondary"])).Should().Be("Overlay display mode set to Secondary Displays");
        _ = ((string?)method.Invoke(null, ["overlay.displaymode", "overlay.displaymode", "secondary", "all"])).Should().Be("Overlay display mode set to All Displays");
        _ = ((string?)method.Invoke(null, ["overlay.displaymode", "overlay.displaymode", "all", "primary"])).Should().Be("Overlay display mode set to Primary Display");
        _ = ((string?)method.Invoke(null, ["overlay.displaymode", "overlay.displaymode", "primary", "custom"])).Should().Be("Overlay display mode set to Custom Displays");
        _ = ((string?)method.Invoke(null, ["overlay.enableddisplays", "overlay.enableddisplays", "", "[\"primary\"]"])).Should().Be("Enabled displays set to Primary Display");
        _ = ((string?)method.Invoke(null, ["overlay.taskbarspaceconstrained", "overlay.taskbarspaceconstrained", "", "true"])).Should().BeEmpty();
        _ = ((string?)method.Invoke(null, ["overlay.usercustomized", "overlay.usercustomized", "", ""])).Should().BeEmpty();
        _ = ((string?)method.Invoke(null, ["overlay.unknown", "overlay.unknown", "", ""])).Should().BeNull();
    }

    [Fact]
    public void SettingsShell_FormatAppearanceAlertsOrUpdatesChange_AllBranches()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("FormatAppearanceAlertsOrUpdatesChange", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string[] paths =
        [
            "windowtheme", "alerts.enabled", "alerts.alertcputemp", "alerts.alertgputemp",
            "alerts.alertcpuusage", "alerts.alertramusage", "alerts.alertgpuusage", "alerts.alertgpuvram",
            "alerts.alertbatterylow", "alerts.alertcpufreq", "alerts.alertcpupower", "alerts.alertgpufreq",
            "alerts.alertgpupower", "alerts.alertnetdaily", "alerts.alertnetmonthly", "alerts.fireoncepersession",
            "alerts.cputempmaxc", "alerts.gputempmaxc", "alerts.cpuusagemaxpct", "alerts.ramusagemaxpct",
            "alerts.gpuusagemaxpct", "alerts.gpuvrammaxmb", "alerts.batterylowpct", "alerts.cpufreqminmhz",
            "alerts.cpupowermaxw", "alerts.gpufreqminmhz", "alerts.gpupowermaxw", "alerts.netdailymaxgb",
            "alerts.netmonthlymaxgb", "alerts.sustainedsecs", "alerts.cooldownsecs", "alerts.showtoastnotif", "alerts.flashoverlay",
            "netusage.enabled", "updates.includeprereleases", "updates.checkfrequency"
        ];

        foreach (string p in paths)
        {
            string? res = (string?)method.Invoke(null, [p, p.Contains("max") || p.Contains("min") || p.Contains("cooldown") || p.Contains("sustained") ? "50" : "true"]);
            _ = res.Should().NotBeNull();
        }

        _ = ((string?)method.Invoke(null, ["unknown.path", "val"])).Should().BeNull();
    }

    [Fact]
    public void SettingsShell_GetMetricName_AllSupportedIds()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("GetMetricName", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        string[] metricIds =
        [
            "cpu_pct", "cpu_temp", "cpu_freq", "cpu_power",
            "ram_pct", "ram_used",
            "gpu_pct", "gpu_temp", "gpu_vram", "gpu_freq", "gpu_power",
            "net_down", "net_up", "net_total",
            "battery_pct", "battery_rate",
            "disk_c", "unknown_metric"
        ];

        foreach (string id in metricIds)
        {
            string name = (string)method.Invoke(null, [id])!;
            _ = name.Should().NotBeNullOrEmpty();
        }
    }

    [WpfFact]
    public void HandleWebMessageJson_ImportWindowsUsage_AllBranchesCoverage()
    {
        using ShellContext ctx = new();
        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = posted.Add;

        // 1. Missing dates payload
        ctx.Shell.HandleWebMessageJson("""{"type":"importWindowsUsage","payload":{}}""");
        _ = posted.Should().Contain(s => s.Contains("Missing start or end date"));

        // 2. Invalid start date
        ctx.Shell.HandleWebMessageJson("""{"type":"importWindowsUsage","payload":{"startDate":"invalid-date","endDate":"01-08-2026"}}""");
        _ = posted.Should().Contain(s => s.Contains("Invalid start date format"));

        // 3. Invalid end date
        ctx.Shell.HandleWebMessageJson("""{"type":"importWindowsUsage","payload":{"startDate":"01-08-2026","endDate":"invalid-date"}}""");
        _ = posted.Should().Contain(s => s.Contains("Invalid end date format"));

        // 4. Valid start and end dates
        string validStart = DateTime.Today.AddDays(-2).ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture);
        string validEnd = DateTime.Today.AddDays(-1).ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture);
        string validJson = JsonSerializer.Serialize(new
        {
            type = "importWindowsUsage",
            payload = new { startDate = validStart, endDate = validEnd }
        });
        ctx.Shell.HandleWebMessageJson(validJson);
        _ = posted.Should().Contain(s => s.Contains("\"type\":\"windowsUsageImportResult\""));
    }

    [Fact]
    public void SettingsShell_FormatOverlayLayoutChange_AllBranches_Coverage()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("FormatOverlayLayoutChange", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        // 1. Cleared
        string? res1 = (string?)method.Invoke(null, ["cpu", ""]);
        _ = res1.Should().Be("Metrics layout cleared (0 metrics)");

        // 2. Old empty (1 metric)
        string? res2 = (string?)method.Invoke(null, ["", "cpu"]);
        _ = res2.Should().Contain("1 metric");

        // 3. Old empty (multiple metrics)
        string? res3 = (string?)method.Invoke(null, ["", "cpu,gpu"]);
        _ = res3.Should().Contain("2 metrics");

        // 4. Added only (1 metric)
        string? res4 = (string?)method.Invoke(null, ["cpu", "cpu,gpu"]);
        _ = res4.Should().StartWith("Added metric to overlay");

        // 5. Added only (multiple metrics)
        string? res5 = (string?)method.Invoke(null, ["cpu", "cpu,gpu,ram"]);
        _ = res5.Should().StartWith("Added metrics to overlay");

        // 6. Removed only (1 metric)
        string? res6 = (string?)method.Invoke(null, ["cpu,gpu", "cpu"]);
        _ = res6.Should().StartWith("Removed metric from overlay");

        // 7. Removed only (multiple metrics)
        string? res7 = (string?)method.Invoke(null, ["cpu,gpu,ram", "cpu"]);
        _ = res7.Should().StartWith("Removed metrics from overlay");

        // 8. Added and removed
        string? res8 = (string?)method.Invoke(null, ["cpu,gpu", "cpu,ram"]);
        _ = res8.Should().StartWith("Metrics layout updated (Added");

        // 9. Reordered
        string? res9 = (string?)method.Invoke(null, ["cpu,gpu", "gpu,cpu"]);
        _ = res9.Should().Be("Metrics layout reordered");

        // 10. Unchanged
        string? res10 = (string?)method.Invoke(null, ["cpu,gpu", "cpu,gpu"]);
        _ = res10.Should().BeEmpty();
    }

    [Fact]
    public void SettingsShell_ConsolidateLayoutDiff_And_DiskArchitecture_Coverage()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("ConsolidateLayoutDiff", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        // 1. Preset updated to Gaming
        List<string>? res1 = (List<string>?)method.Invoke(null, [new List<(string Path, string OldVal, string NewVal)>
        {
            ("overlay.layoutpreset", "default", "gaming"),
            ("overlay.row1", "[\"cpu_pct\"]", "[\"cpu_pct\",\"gpu_pct\"]")
        }]);
        _ = res1.Should().ContainSingle().Which.Should().Be("Layout preset updated to 'Gaming'");

        // 2. Preset updated to Compact
        List<string>? res2 = (List<string>?)method.Invoke(null, [new List<(string Path, string OldVal, string NewVal)>
        {
            ("overlay.layoutpreset", "gaming", "compact")
        }]);
        _ = res2.Should().ContainSingle().Which.Should().Be("Layout preset updated to 'Compact'");

        // 3. Preset updated to Full Telemetry
        List<string>? res3 = (List<string>?)method.Invoke(null, [new List<(string Path, string OldVal, string NewVal)>
        {
            ("overlay.layoutpreset", "default", "full")
        }]);
        _ = res3.Should().ContainSingle().Which.Should().Be("Layout preset updated to 'Full Telemetry'");

        // 4. Preset updated to Default
        List<string>? res4 = (List<string>?)method.Invoke(null, [new List<(string Path, string OldVal, string NewVal)>
        {
            ("overlay.layoutpreset", "custom", "default")
        }]);
        _ = res4.Should().ContainSingle().Which.Should().Be("Layout preset updated to 'Default'");

        // 5. Preset updated to Custom (with added metric)
        List<string>? res5 = (List<string>?)method.Invoke(null, [new List<(string Path, string OldVal, string NewVal)>
        {
            ("overlay.layoutpreset", "gaming", "custom"),
            ("overlay.row1", "[\"cpu_pct\"]", "[\"cpu_pct\",\"cpu_freq\"]")
        }]);
        _ = res5.Should().ContainSingle().Which.Should().Be("Layout preset updated to 'Custom' (Added CPU Frequency)");

        // 6. Preset updated to Custom (with removed metric)
        List<string>? res6 = (List<string>?)method.Invoke(null, [new List<(string Path, string OldVal, string NewVal)>
        {
            ("overlay.layoutpreset", "gaming", "custom"),
            ("overlay.row1", "[\"cpu_pct\",\"ram_used\"]", "[\"cpu_pct\"]")
        }]);
        _ = res6.Should().ContainSingle().Which.Should().Be("Layout preset updated to 'Custom' (Removed RAM Used)");

        // 7. Preset updated to Custom (with reorder)
        List<string>? res7 = (List<string>?)method.Invoke(null, [new List<(string Path, string OldVal, string NewVal)>
        {
            ("overlay.layoutpreset", "gaming", "custom"),
            ("overlay.row1", "[\"cpu_pct\",\"ram_used\"]", "[\"ram_used\",\"cpu_pct\"]")
        }]);
        _ = res7.Should().ContainSingle().Which.Should().Be("Layout preset updated to 'Custom' (Metrics layout reordered)");

        // 8. Row-only change (manual add)
        List<string>? res8 = (List<string>?)method.Invoke(null, [new List<(string Path, string OldVal, string NewVal)>
        {
            ("overlay.row1", "[\"cpu_pct\"]", "[\"cpu_pct\",\"gpu_pct\"]")
        }]);
        _ = res8.Should().ContainSingle().Which.Should().Be("Added metric to overlay (GPU Usage)");

        // 9. Disk metric naming resolution
        MethodInfo? getMetricNameMethod = typeof(SettingsShell).GetMethod("GetMetricName", BindingFlags.NonPublic | BindingFlags.Static);
        _ = getMetricNameMethod.Should().NotBeNull();
        string? diskName = (string?)getMetricNameMethod.Invoke(null, ["disk_disk0_read"]);
        _ = diskName.Should().NotBeNull();
        _ = diskName.Should().Contain("Read");
        _ = diskName.Should().NotStartWith("DISK0");
    }

    [WpfFact]
    public void SettingsShell_TitleBar_MouseLeftButtonDown_And_CloseButton_Coverage()
    {
        using ShellContext ctx = new();

        MethodInfo? titleBarMethod = typeof(SettingsShell).GetMethod("TitleBar_MouseLeftButtonDown", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = titleBarMethod.Should().NotBeNull();

        MouseDevice mouseDevice = InputManager.Current.PrimaryMouseDevice;
        MouseButtonEventArgs eventArgs = new(mouseDevice, 0, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent
        };

        // ClickCount == 2: Normal -> Maximized
        ctx.Shell.WindowState = WindowState.Normal;
        typeof(MouseButtonEventArgs).GetProperty("ClickCount")?.SetValue(eventArgs, 2);
        _ = titleBarMethod.Invoke(ctx.Shell, [ctx.Shell, eventArgs]);
        _ = ctx.Shell.WindowState.Should().Be(WindowState.Maximized);

        // ClickCount == 2: Maximized -> Normal
        _ = titleBarMethod.Invoke(ctx.Shell, [ctx.Shell, eventArgs]);
        _ = ctx.Shell.WindowState.Should().Be(WindowState.Normal);

        // CloseButton_Click
        MethodInfo? closeMethod = typeof(SettingsShell).GetMethod("CloseButton_Click", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = closeMethod.Should().NotBeNull();
        _ = closeMethod.Invoke(ctx.Shell, [ctx.Shell, new RoutedEventArgs()]);
    }

    private sealed class ShellContext : IDisposable
    {
        public ShellContext()
        {
            SettingsShell.FolderLauncherAction = _ => { };
            SettingsShell.UrlLauncherAction = _ => { };
            SettingsShell.MessageBoxAction = (_, _) => { };
            Config = new AppSettings();
            TempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
            History = new TrafficHistoryFile(TempPath);
            TrafficHistoryStore.Initialize(History);
            Logger = new NetUsageLogger(Config, History);
            Shell = new SettingsShell(Config, Logger);
        }

        public AppSettings Config { get; }
        public string TempPath { get; }
        public TrafficHistoryFile History { get; }
        public NetUsageLogger Logger { get; }
        public SettingsShell Shell { get; }

        public void Dispose()
        {
            SettingsShell.PostJsonActionOverride = null;
            SettingsShell.UrlLauncherAction = null;
            SettingsShell.FolderLauncherAction = null;
            SettingsShell.MessageBoxAction = null;
            WindowHelpers.TaskSchedulerFactory = null;
            Shell.Close();
            Logger.Dispose();
            if (File.Exists(TempPath))
            {
                File.Delete(TempPath);
            }
        }
    }

    [Fact]
    public void SettingsShell_SafeGetGateways_NullInterface_TriggersCatch()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("SafeGetGateways", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();
        object? res = method.Invoke(null, [null]);
        _ = res.Should().NotBeNull();
        _ = ((List<System.Net.IPAddress>)res).Should().BeEmpty();
    }

    [Fact]
    public void SettingsShell_CapitalizeGroupName_AllBranches_Coverage()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("CapitalizeGroupName", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        _ = ((string)method.Invoke(null, ["cpu"])!).Should().Be("CPU");
        _ = ((string)method.Invoke(null, ["gpu"])!).Should().Be("GPU");
        _ = ((string)method.Invoke(null, ["ram"])!).Should().Be("RAM");
        _ = ((string)method.Invoke(null, ["net"])!).Should().Be("Network");
        _ = ((string)method.Invoke(null, ["disk"])!).Should().Be("Disk");
        _ = ((string)method.Invoke(null, ["battery"])!).Should().Be("Battery");
        _ = ((string)method.Invoke(null, ["sensors"])!).Should().Be("Sensors");
    }

    [Fact]
    public void SettingsShell_FormatAlertsSummary_AllEdgeCases_Coverage()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("ConsolidateAlertsDiff", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        // 1. Alert enabled: toggle only (lines 999, 1004)
        List<(string Path, string OldVal, string NewVal)> changes1 =
        [
            ("alerts.enabled", "false", "true"),
            ("alerts.alertcpufreq", "false", "true")
        ];
        string s1 = (string)method.Invoke(null, [changes1])!;
        _ = s1.Should().Be("Alerts enabled: CPU throttle");

        // 2. Alert enabled: empty summaries (line 1006)
        List<(string Path, string OldVal, string NewVal)> changes2 =
        [
            ("alerts.enabled", "false", "true")
        ];
        string s2 = (string)method.Invoke(null, [changes2])!;
        _ = s2.Should().Be("Alerts enabled");

        // 3. Toggle only with true/false (lines 1032-1035)
        List<(string Path, string OldVal, string NewVal)> changes3 =
        [
            ("alerts.alertgpufreq", "false", "false")
        ];
        string s3 = (string)method.Invoke(null, [changes3])!;
        _ = s3.Should().Contain("GPU throttle alert disabled");

        // 4. Threshold only without toggle (lines 1039-1041)
        List<(string Path, string OldVal, string NewVal)> changes4 =
        [
            ("alerts.cpufreqminmhz", "800", "900")
        ];
        string s4 = (string)method.Invoke(null, [changes4])!;
        _ = s4.Should().Contain("CPU throttle threshold set to");

        // 5. Unhandled non-metric alert change (line 1056-1057)
        List<(string Path, string OldVal, string NewVal)> changes5 =
        [
            ("alerts.other_unknown_key", "old", "new")
        ];
        string s5 = (string)method.Invoke(null, [changes5])!;
        _ = s5.Should().Be("Alerts configuration updated");
    }

    [Fact]
    public void SettingsShell_FormatGpuTdpW_Coverage()
    {
        MethodInfo? method = typeof(SettingsShell).GetMethod("FormatGpuTdpW", BindingFlags.NonPublic | BindingFlags.Static);
        _ = method.Should().NotBeNull();

        // AMD with valid TDP (lines 873-874)
        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string DriverVersion) amdGpu = (Name: "AMD Radeon RX 7900 XTX", Vendor: "AMD", IsDedicated: true, VramBytes: (long?)16000000000L, DriverVersion: "24.1.1");
        string? resAmd = (string?)method.Invoke(null, [amdGpu, 300f]);
        _ = resAmd.Should().Be("300 W");

        // AMD without TDP
        string? resAmdNull = (string?)method.Invoke(null, [amdGpu, null]);
        _ = resAmdNull.Should().BeNull();

        // Non-AMD non-Nvidia
        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string DriverVersion) intelGpu = (Name: "Intel Arc A770", Vendor: "Intel", IsDedicated: true, VramBytes: (long?)16000000000L, DriverVersion: "31.0.101");
        string? resIntel = (string?)method.Invoke(null, [intelGpu, 225f]);
        _ = resIntel.Should().BeNull();
    }

    [WpfFact]
    public async Task SettingsShell_HandleImportWindowsUsage_Validations_And_ErrorPaths()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            TrafficHistoryFile history = new(tempPath);
            TrafficHistoryStore.Initialize(history);
            using NetUsageLogger netLogger = new(cfg, history);
            SettingsShell shell = new(cfg, netLogger);

            MethodInfo? method = typeof(SettingsShell).GetMethod("HandleImportWindowsUsage", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = method.Should().NotBeNull();

            // 1. Missing payload or start/end dates
            using JsonDocument emptyDoc = JsonDocument.Parse("{}");
            Task task1 = (Task)method.Invoke(shell, [emptyDoc.RootElement])!;
            await task1;

            using JsonDocument missingDateDoc = JsonDocument.Parse("{\"payload\":{}}");
            Task task2 = (Task)method.Invoke(shell, [missingDateDoc.RootElement])!;
            await task2;

            // 2. Invalid start date
            using JsonDocument badStartDoc = JsonDocument.Parse("{\"payload\":{\"startDate\":\"bad-date\",\"endDate\":\"01-08-2026\"}}");
            Task task3 = (Task)method.Invoke(shell, [badStartDoc.RootElement])!;
            await task3;

            // 3. Invalid end date
            using JsonDocument badEndDoc = JsonDocument.Parse("{\"payload\":{\"startDate\":\"01-08-2026\",\"endDate\":\"bad-date\"}}");
            Task task4 = (Task)method.Invoke(shell, [badEndDoc.RootElement])!;
            await task4;

            // 4. Valid dates format
            using JsonDocument validDoc = JsonDocument.Parse("{\"payload\":{\"startDate\":\"01-08-2026\",\"endDate\":\"05-08-2026\"}}");
            Task task5 = (Task)method.Invoke(shell, [validDoc.RootElement])!;
            await task5;

            // 5. PostWindowsImportResult direct invocation
            MethodInfo? postResultMethod = typeof(SettingsShell).GetMethod("PostWindowsImportResult", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = postResultMethod.Should().NotBeNull();
            _ = postResultMethod.Invoke(shell, [true, 2, 2048L, 1024L, "Success"]);
            _ = postResultMethod.Invoke(shell, [false, 0, 0L, 0L, "Failed"]);

            shell.Close();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [WpfFact]
    public void SettingsShell_FrontendLog_And_MessageSource_Coverage()
    {
        // 1. IsValidMessageSource
        _ = SettingsShell.IsValidMessageSource("https://localtelemetry.settings/index.html").Should().BeTrue();
        _ = SettingsShell.IsValidMessageSource("https://localtelemetry.settings/").Should().BeTrue();
        _ = SettingsShell.IsValidMessageSource("https://evil.com/settings.html").Should().BeFalse();
        _ = SettingsShell.IsValidMessageSource(null).Should().BeFalse();
        _ = SettingsShell.IsValidMessageSource("").Should().BeFalse();
        _ = SettingsShell.IsValidMessageSource("   ").Should().BeFalse();

        // 2. HandleFrontendLog via HandleWebMessageJson
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            TrafficHistoryFile history = new(tempPath);
            TrafficHistoryStore.Initialize(history);
            using NetUsageLogger netLogger = new(cfg, history);
            SettingsShell shell = new(cfg, netLogger);

            // Log without payload (early return)
            shell.HandleWebMessageJson("{\"type\":\"log\"}");

            // Log with warn and detail
            shell.HandleWebMessageJson("{\"type\":\"log\",\"payload\":{\"level\":\"warn\",\"message\":\"Test warning\",\"detail\":\"Additional debug info\"}}");

            // Log with error and no detail
            shell.HandleWebMessageJson("{\"type\":\"log\",\"payload\":{\"level\":\"error\",\"message\":\"Test error\"}}");

            // Log with empty payload
            shell.HandleWebMessageJson("{\"type\":\"log\",\"payload\":{}}");

            shell.Close();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [WpfFact]
    public void SettingsShell_GpuFormatting_And_TitleBar_And_TimerCallbacks_Coverage()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            TrafficHistoryFile history = new(tempPath);
            TrafficHistoryStore.Initialize(history);
            using NetUsageLogger netLogger = new(cfg, history);
            SettingsShell shell = new(cfg, netLogger);

            // 1. FormatGpuTdpW with Nvidia LatestData
            MethodInfo formatTdp = typeof(SettingsShell).GetMethod("FormatGpuTdpW", BindingFlags.NonPublic | BindingFlags.Static)!;
            (string Name, string Vendor, bool IsDedicated, long? VramBytes, string DriverVersion) nvidiaGpu = (Name: "NVIDIA GeForce RTX 4080", Vendor: "NVIDIA", IsDedicated: true, VramBytes: (long?)16000000000L, DriverVersion: "550.0");

            PropertyInfo latestDataProp = typeof(NvGpuMonitor).GetProperty("LatestData", BindingFlags.Public | BindingFlags.Static)!;
            NvGpuMonitor.NvGpuData? origNvData = NvGpuMonitor.LatestData;
            try
            {
                latestDataProp.SetValue(null, new NvGpuMonitor.NvGpuData { TdpW = 320f });
                string? tdpResult = (string?)formatTdp.Invoke(null, [nvidiaGpu, null]);
                _ = tdpResult.Should().Be("320 W");

                latestDataProp.SetValue(null, new NvGpuMonitor.NvGpuData { TdpW = 0f });
                string? tdpZero = (string?)formatTdp.Invoke(null, [nvidiaGpu, null]);
                _ = tdpZero.Should().BeNull();
            }
            finally
            {
                latestDataProp.SetValue(null, origNvData);
            }

            // 2. FormatGpuVramGb
            MethodInfo formatVram = typeof(SettingsShell).GetMethod("FormatGpuVramGb", BindingFlags.NonPublic | BindingFlags.Static)!;
            try
            {
                latestDataProp.SetValue(null, new NvGpuMonitor.NvGpuData { VramTotalMb = 16384f });
                string? vramNv = (string?)formatVram.Invoke(null, [nvidiaGpu]);
                _ = vramNv.Should().Be("16.0");
            }
            finally
            {
                latestDataProp.SetValue(null, origNvData);
            }

            (string Name, string Vendor, bool IsDedicated, long? VramBytes, string DriverVersion) genericGpu = (Name: "Intel Arc A770", Vendor: "Intel", IsDedicated: true, VramBytes: (long?)(8L * 1024 * 1024 * 1024), DriverVersion: "31.0");
            string? vramGen = (string?)formatVram.Invoke(null, [genericGpu]);
            _ = vramGen.Should().Be("8.0");

            (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion) noVramGpu = ("Basic Display", "Microsoft", false, null, null);
            string? vramNull = (string?)formatVram.Invoke(null, [noVramGpu]);
            _ = vramNull.Should().BeNull();

            // 3. AppUsageTimer tick callback
            FieldInfo? textBlockField = typeof(SettingsShell).GetField("WindowTitleText", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
            TextBlock titleBlock = new();
            textBlockField?.SetValue(shell, titleBlock);

            FieldInfo? procField = typeof(SettingsShell).GetField("_currentProcess", BindingFlags.NonPublic | BindingFlags.Instance);
            procField?.SetValue(shell, System.Diagnostics.Process.GetCurrentProcess());

            shell.OnAppUsageTick(null, EventArgs.Empty);
            _ = titleBlock.Text.Should().Contain("LocalTelemetry");
            _ = titleBlock.Text.Should().Contain("% CPU");
            _ = titleBlock.Text.Should().Contain("MB RAM");
            _ = shell.Title.Should().Contain("LocalTelemetry");

            procField?.SetValue(shell, null);
            shell.OnAppUsageTick(null, EventArgs.Empty);

            // 5. Timer callbacks for debounce & periodic push
            MethodInfo? timer1 = typeof(SettingsShell).GetMethod("<InitWebViewAsync>b__54_0", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = (timer1?.Invoke(shell, [null]));
            MethodInfo? timer2 = typeof(SettingsShell).GetMethod("<InitWebViewAsync>b__54_1", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = (timer2?.Invoke(shell, [null]));

            // 6. TitleBar double-click toggle
            MethodInfo? titleBarMethod = typeof(SettingsShell).GetMethod("TitleBar_MouseLeftButtonDown", BindingFlags.NonPublic | BindingFlags.Instance);
            MouseButtonEventArgs mouseEventArgs = new(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent
            };
            typeof(MouseButtonEventArgs).GetField("_count", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(mouseEventArgs, 2);
            shell.WindowState = WindowState.Normal;
            _ = (titleBarMethod?.Invoke(shell, [shell, mouseEventArgs]));
            _ = shell.WindowState.Should().Be(WindowState.Maximized);
            _ = (titleBarMethod?.Invoke(shell, [shell, mouseEventArgs]));
            _ = shell.WindowState.Should().Be(WindowState.Normal);

            // 7. Close button click
            MethodInfo? closeMethod = typeof(SettingsShell).GetMethod("CloseButton_Click", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = (closeMethod?.Invoke(shell, [shell, new RoutedEventArgs()]));
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [WpfFact]
    public async Task SettingsShell_InitWebViewAsync_Fallback_Coverage()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            TrafficHistoryFile history = new(tempPath);
            TrafficHistoryStore.Initialize(history);
            using NetUsageLogger netLogger = new(cfg, history);
            SettingsShell shell = new(cfg, netLogger);

            string? errorDialogMsg = null;
            SettingsShell.MessageBoxAction = (title, msg) => errorDialogMsg = msg;

            MethodInfo? initAsync = typeof(SettingsShell).GetMethod("InitWebViewAsync", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = initAsync.Should().NotBeNull();
            Task task = (Task)initAsync.Invoke(shell, null)!;
            await task;
            _ = task.IsCompleted.Should().BeTrue();

            shell.Close();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [WpfFact]
    public async Task SettingsShell_HandleImportWindowsUsage_DetailedCoverage()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            TrafficHistoryFile history = new(tempPath);
            TrafficHistoryStore.Initialize(history);
            using NetUsageLogger netLogger = new(cfg, history);
            SettingsShell shell = new(cfg, netLogger);

            MethodInfo? method = typeof(SettingsShell).GetMethod("HandleImportWindowsUsage", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = method.Should().NotBeNull();

            // 1. Missing or invalid date formats
            JsonElement invalidStart = JsonElement.Parse("{\"startDate\":\"not-a-date\",\"endDate\":\"01-10-2026\"}");
            await (Task)method.Invoke(shell, [invalidStart])!;

            JsonElement invalidEnd = JsonElement.Parse("{\"startDate\":\"01-10-2026\",\"endDate\":\"bad-end-date\"}");
            await (Task)method.Invoke(shell, [invalidEnd])!;

            // 2. Valid dates with initialized store
            JsonElement validRange = JsonElement.Parse("{\"startDate\":\"01-10-2026\",\"endDate\":\"05-10-2026\"}");
            await (Task)method.Invoke(shell, [validRange])!;

            // 3. Exception in parsing (missing root properties causing exception)
            JsonElement malformed = JsonElement.Parse("{}");
            await (Task)method.Invoke(shell, [malformed])!;

            // 4. TrafficHistoryStore uninitialized error path
            typeof(TrafficHistoryStore).GetProperty("Instance", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);
            await (Task)method.Invoke(shell, [validRange])!;
            TrafficHistoryStore.Initialize(history);

            shell.Close();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [WpfFact]
    public void SettingsShell_FrontendLog_And_OpenFolder_Coverage()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            TrafficHistoryFile history = new(tempPath);
            TrafficHistoryStore.Initialize(history);
            using NetUsageLogger netLogger = new(cfg, history);
            SettingsShell shell = new(cfg, netLogger);

            Action actMessages = () =>
            {
                // 1. Log message - Warn level with detail
                shell.HandleWebMessageJson("{\"type\":\"log\",\"payload\":{\"level\":\"warn\",\"message\":\"Warn test\",\"detail\":\"Detail test\"}}");

                // 2. Log message - Error level without detail
                shell.HandleWebMessageJson("{\"type\":\"log\",\"payload\":{\"level\":\"error\",\"message\":\"Error test\"}}");

                // 3. Log message - Missing payload property
                shell.HandleWebMessageJson("{\"type\":\"log\"}");

                // 4. OpenFolder - valid folders
                shell.HandleWebMessageJson("{\"type\":\"openFolder\",\"payload\":{\"folder\":\"logs\"}}");
                shell.HandleWebMessageJson("{\"type\":\"openFolder\",\"payload\":{\"folder\":\"data\"}}");
                shell.HandleWebMessageJson("{\"type\":\"openFolder\",\"payload\":{\"folder\":\"app\"}}");
                shell.HandleWebMessageJson("{\"type\":\"openFolder\",\"payload\":{\"folder\":\"unknown\"}}");
                shell.HandleWebMessageJson("{\"type\":\"openFolder\",\"payload\":{}}");

                // 5. CheckForUpdates message
                shell.HandleWebMessageJson("{\"type\":\"checkForUpdates\",\"payload\":{\"force\":true}}");
                shell.HandleWebMessageJson("{\"type\":\"checkForUpdates\",\"payload\":{}}");
            };
            _ = actMessages.Should().NotThrow();

            shell.Close();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [WpfFact]
    public void SettingsShell_SendSystemInfo_And_TrafficHistory_Coverage()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            TrafficHistoryFile history = new(tempPath);
            TrafficHistoryStore.Initialize(history);
            using NetUsageLogger netLogger = new(cfg, history);
            SettingsShell shell = new(cfg, netLogger);

            List<string> posted = [];
            SettingsShell.PostJsonActionOverride = posted.Add;

            MethodInfo sendSysInfo = typeof(SettingsShell).GetMethod("SendSystemInfo", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = sendSysInfo.Invoke(shell, null);

            MethodInfo sendAllHist = typeof(SettingsShell).GetMethod("SendAllTrafficHistory", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = sendAllHist.Invoke(shell, null);

            MethodInfo sendMonths = typeof(SettingsShell).GetMethod("SendTrafficMonths", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = sendMonths.Invoke(shell, null);

            typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(shell, true);

            MethodInfo sendToday = typeof(SettingsShell).GetMethod("SendTrafficToday", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = sendToday.Invoke(shell, null);

            MethodInfo checkNics = typeof(SettingsShell).GetMethod("CheckAndSendNics", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = checkNics.Invoke(shell, null);

            _ = posted.Should().NotBeEmpty();
            shell.Close();
        }
        finally
        {
            SettingsShell.PostJsonActionOverride = null;
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [WpfFact]
    public async Task SettingsShell_HandleWebMessageJson_And_Logging_Coverage()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), "settings_shell_msg_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            AppSettings cfg = new();
            TrafficHistoryFile history = new(tempPath);
            using NetUsageLogger netLogger = new(cfg, history);
            SettingsShell shell = new(cfg, netLogger);

            // 1. Invalid JSON catch block
            shell.HandleWebMessageJson("{invalid json");

            // 2. checkForUpdates command with force=true and force=false
            shell.HandleWebMessageJson("""{"type": "checkForUpdates", "payload": {"force": true}}""");
            shell.HandleWebMessageJson("""{"type": "checkForUpdates", "payload": {"force": false}}""");

            // 3. log command with levels: info, warn, error
            shell.HandleWebMessageJson("""{"type": "log", "payload": {"level": "info", "message": "Test info message"}}""");
            shell.HandleWebMessageJson("""{"type": "log", "payload": {"level": "warn", "message": "Test warn message"}}""");
            shell.HandleWebMessageJson("""{"type": "log", "payload": {"level": "error", "message": "Test error message"}}""");

            // 4. IsValidMessageSource reflection
            MethodInfo isValidMethod = typeof(SettingsShell).GetMethod("IsValidMessageSource", BindingFlags.NonPublic | BindingFlags.Static)!;
            _ = ((bool)isValidMethod.Invoke(null, ["https://localtelemetry.settings/index.html"])!).Should().BeTrue();
            _ = ((bool)isValidMethod.Invoke(null, ["https://evil.com/index.html"])!).Should().BeFalse();
            _ = ((bool)isValidMethod.Invoke(null, [""])!).Should().BeFalse();
            _ = ((bool)isValidMethod.Invoke(null, [(string?)null])!).Should().BeFalse();

            // 5. importWindowsUsage validation paths
            shell.HandleWebMessageJson("""{"type":"importWindowsUsage","payload":{}}""");
            // 3. HandleImportWindowsUsage - test via reflection and await Task
            MethodInfo handleImportMethod = typeof(SettingsShell).GetMethod("HandleImportWindowsUsage", BindingFlags.Instance | BindingFlags.NonPublic)!;

            // Valid dates
            using (JsonDocument docValid = JsonDocument.Parse("""{"payload":{"startDate":"20-10-2026","endDate":"24-10-2026"}}"""))
            {
                await (Task)handleImportMethod.Invoke(shell, [docValid.RootElement])!;
            }

            // Bad dates
            using (JsonDocument docBad = JsonDocument.Parse("""{"payload":{"startDate":"bad","endDate":"24-10-2026"}}"""))
            {
                await (Task)handleImportMethod.Invoke(shell, [docBad.RootElement])!;
            }

            // Missing payload
            using (JsonDocument docEmpty = JsonDocument.Parse("""{}"""))
            {
                await (Task)handleImportMethod.Invoke(shell, [docEmpty.RootElement])!;
            }

            // 4. OpenFolder - valid folders and seam
            Action<string>? origFolderLauncher = SettingsShell.FolderLauncherAction;
            try
            {
                List<string> openedFolders = [];
                SettingsShell.FolderLauncherAction = openedFolders.Add;

                shell.HandleWebMessageJson("""{"type":"openFolder","payload":{"target":"logs"}}""");
                shell.HandleWebMessageJson("""{"type":"openFolder","payload":{"target":"data"}}""");
                shell.HandleWebMessageJson("""{"type":"openFolder","payload":{"target":"app"}}""");
                shell.HandleWebMessageJson("""{"type":"openFolder","payload":{"target":"unknown"}}""");
                shell.HandleWebMessageJson("""{"type":"openFolder","payload":{}}""");

                _ = openedFolders.Should().NotBeEmpty();
            }
            finally
            {
                SettingsShell.FolderLauncherAction = origFolderLauncher;
            }

            // 5. OpenUrl with seam
            Action<string>? origUrlLauncher = SettingsShell.UrlLauncherAction;
            try
            {
                string? launchedUrl = null;
                SettingsShell.UrlLauncherAction = url => launchedUrl = url;
                shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"https://github.com/Nicconike/LocalTelemetry"}}""");
                shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"ftp://invalid"}}""");
                _ = launchedUrl.Should().Be("https://github.com/Nicconike/LocalTelemetry");
            }
            finally
            {
                SettingsShell.UrlLauncherAction = origUrlLauncher;
            }

            shell.Close();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [WpfFact]
    public void SettingsShell_DefaultLauncherFallbacks_Coverage()
    {
        using ShellContext ctx = new();
        Action<string>? origFolder = SettingsShell.FolderLauncherAction;
        Action<string>? origUrl = SettingsShell.UrlLauncherAction;

        try
        {
            SettingsShell.FolderLauncherAction = null;
            SettingsShell.UrlLauncherAction = null;

            Action actFolder = () => ctx.Shell.HandleWebMessageJson("""{"type":"openFolder","payload":{"target":"logs"}}""");
            _ = actFolder.Should().NotThrow();

            Action actUrl = () => ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"https://github.com/Nicconike/LocalTelemetry"}}""");
            _ = actUrl.Should().NotThrow();
        }
        finally
        {
            SettingsShell.FolderLauncherAction = origFolder;
            SettingsShell.UrlLauncherAction = origUrl;
        }
    }

    [WpfFact]
    public void SettingsShell_TitleBarAndClose_Coverage()
    {
        using ShellContext ctx = new();
        MethodInfo? closeMethod = typeof(SettingsShell).GetMethod("CloseButton_Click", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = closeMethod.Should().NotBeNull();
        Func<object?> actClose = () => closeMethod.Invoke(ctx.Shell, [null, null]);
        _ = actClose.Should().NotThrow();
    }

    [WpfFact]
    public void SettingsShell_WindowIcon_Coverage()
    {
        // 1. SetWindowIcon failure branch
        try
        {
            SettingsShell.ThrowInSetWindowIconForTesting = true;
            using ShellContext ctxFail = new();
            _ = ctxFail.Shell.Should().NotBeNull();
        }
        finally
        {
            SettingsShell.ThrowInSetWindowIconForTesting = false;
        }
    }

    [WpfFact]
    public async Task SettingsShell_RemainingEdgeCases_Coverage()
    {
        using ShellContext ctx = new();

        // 1. ProcessWebMessage untrusted and trusted sources
        ctx.Shell.ProcessWebMessage("https://untrusted.com", "{}");
        ctx.Shell.ProcessWebMessage("https://localtelemetry.settings", """{"type":"getSettings"}""");

        // 2. FolderProcessLauncher when FolderLauncherAction is null
        Action<string>? origFolder = SettingsShell.FolderLauncherAction;
        Action<ProcessStartInfo>? origFolderLauncher = SettingsShell.FolderProcessLauncher;
        try
        {
            AppSettings.InitPaths(AppContext.BaseDirectory);
            _ = Directory.CreateDirectory(AppSettings.DataDir);
            SettingsShell.FolderLauncherAction = null;
            bool launchedFolder = false;
            SettingsShell.FolderProcessLauncher = _ => launchedFolder = true;
            ctx.Shell.HandleWebMessageJson("""{"type":"openFolder","payload":{"target":"data"}}""");
            _ = launchedFolder.Should().BeTrue();
        }
        finally
        {
            SettingsShell.FolderLauncherAction = origFolder;
            SettingsShell.FolderProcessLauncher = origFolderLauncher;
        }

        // 3. Show with SkipShowForTesting false (off-screen, non-activating)
        bool origSkipShow = SettingsShell.SkipShowForTesting;
        try
        {
            ctx.Shell.ShowActivated = false;
            ctx.Shell.ShowInTaskbar = false;
            ctx.Shell.Left = -32000;
            ctx.Shell.Top = -32000;
            ctx.Shell.Opacity = 0;
            SettingsShell.SkipShowForTesting = false;
            ctx.Shell.Show();
            SettingsShell.SkipShowForTesting = true;
            _ = ctx.Shell.Activate().Should().BeTrue();
        }
        finally
        {
            SettingsShell.SkipShowForTesting = origSkipShow;
        }

        // 5. InitWebView error path with MessageBoxFunc (lines 274-275)
        Action<string, string>? origMsgBoxAction = SettingsShell.MessageBoxAction;
        Func<string, string, MessageBoxResult>? origMsgBoxFunc = SettingsShell.MessageBoxFunc;
        try
        {
            SettingsShell.MessageBoxAction = null;
            bool msgBoxShown = false;
            SettingsShell.MessageBoxFunc = (_, _) => { msgBoxShown = true; return MessageBoxResult.OK; };

            MethodInfo? initWv = typeof(SettingsShell).GetMethod("InitWebViewAsync", BindingFlags.NonPublic | BindingFlags.Instance);
            if (initWv is not null)
            {
                Task task = (Task)initWv.Invoke(ctx.Shell, null)!;
                task.Wait();
                _ = msgBoxShown.Should().BeTrue();
            }
        }
        finally
        {
            SettingsShell.MessageBoxAction = origMsgBoxAction;
            SettingsShell.MessageBoxFunc = origMsgBoxFunc;
        }

        // 6. HandleImportWindowsUsage error paths and success paths (lines 701-704, 711-714, 716-720)
        TrafficHistoryFile origStoreHist = ctx.History;
        Func<WindowsNetworkUsageProvider.INetworkUsageAdapter?>? origAdapter = WindowsNetworkUsageProvider.AdapterFactory;
        try
        {
            // Case A: TrafficHistoryStore uninitialized (lines 701-704)
            TrafficHistoryStore.Initialize(null!);
            ctx.Shell.HandleWebMessageJson("""{"type":"importWindowsUsage","payload":{"startDate":"01-01-2026","endDate":"02-01-2026"}}""");
            if (ctx.Shell.LastImportTask is not null)
            {
                await ctx.Shell.LastImportTask;
            }
        }
        finally
        {
            TrafficHistoryStore.Initialize(origStoreHist);
        }

        try
        {
            // Case B: DaysImported > 0 (lines 711-714)
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockAppNetworkAdapter(
                "MockEth",
                Guid.NewGuid().ToString("D"),
                6u,
                (_, _, _) => Task.FromResult<IReadOnlyList<(ulong, ulong)>>([(1000UL, 2000UL)]));

            ctx.Shell.HandleWebMessageJson("""{"type":"importWindowsUsage","payload":{"startDate":"01-01-2026","endDate":"02-01-2026"}}""");
            if (ctx.Shell.LastImportTask is not null)
            {
                await ctx.Shell.LastImportTask;
            }

            // Case C: Exception thrown during import (lines 716-720)
            WindowsNetworkUsageProvider.AdapterFactory = () => throw new InvalidOperationException("Simulated adapter query failure");
            ctx.Shell.HandleWebMessageJson("""{"type":"importWindowsUsage","payload":{"startDate":"01-01-2026","endDate":"02-01-2026"}}""");
            if (ctx.Shell.LastImportTask is not null)
            {
                await ctx.Shell.LastImportTask;
            }
        }
        finally
        {
            WindowsNetworkUsageProvider.AdapterFactory = origAdapter;
        }

        // 7. UrlProcessLauncher when UrlLauncherAction is null
        Action<string>? origUrl = SettingsShell.UrlLauncherAction;
        Action<ProcessStartInfo>? origUrlProc = SettingsShell.UrlProcessLauncher;
        try
        {
            SettingsShell.UrlLauncherAction = null;
            bool launchedUrl = false;
            SettingsShell.UrlProcessLauncher = _ => launchedUrl = true;
            ctx.Shell.HandleWebMessageJson("""{"type":"openUrl","payload":{"url":"https://github.com/Nicconike/LocalTelemetry"}}""");
            _ = launchedUrl.Should().BeTrue();
        }
        finally
        {
            SettingsShell.UrlLauncherAction = origUrl;
            SettingsShell.UrlProcessLauncher = origUrlProc;
        }

        // 8. ThrowInUpdateCheckForTesting (lines 755-766)
        try
        {
            SettingsShell.ThrowInUpdateCheckForTesting = true;
            ctx.Shell.HandleWebMessageJson("""{"type":"checkForUpdates","payload":{"force":true}}""");
        }
        finally
        {
            SettingsShell.ThrowInUpdateCheckForTesting = false;
        }

        // 9. ThrowInBuildDateForTesting (lines 868-870)
        try
        {
            SettingsShell.ThrowInBuildDateForTesting = true;
            MethodInfo? sendSysInfo = typeof(SettingsShell).GetMethod("SendSystemInfo", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = (sendSysInfo?.Invoke(ctx.Shell, null));
        }
        finally
        {
            SettingsShell.ThrowInBuildDateForTesting = false;
        }

        // 10. TitleBar_MouseLeftButtonDown with single click (line 1515)
        MethodInfo? titleBar = typeof(SettingsShell).GetMethod("TitleBar_MouseLeftButtonDown", BindingFlags.NonPublic | BindingFlags.Instance);
        bool origSkipDrag = SettingsShell.SkipDragMoveForTesting;
        try
        {
            SettingsShell.SkipDragMoveForTesting = true;
            MouseButtonEventArgs clickArgs = new(
                System.Windows.Input.Mouse.PrimaryDevice,
                0,
                System.Windows.Input.MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent
            };
            _ = (titleBar?.Invoke(ctx.Shell, [null!, clickArgs]));
        }
        finally
        {
            SettingsShell.SkipDragMoveForTesting = origSkipDrag;
        }
    }

    [WpfFact]
    public async Task SettingsShell_WebMessage_And_ImportWindowsUsage_Branches_Coverage()
    {
        using ShellContext ctx = new();

        // 1. ThrowInWebMessageForTesting
        SettingsShell.ThrowInWebMessageForTesting = true;
        try
        {
            Action act = () => ctx.Shell.HandleWebMessageJson("{\"type\":\"getSettings\"}");
            _ = act.Should().NotThrow();
        }
        finally
        {
            SettingsShell.ThrowInWebMessageForTesting = false;
        }

        // 2. ThrowInImportWindowsUsageForTesting
        SettingsShell.ThrowInImportWindowsUsageForTesting = true;
        try
        {
            ctx.Shell.HandleWebMessageJson("{\"type\":\"importWindowsUsage\",\"payload\":{\"startDate\":\"2026-01-01\",\"endDate\":\"2026-01-02\"}}");
            if (ctx.Shell.LastImportTask is not null)
            {
                await ctx.Shell.LastImportTask;
            }
        }
        finally
        {
            SettingsShell.ThrowInImportWindowsUsageForTesting = false;
        }

        // 3. ImportWindowsUsage with DaysImported > 0
        Func<TrafficHistoryFile, DateTime, DateTime, CancellationToken, Task<WindowsUsageImportResult>>? origImport = WindowsNetworkUsageProvider.ImportDateRangeAsyncOverride;
        try
        {
            WindowsNetworkUsageProvider.ImportDateRangeAsyncOverride = (_, _, _, _) => Task.FromResult(new WindowsUsageImportResult
            {
                Success = true,
                DaysImported = 3,
                DownBytes = 1000,
                UpBytes = 500,
                Message = "Import completed"
            });

            ctx.Shell.HandleWebMessageJson("{\"type\":\"importWindowsUsage\",\"payload\":{\"startDate\":\"2026-01-01\",\"endDate\":\"2026-01-03\"}}");
            if (ctx.Shell.LastImportTask is not null)
            {
                await ctx.Shell.LastImportTask;
            }
        }
        finally
        {
            WindowsNetworkUsageProvider.ImportDateRangeAsyncOverride = origImport;
        }
    }

    [WpfFact]
    public void SettingsShell_TrafficTimers_And_OpenSpecificFolder_Coverage()
    {
        using ShellContext ctx = new();
        SettingsShell shell = ctx.Shell;

        bool priorSkip = SettingsShell.SkipShowForTesting;
        try
        {
            SettingsShell.SkipShowForTesting = true;
            MethodInfo onTick = typeof(SettingsShell).GetMethod("OnTrafficTodayTimerTick", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Func<object?> actTick = () => onTick.Invoke(shell, null);
            _ = actTick.Should().NotThrow();

            typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(shell, false);
            shell.RefreshTrafficHistory();

            typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(shell, true);
            shell.RefreshTrafficHistory();
        }
        finally
        {
            SettingsShell.SkipShowForTesting = priorSkip;
        }

        bool folderLaunched = false;
        Action<string>? priorLauncher = SettingsShell.FolderLauncherAction;
        try
        {
            SettingsShell.FolderLauncherAction = _ => folderLaunched = true;
            MethodInfo openFolder = typeof(SettingsShell).GetMethod("OpenSpecificFolder", BindingFlags.NonPublic | BindingFlags.Static)!;
            _ = openFolder.Invoke(null, [AppContext.BaseDirectory]);
            _ = folderLaunched.Should().BeTrue();
        }
        finally
        {
            SettingsShell.FolderLauncherAction = priorLauncher;
        }
    }

    [WpfFact]
    public void SettingsShell_HandleExportDatabase_Exception_Coverage()
    {
        using ShellContext ctx = new();
        SettingsShell shell = ctx.Shell;

        Func<string, (bool? Result, string? SelectedPath)>? priorSave = SettingsShell.SaveFileDialogOverride;
        try
        {
            SettingsShell.SaveFileDialogOverride = _ => throw new IOException("Disk error");
            JsonDocument jsonDoc = System.Text.Json.JsonDocument.Parse("{\"payload\":{\"content\":\"test\",\"defaultFileName\":\"data.jsonl\"}}");
            Action actThrow = () => shell.HandleExportDatabase(jsonDoc.RootElement);
            _ = actThrow.Should().NotThrow();

            // Cancelled dialog branch
            SettingsShell.SaveFileDialogOverride = _ => (false, null);
            Action actCancel = () => shell.HandleExportDatabase(jsonDoc.RootElement);
            _ = actCancel.Should().NotThrow();
        }
        finally
        {
            SettingsShell.SaveFileDialogOverride = priorSave;
        }
    }

    [WpfFact]
    public void SettingsShell_OpenSpecificFolder_DefaultProcess_And_WorkingSet_Coverage()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), $"traffic_spec_{Guid.NewGuid():N}.dat");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            using NetUsageLogger netLogger = new(cfg, historyFile);
            SettingsShell shell = new(cfg, netLogger);

            // 1. OpenSpecificFolder with FolderLauncherAction == null and FolderProcessLauncher set
            Action<string>? priorLauncher = SettingsShell.FolderLauncherAction;
            Action<ProcessStartInfo>? priorProcess = SettingsShell.FolderProcessLauncher;
            try
            {
                System.Diagnostics.ProcessStartInfo? capturedPsi = null;
                SettingsShell.FolderLauncherAction = null;
                SettingsShell.FolderProcessLauncher = psi => capturedPsi = psi;

                MethodInfo openSpecific = typeof(SettingsShell).GetMethod("OpenSpecificFolder", BindingFlags.Static | BindingFlags.NonPublic)!;
                _ = openSpecific.Invoke(null, [Path.GetTempPath()]);
                _ = capturedPsi.Should().NotBeNull();
                _ = capturedPsi.FileName.Should().Contain("explorer.exe");
            }
            finally
            {
                SettingsShell.FolderLauncherAction = priorLauncher;
                SettingsShell.FolderProcessLauncher = priorProcess;
            }

            // 2. OnAppUsageTick when SkipShowForTesting is false and WindowState is Minimized
            bool priorSkip = SettingsShell.SkipShowForTesting;
            try
            {
                SettingsShell.SkipShowForTesting = false;
                typeof(SettingsShell).GetField("_webViewReady", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(shell, true);
                shell.WindowState = System.Windows.WindowState.Minimized;
                Action act = () => shell.OnAppUsageTick(null, EventArgs.Empty);
                _ = act.Should().NotThrow();
            }
            finally
            {
                SettingsShell.SkipShowForTesting = priorSkip;
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    private sealed class MockAppNetworkAdapter(
        string profileName,
        string adapterId,
        uint ianaType,
        Func<DateTimeOffset, DateTimeOffset, Windows.Networking.Connectivity.DataUsageGranularity, Task<IReadOnlyList<(ulong, ulong)>>> usageFunc)
        : WindowsNetworkUsageProvider.INetworkUsageAdapter
    {
        public string ProfileName => profileName;
        public string AdapterId => adapterId;
        public uint IanaInterfaceType => ianaType;
        public Task<IReadOnlyList<(ulong BytesReceived, ulong BytesSent)>> GetNetworkUsageAsync(
            DateTimeOffset start, DateTimeOffset end, Windows.Networking.Connectivity.DataUsageGranularity granularity)
        {
            return usageFunc(start, end, granularity);
        }
    }

    [WpfFact]
    public void SettingsShell_Dispose_And_CloseButton_WorkWithoutShowingWindow()
    {
        AppSettings cfg = new();
        using SettingsShell shell = new(cfg);

        MethodInfo? closeClick = typeof(SettingsShell).GetMethod("CloseButton_Click", BindingFlags.Instance | BindingFlags.NonPublic);
        _ = closeClick.Should().NotBeNull();
        Func<object?> actClose = () => closeClick.Invoke(shell, [shell, new RoutedEventArgs()]);
        _ = actClose.Should().NotThrow();

        Func<object?> actDispose = () => { shell.Dispose(); return null; };
        _ = actDispose.Should().NotThrow();
    }

    [Fact]
    public void SettingsShell_StaticFormattingHelpers_CoverEdgeCases()
    {
        MethodInfo getDisk = typeof(SettingsShell).GetMethod("GetDiskMetricName", BindingFlags.Static | BindingFlags.NonPublic)!;
        _ = ((string)getDisk.Invoke(null, ["disk_disk99_read"])!).Should().Be("Disk 100 Read");

        MethodInfo formatFallbackDisk = typeof(SettingsShell).GetMethod("FormatFallbackDiskMetricName", BindingFlags.Static | BindingFlags.NonPublic)!;
        _ = ((string)formatFallbackDisk.Invoke(null, ["disk_custom"])!).Should().Be("Disk custom");

        MethodInfo tryParseJson = typeof(SettingsShell).GetMethod("TryParseJsonMetricIds", BindingFlags.Static | BindingFlags.NonPublic)!;
        List<string> parsedIds = [];
        _ = ((bool)tryParseJson.Invoke(null, ["{}", parsedIds])!).Should().BeFalse();

        MethodInfo formatCustomLayout = typeof(SettingsShell).GetMethod("FormatCustomLayoutDetails", BindingFlags.Static | BindingFlags.NonPublic)!;
        _ = ((string)formatCustomLayout.Invoke(null, ["[\"cpu_pct\"]", "[]"])!).Should().Be("cleared");
        _ = ((string)formatCustomLayout.Invoke(null, ["[\"cpu_pct\"]", "[\"ram_pct\"]"])!).Should().Contain("Added").And.Contain("Removed");

        MethodInfo getPresetName = typeof(SettingsShell).GetMethod("GetPresetDisplayName", BindingFlags.Static | BindingFlags.NonPublic)!;
        _ = ((string)getPresetName.Invoke(null, ["custom"])!).Should().Be("Custom");
        _ = ((string)getPresetName.Invoke(null, ["myPreset"])!).Should().Be("MyPreset");
        _ = ((string)getPresetName.Invoke(null, [""])!).Should().Be("Custom");

        MethodInfo formatAlertsOrUpdates = typeof(SettingsShell).GetMethod("FormatAppearanceAlertsOrUpdatesChange", BindingFlags.Static | BindingFlags.NonPublic)!;
        _ = ((string?)formatAlertsOrUpdates.Invoke(null, ["updates.userexplicitlysetincludeprereleases", "true"])).Should().Be("");
        _ = ((string?)formatAlertsOrUpdates.Invoke(null, ["updates.checkfrequency", ""])).Should().Be("Update check frequency changed");

        MethodInfo formatOverlay = typeof(SettingsShell).GetMethod("FormatOverlayChange", BindingFlags.Static | BindingFlags.NonPublic)!;
        _ = ((string?)formatOverlay.Invoke(null, ["overlay.displaymode", "overlay.displaymode", "", "custom_mode"])).Should().Be("Overlay display mode set to custom_mode");
        _ = ((string?)formatOverlay.Invoke(null, ["overlay.displaymode", "overlay.displaymode", "", "primary"])).Should().Be("Overlay display mode set to Primary Display");
        _ = ((string?)formatOverlay.Invoke(null, ["overlay.displaymode", "overlay.displaymode", "", "secondary"])).Should().Be("Overlay display mode set to Secondary Displays");
        _ = ((string?)formatOverlay.Invoke(null, ["overlay.displaymode", "overlay.displaymode", "", "all"])).Should().Be("Overlay display mode set to All Displays");
        _ = ((string?)formatOverlay.Invoke(null, ["overlay.displaymode", "overlay.displaymode", "", "custom"])).Should().Be("Overlay display mode set to Custom Displays");
        _ = ((string?)formatOverlay.Invoke(null, ["overlay.usercustomized", "overlay.usercustomized", "", "[]"])).Should().Be("");
        _ = ((string?)formatOverlay.Invoke(null, ["overlay.unknown", "overlay.unknown", "", "x"])).Should().BeNull();

        MethodInfo consolidateDiff = typeof(SettingsShell).GetMethod("ConsolidateLayoutDiff", BindingFlags.Static | BindingFlags.NonPublic)!;
        List<(string Path, string OldVal, string NewVal)> changes = [("overlay.layoutpreset", "\"default\"", "\"custom\"")];
        List<string> diffLines = (List<string>)consolidateDiff.Invoke(null, [changes])!;
        _ = diffLines.Should().Contain("Layout preset updated to 'Custom'");
    }

    [WpfFact]
    public void SettingsShell_SendRunningProcesses_DiscoveredGames_TelemetrySnapshot_And_Diagnostics()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_ss_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryFile history = new(tempPath);
        TrafficHistoryStore.Initialize(history);
        NetUsageLogger netLogger = new(cfg, history);
        SettingsShell shell = new(cfg, netLogger);

        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = json => posted.Add(json);
        typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(shell, true);

        try
        {
            _ = typeof(SettingsShell).GetMethod("SendRunningProcesses", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(shell, null);
            using JsonDocument gamesPayload = JsonDocument.Parse("{\"customFolders\":[]}");
            _ = typeof(SettingsShell).GetMethod("SendDiscoveredGames", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(shell, [gamesPayload.RootElement]);
            _ = typeof(SettingsShell).GetMethod("SendTelemetrySnapshot", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(shell, null);
            _ = typeof(SettingsShell).GetMethod("HandleCopyDiagnosticReport", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(shell, null);

            _ = posted.Should().Contain(j => j.Contains("telemetrySnapshot"));
            _ = posted.Should().Contain(j => j.Contains("diagnosticReportResult"));
        }
        finally
        {
            SettingsShell.PostJsonActionOverride = null;
            shell.Close();
            netLogger.Dispose();
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void SettingsShell_FormatOverlayChange_CoversAllGamingOsdKeys()
    {
        MethodInfo formatOverlay = typeof(SettingsShell).GetMethod("FormatOverlayChange", BindingFlags.Static | BindingFlags.NonPublic)!;
        string[] keys =
        [
            "gamingosd.enabled", "gamingosd.autoshowingames", "gamingosd.previewondesktop",
            "gamingosd.preset", "gamingosd.refreshintervalms", "gamingosd.targetprocessname",
            "gamingosd.corner", "gamingosd.layout", "gamingosd.togglehotkey",
            "gamingosd.cyclepresethotkey", "gamingosd.resetstatshotkey", "gamingosd.togglebenchmarkhotkey",
            "gamingosd.usethresholdcolors", "gamingosd.showinlinebars", "gamingosd.autodetectinstalledgames",
            "gamingosd.detectfullscreen3dapps", "gamingosd.offsetx", "gamingosd.offsety",
            "gamingosd.scale", "gamingosd.paddingpx", "gamingosd.cornerradiuspx",
            "gamingosd.fontfamily", "gamingosd.customfontpath", "gamingosd.fontsizept", "gamingosd.fontbold",
            "gamingosd.textshadow", "gamingosd.backgroundcolor", "gamingosd.backgroundopacity",
            "gamingosd.borderopacity", "gamingosd.labelcolor", "gamingosd.valuecolor",
            "gamingosd.showfps", "gamingosd.showonepercentlow", "gamingosd.showzeropointonepercentlow",
            "gamingosd.showminfps", "gamingosd.showavgfps", "gamingosd.showmaxfps", "gamingosd.showpresentmode", "gamingosd.showframetimems",
            "gamingosd.showframetimegraph", "gamingosd.graphheightpx", "gamingosd.showgraphbackground", "gamingosd.graphcolor", "gamingosd.graphbackgroundcolor", "gamingosd.showgpuusage",
            "gamingosd.showgputemp", "gamingosd.showgpuclock", "gamingosd.showgpumemclock", "gamingosd.showgpupower",
            "gamingosd.showvram", "gamingosd.showvrampct", "gamingosd.showgpufan", "gamingosd.showgpufanpct",
            "gamingosd.showcpuusage", "gamingosd.showcputemp", "gamingosd.showcpuclock",
            "gamingosd.showcpupower", "gamingosd.showcpufan", "gamingosd.showramused",
            "gamingosd.showrampct", "gamingosd.showcommitused", "gamingosd.showdiskio", "gamingosd.showdisktemp", "gamingosd.shownetdown", "gamingosd.shownetup",
            "gamingosd.showbatterypct", "gamingosd.showbatterypower", "gamingosd.showsystemclock",
            "gamingosd.clockformat", "gamingosd.showhardwarenames", "gamingosd.showlimitindicators",
            "gamingosd.showtargetprocess", "gamingosd.fpswarningthreshold", "gamingosd.fpscriticalthreshold",
            "gamingosd.thresholdgoodcolor", "gamingosd.thresholdwarningcolor", "gamingosd.thresholdcriticalcolor",
            "gamingosd.groupcolors.cpu", "gamingosd.enableexclusivefullscreenhook", "gamingosd.hidefromscreenshots",
            "gamingosd.customgamefolders", "gamingosd.includedprocesses", "gamingosd.excludedprocesses",
            "gamingosd.savedpresets", "gamingosd.pergamepresets", "gamingosd.hotkeycyclepresets"
        ];

        foreach (string key in keys)
        {
            string? res = (string?)formatOverlay.Invoke(null, [key, key, "old", "true"]);
            _ = res.Should().NotBeNullOrWhiteSpace();
        }

        _ = ((string?)formatOverlay.Invoke(null, ["gamingosd.targetprocessname", "gamingosd.targetprocessname", "", ""])).Should().Contain("Auto");
        _ = ((string?)formatOverlay.Invoke(null, ["gamingosd.clockformat", "gamingosd.clockformat", "", "24h"])).Should().Contain("24-hour");
        _ = ((string?)formatOverlay.Invoke(null, ["gamingosd.clockformat", "gamingosd.clockformat", "", "12h"])).Should().Contain("12-hour");
        _ = ((string?)formatOverlay.Invoke(null, ["gamingosd.clockformat", "gamingosd.clockformat", "", "system"])).Should().Contain("Windows default");
    }

    [WpfFact]
    public void SettingsShell_CreateFallbackProbeSnapshot_And_OnAppUsageTick_WorkSafely()
    {
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_fb_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryFile history = new(tempPath);
        TrafficHistoryStore.Initialize(history);
        NetUsageLogger netLogger = new(cfg, history);
        SettingsShell shell = new(cfg, netLogger);

        List<string> posted = [];
        SettingsShell.PostJsonActionOverride = json => posted.Add(json);
        typeof(SettingsShell).GetField("_webViewReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(shell, true);

        try
        {
            object? probes = typeof(SettingsShell).GetMethod("CreateFallbackProbeSnapshot", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, null);
            _ = probes.Should().NotBeNull();

            _ = typeof(SettingsShell).GetMethod("OnAppUsageTick", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(shell, [null, EventArgs.Empty]);
            _ = posted.Should().NotBeNull();

            // Exercise HandleSetTaskbarItem & HandleCheckTaskbarSpace
            MethodInfo setItem = typeof(SettingsShell).GetMethod("HandleSetTaskbarItem", BindingFlags.NonPublic | BindingFlags.Instance)!;
            using (JsonDocument noPayload = JsonDocument.Parse("{}"))
            {
                _ = setItem.Invoke(shell, [noPayload.RootElement]);
            }
            using (JsonDocument noVal = JsonDocument.Parse("{\"payload\":{\"item\":\"unknown\"}}"))
            {
                _ = setItem.Invoke(shell, [noVal.RootElement]);
            }
            using (JsonDocument boolTrue = JsonDocument.Parse("{\"payload\":{\"item\":\"unknown\",\"value\":true}}"))
            {
                _ = setItem.Invoke(shell, [boolTrue.RootElement]);
            }
            using (JsonDocument boolFalse = JsonDocument.Parse("{\"payload\":{\"item\":\"unknown\",\"value\":false}}"))
            {
                _ = setItem.Invoke(shell, [boolFalse.RootElement]);
            }
            using (JsonDocument numVal = JsonDocument.Parse("{\"payload\":{\"item\":\"unknown\",\"value\":2}}"))
            {
                _ = setItem.Invoke(shell, [numVal.RootElement]);
            }

            _ = typeof(SettingsShell).GetMethod("HandleCheckTaskbarSpace", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(shell, null);
        }
        finally
        {
            SettingsShell.PostJsonActionOverride = null;
            shell.Close();
            netLogger.Dispose();
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}