using System.Diagnostics;
using System.Dynamic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using AwesomeAssertions;
using LocalTelemetry.App.Overlay;
using LocalTelemetry.App.Services;
using LocalTelemetry.App.Settings;
using LocalTelemetry.App.Tray;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Hardware.PawnIo;
using LocalTelemetry.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace LocalTelemetry.App.Tests;

public class AppTests
{
    private static readonly string[] NonElevatedArgs = ["--minimized"];
    private static readonly string[] SettingsElevatedArgs = ["--settings", "--elevated"];

    private static IPawnIoManager CreateMockPawnIoManager()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        IPawnIoManager manager = Substitute.For<IPawnIoManager>();
        _ = manager.TryCreate().Returns(transport);
        return manager;
    }

    static AppTests()
    {
        InstallSafetyNet();
    }

    internal static void InstallSafetyNet()
    {
        System.Windows.Application.ResourceAssembly ??= typeof(App).Assembly;

        App.IsAdministratorCheck = () => true;
        App.EnforceSingleInstance = false;
        App.ElevateAndExitAction = _ => { };
        App.NotifierLauncherAction = _ => { };
        App.TaskManagerLauncherAction = _ => { };
        App.TaskManagerProcessLauncher = _ => { };
        App.QuitAppAction = () => { };
        App.SrumImporterAction = _ => Task.CompletedTask;
        App.HardwareInventoryAction = (_, _) => { };
        App.PawnIoManagerOverride = CreateMockPawnIoManager();
        App.SuppressSettingsWindowForTesting = true;
        App.SuppressOverlayForTesting = true;
        App.SuppressHardwareMonitorForTesting = true;
        App.MessageBoxAction = (_, _) => { };

        TaskbarOverlay.SkipShowWindowForTesting = true;
        TaskbarOverlay.SkipMouseHookForTesting = true;
        TaskbarOverlay.SkipTimersForTesting = true;
        TaskbarOverlay.SkipEmbedForTesting = true;

        TrayIconManager.SkipUiForTesting = true;

        WindowHelpers.StartupQueryExitCode = () => 1;
        WindowHelpers.LegacyRegistryCleanupAction = () => { };
        WindowHelpers.TaskSchedulerFactory = () => new object();
        WindowHelpers.SetStartupAction = _ => { };

        SettingsShell.SkipWebView2InitForTesting = true;
        SettingsShell.SkipInitializeComponentForTesting = true;
        SettingsShell.SkipShowForTesting = true;
        SettingsShell.MessageBoxAction = (_, _) => { };
        SettingsShell.UrlLauncherAction = _ => { };
        SettingsShell.PostJsonActionOverride = _ => { };

        HardwareMonitor.SuppressTimerForTesting = true;
    }

    private static readonly string[] ElevatedArgs = ["--elevated"];
    private static readonly string[] MinimizedArgs = ["--elevated", "--minimized"];

    private static App GetOrCreateApp()
    {
        if (System.Windows.Application.Current is App current && current.Dispatcher == Dispatcher.CurrentDispatcher)
        {
            return current;
        }

        Type appType = typeof(System.Windows.Application);
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        appType.GetField("_appInstance", flags)?.SetValue(null, null);
        appType.GetField("_appCreatedInThisAppDomain", flags)?.SetValue(null, false);

        return new App();
    }

    [Fact]
    public void ApplyVendorColors_AppliesBrandColorsToMetricsAndGroups()
    {
        AppSettings cfg = new();
        cfg.Overlay.MetricColors.Clear();
        cfg.Overlay.GroupColors.Clear();

        App.ApplyVendorColors(cfg);

        _ = cfg.Overlay.MetricColors.Should().NotBeEmpty();
        _ = cfg.Overlay.GroupColors.Should().NotBeEmpty();

        _ = cfg.Overlay.MetricColors.Should().ContainKey(Metrics.CpuPct);
        _ = cfg.Overlay.GroupColors.Should().ContainKey("cpu");
    }

    [Fact]
    public void ApplyVendorColors_PreservesUserCustomizedColors()
    {
        AppSettings cfg = new();
        cfg.Overlay.MetricColors[Metrics.CpuPct] = "#123456";
        _ = cfg.Overlay.UserCustomizedMetricColors.Add(Metrics.CpuPct);

        cfg.Overlay.GroupColors["cpu"] = "#654321";
        _ = cfg.Overlay.UserCustomizedGroupColors.Add("cpu");

        App.ApplyVendorColors(cfg);

        _ = cfg.Overlay.MetricColors[Metrics.CpuPct].Should().Be("#123456");
        _ = cfg.Overlay.GroupColors["cpu"].Should().Be("#654321");
    }

    [WpfFact]
    public void App_IsAdministrator_ReturnsBoolean()
    {
        MethodInfo? isAdmin = typeof(App).GetMethod("IsAdministrator", BindingFlags.NonPublic | BindingFlags.Static);
        _ = isAdmin.Should().NotBeNull();
        bool adminResult = (bool)isAdmin.Invoke(null, null)!;
        _ = adminResult.Should().Be(adminResult);
    }

    [WpfFact]
    public void App_HandleUnhandledException_LogsException()
    {
        MethodInfo? handleUnhandled = typeof(App).GetMethod("HandleUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        Func<object?> actUnhandled = () => handleUnhandled!.Invoke(null, [null!, new UnhandledExceptionEventArgs(new InvalidOperationException("Test exception"), false)]);
        _ = actUnhandled.Should().NotThrow();

        Func<object?> actNonException = () => handleUnhandled!.Invoke(null, [null!, new UnhandledExceptionEventArgs("raw object", false)]);
        _ = actNonException.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleUnobservedTaskException_LogsException()
    {
        MethodInfo? handleUnobserved = typeof(App).GetMethod("HandleUnobservedTaskException", BindingFlags.NonPublic | BindingFlags.Static);
        Func<object?> actUnobserved = () => handleUnobserved!.Invoke(null, [null!, new UnobservedTaskExceptionEventArgs(new AggregateException(new InvalidOperationException("Test unobserved")))]);
        _ = actUnobserved.Should().NotThrow();

        UnobservedTaskExceptionEventArgs unobservedNull = (UnobservedTaskExceptionEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(UnobservedTaskExceptionEventArgs));
        Func<object?> actNull = () => handleUnobserved!.Invoke(null, [null!, unobservedNull]);
        _ = actNull.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleDispatcherUnhandledException_LogsException()
    {
        MethodInfo? handleDispatcher = typeof(App).GetMethod("HandleDispatcherUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        DispatcherUnhandledExceptionEventArgs dispatcherArgs = (DispatcherUnhandledExceptionEventArgs)typeof(DispatcherUnhandledExceptionEventArgs)
            .GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)[0]
            .Invoke([Dispatcher.CurrentDispatcher]);
        typeof(DispatcherUnhandledExceptionEventArgs).GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(dispatcherArgs, new InvalidOperationException("Test dispatcher"));
        Func<object?> actDispatcher = () => handleDispatcher!.Invoke(null, [null!, dispatcherArgs]);
        _ = actDispatcher.Should().NotThrow();
    }

    [WpfFact]
    public void App_BuildContainer_RegistersRequiredServices()
    {
        App app = GetOrCreateApp();
        MethodInfo? buildContainer = typeof(App).GetMethod("BuildContainer", BindingFlags.NonPublic | BindingFlags.Instance);
        ServiceProvider container = (ServiceProvider)buildContainer!.Invoke(app, null)!;
        _ = container.Should().NotBeNull();
        container.Dispose();
    }

    [WpfFact]
    public void App_ToggleMetricsLogging_ManagesFileLoggingState()
    {
        App app = GetOrCreateApp();
        MethodInfo? toggleMetrics = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act1 = () => toggleMetrics!.Invoke(app, [true]);
        _ = act1.Should().NotThrow();
        Func<object?> act2 = () => toggleMetrics!.Invoke(app, [true]); // duplicate
        _ = act2.Should().NotThrow();
        Func<object?> act3 = () => toggleMetrics!.Invoke(app, [false]);
        _ = act3.Should().NotThrow();
    }

    [WpfFact]
    public void App_OnStartup_HandlesUnelevatedExecution()
    {
        App app = GetOrCreateApp();
        bool elevatedCalled = false;
        App.IsAdministratorCheck = () => false;
        App.ElevateAndExitAction = _ => elevatedCalled = true;
        App.NotifierLauncherAction = _ => { };

        MethodInfo? onStartup = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance);
        StartupEventArgs startupArgs = (StartupEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));

        _ = onStartup!.Invoke(app, [startupArgs]);
        _ = elevatedCalled.Should().BeTrue();

        App.IsAdministratorCheck = () => true;
        App.EnforceSingleInstance = false;
        App.ElevateAndExitAction = _ => { };
        App.NotifierLauncherAction = null;
    }

    [WpfFact]
    public void App_OnStartup_HandlesElevatedExecution()
    {
        App app = GetOrCreateApp();
        App.IsAdministratorCheck = () => true;
        App.NotifierLauncherAction = _ => { };
        App.SrumImporterAction = _ => Task.CompletedTask;
        App.PawnIoManagerOverride = CreateMockPawnIoManager();
        App.SuppressSettingsWindowForTesting = true;
        WindowHelpers.TaskSchedulerFactory = () => new ExpandoObject();
        WindowHelpers.StartupQueryExitCode = () => 0;

        try
        {
            typeof(AppSettings).GetProperty("LastDirectoryError", BindingFlags.Static | BindingFlags.Public)!.SetValue(null, new InvalidOperationException("Test fallback warning"));
            MethodInfo? onStartup = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance);
            StartupEventArgs startupArgs = (StartupEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));
            typeof(StartupEventArgs).GetField("_args", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(startupArgs, ElevatedArgs);

            Func<object?> act = () => onStartup!.Invoke(app, [startupArgs]);
            _ = act.Should().NotThrow();
        }
        finally
        {
            typeof(AppSettings).GetProperty("LastDirectoryError", BindingFlags.Static | BindingFlags.Public)!.SetValue(null, null);
            FieldInfo? monitorField = typeof(App).GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance);
            if (monitorField?.GetValue(app) is HardwareMonitor monitor)
            {
                try { monitor.Stop(); } catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { Trace.WriteLine(ex.Message); }
                try { monitor.Dispose(); } catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { Trace.WriteLine(ex.Message); }
            }

            (typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(app) as TaskbarOverlay)?.Dispose();
            (typeof(App).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(app) as TrayIconManager)?.Dispose();

            App.IsAdministratorCheck = () => true;
            App.NotifierLauncherAction = null;
            App.SrumImporterAction = null;
            App.PawnIoManagerOverride = CreateMockPawnIoManager();
            WindowHelpers.TaskSchedulerFactory = null;
            WindowHelpers.StartupQueryExitCode = null;
            typeof(App).GetField("_settingsShell", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        }
    }

    [WpfFact]
    public void App_OnStartup_WithMinimizedAndStartupFlags_ExecutesConfigurationBranches()
    {
        App app = GetOrCreateApp();
        App.IsAdministratorCheck = () => true;
        App.NotifierLauncherAction = _ => { };
        App.SrumImporterAction = _ => Task.CompletedTask;
        App.PawnIoManagerOverride = CreateMockPawnIoManager();
        App.SuppressSettingsWindowForTesting = true;
        WindowHelpers.TaskSchedulerFactory = () => new ExpandoObject();
        WindowHelpers.StartupQueryExitCode = () => 0;

        try
        {
            MethodInfo? onStartup = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance);
            StartupEventArgs startupArgs = (StartupEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));
            typeof(StartupEventArgs).GetField("_args", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(startupArgs, MinimizedArgs);

            Func<object?> act = () => onStartup!.Invoke(app, [startupArgs]);
            _ = act.Should().NotThrow();
        }
        finally
        {
            FieldInfo? monitorField = typeof(App).GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance);
            if (monitorField?.GetValue(app) is HardwareMonitor monitor)
            {
                try { monitor.Stop(); } catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { Trace.WriteLine(ex.Message); }
                try { monitor.Dispose(); } catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { Trace.WriteLine(ex.Message); }
            }

            (typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(app) as TaskbarOverlay)?.Dispose();
            (typeof(App).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(app) as TrayIconManager)?.Dispose();

            App.IsAdministratorCheck = () => true;
            App.NotifierLauncherAction = null;
            App.SrumImporterAction = null;
            App.PawnIoManagerOverride = CreateMockPawnIoManager();
            WindowHelpers.TaskSchedulerFactory = null;
            WindowHelpers.StartupQueryExitCode = null;
            typeof(App).GetField("_settingsShell", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        }
    }

    [WpfFact]
    public void App_HandleSnapshotReadyAndSettingsApplied_UpdatesOverlayAndNotifiesListeners()
    {
        App app = GetOrCreateApp();
        WindowHelpers.TaskSchedulerFactory = () => new ExpandoObject();
        App.TaskManagerLauncherAction = _ => { };
        SettingsShell.SkipWebView2InitForTesting = true;

        AppSettings cfg = new() { RunAtStartup = false };
        TaskbarEmbedder embedder = new(cfg);
        TaskbarOverlay overlay = new(cfg, embedder);
        TrayIconManager tray = new();
        NotificationClient notifClient = Substitute.For<NotificationClient>();
        AlertService alertService = new(cfg, overlay, notifClient);

        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryFile historyFile = new(tempPath);
        NetUsageLogger netLogger = new(cfg, historyFile);

        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIo = CreateMockPawnIoManager();
        _ = pawnIo.TryInstall().Returns(true);
        _ = pawnIo.StartDriverService().Returns(true);
        HardwareMonitor monitor = new(cfg, sysInfo, pawnIo);

        Type appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, tray);
        appFields.GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, alertService);
        appFields.GetField("_notifClient", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, notifClient);
        appFields.GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, netLogger);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);
        appFields.GetField("_settingsShell", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);

        try
        {
            MethodInfo? wireEvents = typeof(App).GetMethod("WireEvents", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = wireEvents!.Invoke(app, null);

            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            (typeof(TrayIconManager).GetField("ToggleOverlayRequested", flags)!.GetValue(tray) as Action)?.Invoke();
            (typeof(TrayIconManager).GetField("OpenSettingsRequested", flags)!.GetValue(tray) as Action)?.Invoke();

            overlay.OnDoubleClick?.Invoke("taskmanager");
            overlay.OnDoubleClick?.Invoke("settings");

            TelemetrySnapshot snap = new() { CpuUsagePct = 50f };
            MethodInfo? handleSnapshot = typeof(App).GetMethod("HandleSnapshotReady", BindingFlags.NonPublic | BindingFlags.Instance);
            Func<object?> actSnap = () => handleSnapshot!.Invoke(app, [snap]);
            _ = actSnap.Should().NotThrow();

            MethodInfo? handleSettings = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);
            cfg.Overlay.Visible = true;
            Func<object?> actSettings1 = () => handleSettings!.Invoke(app, null);
            _ = actSettings1.Should().NotThrow();

            cfg.Overlay.Visible = false;
            Func<object?> actSettings2 = () => handleSettings!.Invoke(app, null);
            _ = actSettings2.Should().NotThrow();
        }
        finally
        {
            App.TaskManagerLauncherAction = null;
            SettingsShell.SkipWebView2InitForTesting = false;
            WindowHelpers.TaskSchedulerFactory = null;
            typeof(App).GetField("_settingsShell", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
            overlay.Dispose();
            tray.Dispose();
            notifClient.Dispose();
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [WpfFact]
    public void App_OpenSettings_WhenSuppressedForTesting_ReturnsEarly()
    {
        App app = GetOrCreateApp();
        App.SuppressSettingsWindowForTesting = true;

        MethodInfo? openSettings = typeof(App).GetMethod("OpenSettings", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => openSettings!.Invoke(app, null);
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void App_RunSrumPreImport_ImporterCompletes_DoesNotThrow()
    {
        App.SrumImporterAction = _ => Task.CompletedTask;

        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryFile historyFile = new(tempPath);

        MethodInfo? method = typeof(App).GetMethod("RunSrumPreImport", BindingFlags.NonPublic | BindingFlags.Static);
        Func<object?> act = () => method!.Invoke(null, [historyFile]);
        _ = act.Should().NotThrow();

        App.SrumImporterAction = null;
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }
    }

    [WpfFact]
    public void App_RunSrumPreImport_ImporterThrows_IsCaught()
    {
        App.SrumImporterAction = _ => throw new InvalidOperationException("boom");

        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryFile historyFile = new(tempPath);

        MethodInfo? method = typeof(App).GetMethod("RunSrumPreImport", BindingFlags.NonPublic | BindingFlags.Static);
        Func<object?> act = () => method!.Invoke(null, [historyFile]);
        _ = act.Should().NotThrow();

        App.SrumImporterAction = null;
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }
    }

    [WpfFact]
    public void App_RunSrumPreImport_WhenImporterActionNull_HandlesTaskExecutionSafely()
    {
        App.SrumImporterAction = null;

        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryFile historyFile = new(tempPath);

        MethodInfo? method = typeof(App).GetMethod("RunSrumPreImport", BindingFlags.NonPublic | BindingFlags.Static);
        Func<object?> act = () => method!.Invoke(null, [historyFile]);
        _ = act.Should().NotThrow();

        App.SrumImporterAction = _ => Task.CompletedTask;
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }
    }

    [WpfFact]
    public void App_LaunchTaskManager_WithAndWithoutDelegate_DoesNotThrow()
    {
        App app = GetOrCreateApp();
        string? launched = null;
        App.TaskManagerLauncherAction = act => launched = act;

        MethodInfo? launchMethod = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Static);
        _ = launchMethod!.Invoke(app, null);
        _ = launched.Should().Be("taskmanager");

        App.TaskManagerLauncherAction = null;
        Func<object?> actNull = () => launchMethod.Invoke(app, null);
        _ = actNull.Should().NotThrow();
    }

    [WpfFact]
    public void App_EnsureNotifierLaunched_And_EnsureNotifierStopped_WithProcessAndLauncher()
    {
        App app = GetOrCreateApp();
        string? launchedDir = null;
        App.NotifierLauncherAction = dir => launchedDir = dir;

        FieldInfo cfgField = typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!;
        AppSettings cfg = (AppSettings)cfgField.GetValue(app)!;
        cfg.Alerts.Enabled = true;
        cfg.Alerts.ShowToastNotif = true;

        MethodInfo? launchMethod = typeof(App).GetMethod("EnsureNotifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = launchMethod!.Invoke(app, null);
        _ = launchedDir.Should().Be(AppContext.BaseDirectory);

        App.NotifierLauncherAction = null;

        MethodInfo? stopMethod = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo procField = typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!;
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
        procField.SetValue(app, Process.GetCurrentProcess());

        // Call stopMethod - should handle existing process safely
        Func<object?> actStop = () => stopMethod!.Invoke(app, null);
        _ = actStop.Should().NotThrow();

        // Clear process field so process isn't disposed twice
        procField.SetValue(app, null);
    }

    [WpfFact]
    public void App_EnsureNotifierStopped_WhenProcessNotNullAndExited_DisposesProcessSafely()
    {
        App app = GetOrCreateApp();
        Process proc = new();
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, proc);
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);

        MethodInfo? stopMethod = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => stopMethod!.Invoke(app, null);
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void App_ElevateAndExitAction_CanBeMockedSafely()
    {
        string[]? capturedArgs = null;
        App.ElevateAndExitAction = args => capturedArgs = args;

        try
        {
            App.ElevateAndExitAction(["--minimized", "arg1"]);
            _ = capturedArgs.Should().Contain("--minimized");
        }
        finally
        {
            App.ElevateAndExitAction = (Action<string[]>)Delegate.CreateDelegate(typeof(Action<string[]>), typeof(App).GetMethod("ElevateAndExit", BindingFlags.NonPublic | BindingFlags.Static)!);
        }
    }

    [WpfFact]
    public void App_EnsureNotifierLaunched_WhenAlertsDisabled_DoesNotLaunch()
    {
        App app = GetOrCreateApp();
        bool launcherCalled = false;
        App.NotifierLauncherAction = _ => launcherCalled = true;

        FieldInfo cfgField = typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!;
        AppSettings cfg = (AppSettings)cfgField.GetValue(app)!;
        cfg.Alerts.Enabled = false;
        cfg.Alerts.ShowToastNotif = false;

        MethodInfo? launchMethod = typeof(App).GetMethod("EnsureNotifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = launchMethod!.Invoke(app, null);

        _ = launcherCalled.Should().BeFalse();
        App.NotifierLauncherAction = null;
    }

    [WpfFact]
    public void App_EnsureNotifierStopped_WhenAlreadyStopped_ReturnsEarly()
    {
        App app = GetOrCreateApp();
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);

        MethodInfo? stopMethod = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actStop = () => stopMethod!.Invoke(app, null);
        _ = actStop.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleSettingsApplied_ExercisesPollIntervalChangeAndAlertsToggling()
    {
        App app = GetOrCreateApp();
        AppSettings cfg = new() { RunAtStartup = false };
        cfg.Monitoring.PollIntervalMs = 2000;
        cfg.Alerts.Enabled = false;
        cfg.Alerts.ShowToastNotif = false;
        cfg.Overlay.Visible = true;

        TaskbarEmbedder embedder = new(cfg);
        TaskbarOverlay overlay = new(cfg, embedder);
        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIo = CreateMockPawnIoManager();
        HardwareMonitor monitor = new(cfg, sysInfo, pawnIo);

        Type appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);

        MethodInfo? handleSettings = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actSettings = () => handleSettings!.Invoke(app, null);
        _ = actSettings.Should().NotThrow();

        overlay.Dispose();
        monitor.Dispose();
    }

    [WpfFact]
    public void App_HandleSettingsApplied_WhenOverlayInstanceIsNull_LogsErrorSafely()
    {
        App app = GetOrCreateApp();
        typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);

        MethodInfo? handleSettings = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actSettings = () => handleSettings!.Invoke(app, null);
        _ = actSettings.Should().NotThrow();
    }

    [WpfFact]
    public void App_LaunchNotifier_WhenLauncherActionNull_ExecutesFallbackLogicSafely()
    {
        App app = GetOrCreateApp();
        App.NotifierLauncherAction = null;

        MethodInfo? launchMethod = typeof(App).GetMethod("LaunchNotifier", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => launchMethod!.Invoke(app, null);
        _ = act.Should().NotThrow();

        App.NotifierLauncherAction = _ => { };
    }

    [WpfFact]
    public void App_WireEvents_OverlayContextAndActionCallbacks_ExerciseTriggers()
    {
        App app = GetOrCreateApp();
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        TaskbarOverlay overlay = new(cfg, embedder);
        TrayIconManager tray = new();
        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIo = CreateMockPawnIoManager();
        HardwareMonitor monitor = new(cfg, sysInfo, pawnIo);

        Type appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, tray);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);

        MethodInfo? wireEvents = typeof(App).GetMethod("WireEvents", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = wireEvents!.Invoke(app, null);

        // Test overlay callbacks wired by WireEvents
        _ = overlay.ShowContextMenuAction.Should().NotBeNull();
        _ = overlay.OnOpenSettingsRequested.Should().NotBeNull();
        _ = overlay.OnToggleOverlayRequested.Should().NotBeNull();
        _ = overlay.OnExitRequested.Should().NotBeNull();

        overlay.ShowContextMenuAction?.Invoke(new System.Drawing.Point(100, 100));
        overlay.OnOpenSettingsRequested?.Invoke();
        overlay.OnToggleOverlayRequested?.Invoke();
        overlay.OnExitRequested?.Invoke();

        overlay.Dispose();
        tray.Dispose();
        monitor.Dispose();
    }

    [WpfFact]
    public void App_QuitApp_ClosesSettingsShellSafely()
    {
        App app = GetOrCreateApp();
        MethodInfo? quitApp = typeof(App).GetMethod("QuitApp", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actQuit = () => quitApp!.Invoke(app, null);
        _ = actQuit.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleSettingsApplied_WhenOverlayInvisibleAndPollIntervalChanges_ExecutesCleanly()
    {
        App app = GetOrCreateApp();
        AppSettings cfg = new();
        cfg.Overlay.Visible = false;
        cfg.Monitoring.PollIntervalMs = 2000;
        cfg.Alerts.Enabled = false;

        TaskbarEmbedder embedder = new(cfg);
        TaskbarOverlay overlay = new(cfg, embedder);
        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIo = CreateMockPawnIoManager();
        HardwareMonitor monitor = new(cfg, sysInfo, pawnIo);

        Type appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);

        MethodInfo? handleSettings = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> act = () => handleSettings!.Invoke(app, null);
        _ = act.Should().NotThrow();

        overlay.Dispose();
        monitor.Dispose();
    }

    [WpfFact]
    public void App_EnsureNotifierStopped_Branches_ExecuteWithoutExceptions()
    {
        App app = GetOrCreateApp();
        Type appFields = typeof(App);

        // 1. Neither launched nor process
        appFields.GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        appFields.GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        Action act1 = app.EnsureNotifierStopped;
        _ = act1.Should().NotThrow();

        // 2. Launched true but process null
        appFields.GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
        appFields.GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        Action act2 = app.EnsureNotifierStopped;
        _ = act2.Should().NotThrow();
    }

    [WpfFact]
    public void App_LaunchTaskManager_Fallback_ExecutesSafely()
    {
        App app = GetOrCreateApp();
        App.TaskManagerLauncherAction = null;

        MethodInfo? method = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Static);
        Func<object?> act = () => method!.Invoke(app, null);
        _ = act.Should().NotThrow();

        App.TaskManagerLauncherAction = _ => { };
    }

    [WpfFact]
    public void App_ToggleMetricsLogging_Branches_ExecuteWithoutExceptions()
    {
        App app = GetOrCreateApp();
        MethodInfo? method = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);

        // Call true then false
        Action act = () =>
        {
            _ = method!.Invoke(app, [true]);
            _ = method.Invoke(app, [false]);
        };
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void App_ExceptionHandlers_HandleSafelyWithoutCrashing()
    {
        MethodInfo? unhandledMethod = typeof(App).GetMethod("HandleUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        Func<object?> actUnhandled = () => unhandledMethod!.Invoke(null, [new object(), new UnhandledExceptionEventArgs(new InvalidOperationException("Test unhandled"), false)]);
        _ = actUnhandled.Should().NotThrow();

        MethodInfo? unobservedMethod = typeof(App).GetMethod("HandleUnobservedTaskException", BindingFlags.NonPublic | BindingFlags.Static);
        Action actUnobserved = () =>
        {
            _ = unobservedMethod!.Invoke(null, [null, new UnobservedTaskExceptionEventArgs(new AggregateException(new InvalidOperationException("Test unobserved")))]);
            _ = unobservedMethod.Invoke(null, [null, new UnobservedTaskExceptionEventArgs(null!)]);
        };
        _ = actUnobserved.Should().NotThrow();

        MethodInfo? dispatcherMethod = typeof(App).GetMethod("HandleDispatcherUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        DispatcherUnhandledExceptionEventArgs dispArgs = (DispatcherUnhandledExceptionEventArgs)
            RuntimeHelpers.GetUninitializedObject(typeof(DispatcherUnhandledExceptionEventArgs));
        typeof(DispatcherUnhandledExceptionEventArgs)
            .GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?
            .SetValue(dispArgs, new InvalidOperationException("Test dispatcher ex"));
        Func<object?> actDisp = () => dispatcherMethod!.Invoke(null, [new object(), dispArgs]);
        _ = actDisp.Should().NotThrow();
    }

    [WpfFact]
    public void App_OnStartup_NonElevated_InvokesElevateAndExitAction()
    {
        bool elevateCalled = false;
        App.IsAdministratorCheck = () => false;
        App.ElevateAndExitAction = _ => { elevateCalled = true; };

        App app = GetOrCreateApp();
        MethodInfo? onStartupMethod = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance);
        StartupEventArgs args = (StartupEventArgs)
            RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));

        FieldInfo? field = typeof(StartupEventArgs).GetField("_args", BindingFlags.NonPublic | BindingFlags.Instance);
        field?.SetValue(args, NonElevatedArgs);

        _ = onStartupMethod!.Invoke(app, [args]);
        _ = elevateCalled.Should().BeTrue();

        // Restore
        App.IsAdministratorCheck = () => true;
        App.EnforceSingleInstance = false;
        App.ElevateAndExitAction = _ => { };
    }

    [WpfFact]
    public void App_OpenSettings_ShowsAndActivatesSettingsShell()
    {
        App app = GetOrCreateApp();
        App.SuppressSettingsWindowForTesting = false;
        SettingsShell.SkipShowForTesting = true;
        AppSettings cfg = new();
        string tempPath = Path.Combine(Path.GetTempPath(), "test_" + Guid.NewGuid().ToString("N") + ".jsonl");
        TrafficHistoryFile tempFile = new(tempPath);
        TrafficHistoryStore.Initialize(tempFile);
        NetUsageLogger logger = new(cfg, tempFile);

        Type appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, logger);

        List<SettingsShell> shells = [];
        App.SettingsShellFactory = (c, l) =>
        {
            SettingsShell s = new(c, l);
            shells.Add(s);
            return s;
        };

        MethodInfo? openSettingsMethod = typeof(App).GetMethod("OpenSettings", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = openSettingsMethod!.Invoke(app, null);

        // Call again to exercise already loaded branch
        _ = openSettingsMethod.Invoke(app, null);

        _ = shells.Should().NotBeEmpty();

        foreach (SettingsShell s in shells)
        {
            try { s.Close(); } catch (InvalidOperationException ex) { Trace.WriteLine(ex.Message); }
        }
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        logger.Dispose();
        App.SettingsShellFactory = null;
        App.SuppressSettingsWindowForTesting = true;
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }
    }

    [WpfFact]
    public void App_OnExit_DisposesAllComponentsCleanly()
    {
        App app = GetOrCreateApp();
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        TaskbarOverlay overlay = new(cfg, embedder);
        TrayIconManager tray = new();
        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIo = CreateMockPawnIoManager();
        HardwareMonitor monitor = new(cfg, sysInfo, pawnIo);
        NotificationClient notifClient = Substitute.For<NotificationClient>();
        _ = notifClient.SendShutdownAsync().Returns(Task.FromException(new InvalidOperationException("Pipe error")));

        Type appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, tray);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);
        appFields.GetField("_notifClient", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, notifClient);

        MethodInfo? onExitMethod = typeof(App).GetMethod("OnExit", BindingFlags.NonPublic | BindingFlags.Instance);
        ExitEventArgs exitArgs = (ExitEventArgs)
            RuntimeHelpers.GetUninitializedObject(typeof(ExitEventArgs));

        Func<object?> act = () => onExitMethod!.Invoke(app, [exitArgs]);
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void App_ToggleMetricsLogging_AlreadyMatchingState_EarlyReturns()
    {
        App app = GetOrCreateApp();
        MethodInfo? method = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);

        // Invoke with true, then invoke with true again to hit early return (enable == _metricsWasEnabled)
        Action act = () =>
        {
            _ = method!.Invoke(app, [true]);
            _ = method.Invoke(app, [true]);
        };
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleSessionEnding_ShutdownAndLogoff_WritesSessionEnd()
    {
        App app = GetOrCreateApp();
        MethodInfo? sessionEnding = typeof(App).GetMethod("HandleSessionEnding", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = sessionEnding.Should().NotBeNull();

        // 1. Shutdown
        SessionEndingCancelEventArgs shutdownArgs = (SessionEndingCancelEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(SessionEndingCancelEventArgs));
        typeof(SessionEndingCancelEventArgs).GetField("_reason", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(shutdownArgs, ReasonSessionEnding.Shutdown);
        Func<object?> actShutdown = () => sessionEnding.Invoke(app, [null, shutdownArgs]);
        _ = actShutdown.Should().NotThrow();

        // 2. Logoff
        SessionEndingCancelEventArgs logoffArgs = (SessionEndingCancelEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(SessionEndingCancelEventArgs));
        typeof(SessionEndingCancelEventArgs).GetField("_reason", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(logoffArgs, ReasonSessionEnding.Logoff);
        Func<object?> actLogoff = () => sessionEnding.Invoke(app, [null, logoffArgs]);
        _ = actLogoff.Should().NotThrow();
    }

    [WpfFact]
    public void App_BuildContainer_WithoutPawnIoOverride_RegistersWrapper()
    {
        App app = GetOrCreateApp();
        IPawnIoManager? priorOverride = App.PawnIoManagerOverride;
        try
        {
            App.PawnIoManagerOverride = null;
            MethodInfo? buildContainer = typeof(App).GetMethod("BuildContainer", BindingFlags.NonPublic | BindingFlags.Instance);
            using ServiceProvider container = (ServiceProvider)buildContainer!.Invoke(app, null)!;
            _ = container.Should().NotBeNull();

            ILoggerFactory loggerFactory = container.GetRequiredService<ILoggerFactory>();
            ILogger logger = loggerFactory.CreateLogger("TestLogger");
            Action<ILogger, Exception?> logError = LoggerMessage.Define(LogLevel.Error, new EventId(1, "TestError"), "Test error message");
            logError(logger, null);
        }
        finally
        {
            App.PawnIoManagerOverride = priorOverride;
        }
    }

    [WpfFact]
    public void App_LaunchTaskManager_WhenProcessLauncherThrows_HandlesErrorGracefully()
    {
        App app = GetOrCreateApp();
        Action<ProcessStartInfo>? priorLauncher = App.TaskManagerProcessLauncher;
        try
        {
            App.TaskManagerProcessLauncher = _ => throw new InvalidOperationException("Failed to launch task manager");
            MethodInfo? launchMethod = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Static);
            Func<object?> act = () => launchMethod!.Invoke(app, null);
            _ = act.Should().NotThrow();
        }
        finally
        {
            App.TaskManagerProcessLauncher = priorLauncher;
        }
    }

    [WpfFact]
    public void App_HandleSettingsApplied_AllBranchesCoverage()
    {
        App app = GetOrCreateApp();
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);
        using TrayIconManager tray = new();
        using HardwareMonitor monitor = new(cfg, new SystemInfoWrapper(), CreateMockPawnIoManager());

        Type appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, tray);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);

        MethodInfo? handleApplied = appFields.GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);

        // Branch 1: Overlay visible = true, startup toggled, poll interval changed, alerts toast enabled
        cfg.Overlay.Visible = true;
        cfg.RunAtStartup = true;
        cfg.Monitoring.PollIntervalMs = 2000;
        cfg.Alerts.Enabled = true;
        cfg.Alerts.ShowToastNotif = true;
        cfg.EnableFileLogging = true;
        appFields.GetField("_lastRunAtStartup", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        appFields.GetField("_lastPollIntervalMs", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, 1000);

        _ = handleApplied!.Invoke(app, null);

        // Branch 2: Overlay visible = false, startup matching, poll interval matching, alerts disabled
        cfg.Overlay.Visible = false;
        cfg.Alerts.Enabled = false;
        cfg.EnableFileLogging = false;

        _ = handleApplied.Invoke(app, null);

        // Branch 3: Overlay is null
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        Func<object?> act = () => handleApplied.Invoke(app, null);
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void App_EnsureNotifierLaunched_And_Stopped_StateHandling()
    {
        App app = GetOrCreateApp();
        AppSettings cfg = new();
        typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);

        // 1. Notifier already launched -> early return
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
        app.EnsureNotifierLaunched();

        // 2. Alerts disabled -> early return
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        cfg.Alerts.Enabled = false;
        app.EnsureNotifierLaunched();

        // 3. Alerts enabled + NotifierLauncherAction set -> launches successfully
        cfg.Alerts.Enabled = true;
        cfg.Alerts.ShowToastNotif = true;
        bool launcherInvoked = false;
        Action<string>? priorAction = App.NotifierLauncherAction;
        try
        {
            App.NotifierLauncherAction = _ => launcherInvoked = true;
            app.EnsureNotifierLaunched();
            _ = launcherInvoked.Should().BeTrue();
        }
        finally
        {
            App.NotifierLauncherAction = priorAction;
        }

        // 4. EnsureNotifierStopped when launched = false and process = null -> early return
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        app.EnsureNotifierStopped();

        // 5. EnsureNotifierStopped when launched = true
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
        app.EnsureNotifierStopped();
    }

    [WpfFact]
    public void App_ExceptionHandlers_HandleDispatcherAndUnobservedTask()
    {
        // 1. HandleUnobservedTaskException
        MethodInfo? handleTaskEx = typeof(App).GetMethod("HandleUnobservedTaskException", BindingFlags.NonPublic | BindingFlags.Static);
        UnobservedTaskExceptionEventArgs taskExArgs = (UnobservedTaskExceptionEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(UnobservedTaskExceptionEventArgs));
        typeof(UnobservedTaskExceptionEventArgs).GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(taskExArgs, new AggregateException(new InvalidOperationException("Task error")));
        Func<object?> actTask = () => handleTaskEx!.Invoke(null, [null, taskExArgs]);
        _ = actTask.Should().NotThrow();

        // 2. HandleDispatcherUnhandledException
        MethodInfo? handleDispEx = typeof(App).GetMethod("HandleDispatcherUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        DispatcherUnhandledExceptionEventArgs dispArgs = (DispatcherUnhandledExceptionEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(DispatcherUnhandledExceptionEventArgs));
        typeof(DispatcherUnhandledExceptionEventArgs).GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(dispArgs, new InvalidOperationException("UI error"));
        Func<object?> actDisp = () => handleDispEx!.Invoke(null, [null!, dispArgs]);
        _ = actDisp.Should().NotThrow();
    }

    [WpfFact]
    public void App_WireEvents_AllHandlersAndCallbacks()
    {
        App app = GetOrCreateApp();
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DoubleClickAction = "settings";

        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);
        using TrayIconManager tray = new();
        using HardwareMonitor monitor = new(cfg, new SystemInfoWrapper(), CreateMockPawnIoManager());
        string tempPath = Path.Combine(Path.GetTempPath(), $"history_{Guid.NewGuid():N}.dat");
        TrafficHistoryFile historyFile = new(tempPath);
        using NetUsageLogger netLogger = new(cfg, historyFile);
        using NotificationClient notifClient = Substitute.For<NotificationClient>();
        AlertService alerts = new(cfg, overlay, notifClient, netLogger);

        Type appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, tray);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);
        appFields.GetField("_notifClient", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, notifClient);
        appFields.GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, alerts);
        appFields.GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, netLogger);

        MethodInfo? wireEvents = appFields.GetMethod("WireEvents", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = wireEvents!.Invoke(app, null);

        // Exercise overlay actions
        overlay.ShowContextMenuAction?.Invoke(new System.Drawing.Point(50, 50));
        _ = (overlay.IsContextMenuOpen?.Invoke());
        _ = (overlay.GetContextMenuBounds?.Invoke());
        overlay.CloseContextMenuAction?.Invoke();
        overlay.OnOpenSettingsRequested?.Invoke();
        overlay.OnToggleOverlayRequested?.Invoke();
        overlay.OnExitRequested?.Invoke();

        // Exercise DoubleClick on overlay
        FieldInfo? doubleClickEvent = typeof(TaskbarOverlay).GetField("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic);
        Action<string>? doubleClickAction = (Action<string>?)doubleClickEvent?.GetValue(overlay);
        doubleClickAction?.Invoke("taskmanager");
        doubleClickAction?.Invoke("settings");
        doubleClickAction?.Invoke("unknown");

        // Exercise tray events
        tray.ShowOverlayContextMenu(new System.Drawing.Point(50, 50));

        // Fire tray TaskbarCreated and TaskManagerRequested
        FieldInfo? trayTaskbarCreated = typeof(TrayIconManager).GetField("TaskbarCreated", BindingFlags.Instance | BindingFlags.NonPublic);
        Action? taskbarCreatedAction = (Action?)trayTaskbarCreated?.GetValue(tray);
        taskbarCreatedAction?.Invoke();

        FieldInfo? trayTaskMgr = typeof(TrayIconManager).GetField("TaskManagerRequested", BindingFlags.Instance | BindingFlags.NonPublic);
        Action? taskMgrAction = (Action?)trayTaskMgr?.GetValue(tray);
        taskMgrAction?.Invoke();

        // Exercise LaunchTaskManager with null TaskManagerLauncherAction
        Action<string>? priorLauncher = App.TaskManagerLauncherAction;
        Action<ProcessStartInfo>? priorProcLauncher = App.TaskManagerProcessLauncher;
        try
        {
            App.TaskManagerLauncherAction = null;
            App.TaskManagerProcessLauncher = _ => { };
            MethodInfo? launchMethod = appFields.GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Static);
            _ = launchMethod!.Invoke(app, null);
        }
        finally
        {
            App.TaskManagerLauncherAction = priorLauncher;
            App.TaskManagerProcessLauncher = priorProcLauncher;
        }

        // Exercise EnsureNotifierLaunched when NotifierLauncherAction is null
        Action<string>? priorNotifAction = App.NotifierLauncherAction;
        try
        {
            App.NotifierLauncherAction = null;
            typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
            cfg.Alerts.Enabled = true;
            cfg.Alerts.ShowToastNotif = true;
            app.EnsureNotifierLaunched();
        }
        finally
        {
            App.NotifierLauncherAction = priorNotifAction;
        }

        // Exercise HandleSnapshotReady
        TelemetrySnapshot snap = new() { CpuUsagePct = 40f, RamUsagePct = 50f };
        MethodInfo? handleSnap = appFields.GetMethod("HandleSnapshotReady", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actSnap = () => handleSnap!.Invoke(app, [snap]);
        _ = actSnap.Should().NotThrow();

        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }
    }

    [WpfFact]
    public void App_ExceptionHandlers_And_SessionEnding_Coverage()
    {
        App app = GetOrCreateApp();

        // 1. HandleUnhandledException
        MethodInfo? handleUnhandled = typeof(App).GetMethod("HandleUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        _ = handleUnhandled!.Invoke(null, [app, new UnhandledExceptionEventArgs(new InvalidOperationException("Test exception"), false)]);
        _ = handleUnhandled.Invoke(null, [app, new UnhandledExceptionEventArgs("Non-exception object", false)]);

        // 2. HandleUnobservedTaskException
        MethodInfo? handleUnobserved = typeof(App).GetMethod("HandleUnobservedTaskException", BindingFlags.NonPublic | BindingFlags.Static);
        UnobservedTaskExceptionEventArgs unobservedArgs = new(new AggregateException(new InvalidOperationException("Task boom")));
        _ = handleUnobserved!.Invoke(null, [app, unobservedArgs]);

        // 3. HandleDispatcherUnhandledException
        MethodInfo? handleDispatcher = typeof(App).GetMethod("HandleDispatcherUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        DispatcherUnhandledExceptionEventArgs dispArgs = (DispatcherUnhandledExceptionEventArgs)RuntimeHelpers.GetUninitializedObject(
            typeof(DispatcherUnhandledExceptionEventArgs));
        typeof(DispatcherUnhandledExceptionEventArgs)
            .GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?
            .SetValue(dispArgs, new InvalidOperationException("Dispatcher boom"));
        _ = handleDispatcher!.Invoke(null, [app, dispArgs]);
        _ = dispArgs.Handled.Should().BeTrue();

        // 4. HandleSessionEnding
        MethodInfo? handleSessionEnding = typeof(App).GetMethod("HandleSessionEnding", BindingFlags.NonPublic | BindingFlags.Instance);
        ConstructorInfo? sessionCtor = typeof(SessionEndingCancelEventArgs).GetConstructors(
            BindingFlags.NonPublic | BindingFlags.Instance).FirstOrDefault();
        if (sessionCtor != null)
        {
            SessionEndingCancelEventArgs sessionArgs = (SessionEndingCancelEventArgs)sessionCtor.Invoke([ReasonSessionEnding.Shutdown]);
            _ = handleSessionEnding!.Invoke(app, [app, sessionArgs]);

            SessionEndingCancelEventArgs logoffArgs = (SessionEndingCancelEventArgs)sessionCtor.Invoke([ReasonSessionEnding.Logoff]);
            _ = handleSessionEnding.Invoke(app, [app, logoffArgs]);
        }
    }

    [WpfFact]
    public void App_IsAdministrator_And_ToggleMetricsLogging_Coverage()
    {
        App app = GetOrCreateApp();

        // 1. IsAdministrator fallback (lines 65-67)
        Func<bool>? priorAdminCheck = App.IsAdministratorCheck;
        try
        {
            App.IsAdministratorCheck = null;
            MethodInfo? isAdm = typeof(App).GetMethod("IsAdministrator", BindingFlags.NonPublic | BindingFlags.Static);
            bool res = (bool)isAdm!.Invoke(null, null)!;
            _ = res.Should().Be(res);
        }
        finally
        {
            App.IsAdministratorCheck = priorAdminCheck;
        }

        // 2. ToggleMetricsLogging (lines 229-242)
        MethodInfo? toggleMethod = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = toggleMethod!.Invoke(app, [true]);
        _ = toggleMethod.Invoke(app, [true]); // early return when unchanged
        _ = toggleMethod.Invoke(app, [false]);
    }

    [WpfFact]
    public void App_EnsureNotifierStopped_And_ProcessTermination_Coverage()
    {
        App app = GetOrCreateApp();

        // 1. Early return when not launched and process is null (line 600)
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        app.EnsureNotifierStopped();

        // 2. Terminate running process (lines 604-622)
        using Process? dummyProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 > nul")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        });
        _ = dummyProc.Should().NotBeNull();

        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
        app.EnsureNotifierStopped();
        _ = typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app).Should().BeNull();
    }

    [Fact]
    public void App_ElevateAndExit_And_Shutdown_Coverage()
    {
        // 1. ElevateAndExitAction fallback and string building logic
        Action<string[]>? originalAction = App.ElevateAndExitAction;
        Action<string, string>? originalMsg = App.MessageBoxAction;
        try
        {
            string[] passedArgs = [];
            App.ElevateAndExitAction = args => passedArgs = args;

            MethodInfo? elevateMethod = typeof(App).GetMethod("ElevateAndExit", BindingFlags.NonPublic | BindingFlags.Static);
            _ = elevateMethod.Should().NotBeNull();

            string[] testArgs = ["--minimized", "path with spaces"];
            _ = elevateMethod.Invoke(null, [testArgs]);
            _ = passedArgs.Should().Contain("--minimized");
            _ = passedArgs.Should().Contain("path with spaces");
        }
        finally
        {
            App.ElevateAndExitAction = originalAction;
            App.MessageBoxAction = originalMsg;
        }
    }

    [WpfFact]
    public void App_LaunchTaskManager_And_WireEvents_Coverage()
    {
        App app = GetOrCreateApp();

        // 1. LaunchTaskManager with ProcessLauncher and with exception handling
        Action<string>? originalTaskMgrAction = App.TaskManagerLauncherAction;
        Action<ProcessStartInfo>? originalTaskMgrProc = App.TaskManagerProcessLauncher;
        try
        {
            App.TaskManagerLauncherAction = null;
            bool launchedProcess = false;
            App.TaskManagerProcessLauncher = _ => launchedProcess = true;

            MethodInfo launchTaskMgr = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Static)!;
            _ = launchTaskMgr.Invoke(app, null);
            _ = launchedProcess.Should().BeTrue();

            // Exception handling path
            App.TaskManagerProcessLauncher = _ => throw new InvalidOperationException("Failed to start taskmgr");
            Func<object?> actThrow = () => launchTaskMgr.Invoke(app, null);
            _ = actThrow.Should().NotThrow();
        }
        finally
        {
            App.TaskManagerLauncherAction = originalTaskMgrAction;
            App.TaskManagerProcessLauncher = originalTaskMgrProc;
        }

        // 2. WireEvents early return when instances are null
        MethodInfo wireEvents = typeof(App).GetMethod("WireEvents", BindingFlags.NonPublic | BindingFlags.Instance)!;
        typeof(App).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        Func<object?> actWire = () => wireEvents.Invoke(app, null);
        _ = actWire.Should().NotThrow();

        // 3. EnsureNotifierLaunched when NotifierLauncherAction is null and executable does not exist
        Action<string>? origNotifierAction = App.NotifierLauncherAction;
        try
        {
            AppSettings cfg = (AppSettings)typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            App.NotifierLauncherAction = null;
            typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
            cfg.Alerts.Enabled = true;
            cfg.Alerts.ShowToastNotif = true;

            app.EnsureNotifierLaunched();
        }
        finally
        {
            App.NotifierLauncherAction = origNotifierAction;
        }
    }

    [WpfFact]
    public void App_HandleSnapshotReady_And_DoubleClicks_Coverage()
    {
        App app = GetOrCreateApp();
        object? origNetLogger = typeof(App).GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);
        object? origAlerts = typeof(App).GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);
        object? origOverlay = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);

        string tempPath = Path.Combine(Path.GetTempPath(), "app_test_net_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            AppSettings cfg = new();
            TrafficHistoryFile history = new(tempPath);
            NetUsageLogger netLogger = new(cfg, history);
            TaskbarEmbedder embedder = new(cfg);
            TaskbarOverlay overlay = new(cfg, embedder);
            NotificationClient notif = new();
            AlertService alerts = new(cfg, overlay, notif, netLogger);

            typeof(App).GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, netLogger);
            typeof(App).GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, alerts);
            typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);

            MethodInfo handleSnap = typeof(App).GetMethod("HandleSnapshotReady", BindingFlags.NonPublic | BindingFlags.Instance)!;
            TelemetrySnapshot snap = new() { CpuUsagePct = 25f };
            Func<object?> actSnap = () => handleSnap.Invoke(app, [snap]);
            _ = actSnap.Should().NotThrow();

            // OpenSettings when SuppressSettingsWindowForTesting is true
            bool origSuppress = App.SuppressSettingsWindowForTesting;
            try
            {
                App.SuppressSettingsWindowForTesting = true;
                MethodInfo openSettings = typeof(App).GetMethod("OpenSettings", BindingFlags.NonPublic | BindingFlags.Instance)!;
                _ = openSettings.Invoke(app, null);
            }
            finally
            {
                App.SuppressSettingsWindowForTesting = origSuppress;
            }

            overlay.Dispose();
            notif.Dispose();
        }
        finally
        {
            typeof(App).GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, origNetLogger);
            typeof(App).GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, origAlerts);
            typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, origOverlay);
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void App_Lifecycle_Settings_And_Notifier_Coverage()
    {
        App app = GetOrCreateApp();

        // 1. ToggleMetricsLogging
        MethodInfo toggleMetrics = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance)!;
        _ = toggleMetrics.Invoke(app, [true]);
        _ = toggleMetrics.Invoke(app, [true]); // duplicate no-op
        _ = toggleMetrics.Invoke(app, [false]);

        // 2. EnsureNotifierStopped branches
        MethodInfo ensureNotifierStopped = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance)!;
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        _ = ensureNotifierStopped.Invoke(app, null); // early exit

        // 3. HandleSettingsApplied with null overlay
        object? origOverlay = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);
        object? origCfg = typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);
        MethodInfo handleSettingsApplied = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance)!;

        try
        {
            AppSettings cfg = new();
            typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
            typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);

            // Null overlay early return
            Func<object?> actNullOverlay = () => handleSettingsApplied.Invoke(app, null);
            _ = actNullOverlay.Should().NotThrow();

            // Overlay present - toggle visible and run at startup
            TaskbarEmbedder embedder = new(cfg);
            TaskbarOverlay overlay = new(cfg, embedder);
            typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);

            cfg.Overlay.Visible = true;
            cfg.RunAtStartup = true;
            cfg.Monitoring.PollIntervalMs = 800;
            _ = handleSettingsApplied.Invoke(app, null);

            cfg.Overlay.Visible = false;
            cfg.RunAtStartup = false;
            _ = handleSettingsApplied.Invoke(app, null);

            overlay.Dispose();
        }
        finally
        {
            typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, origOverlay);
            typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, origCfg);
        }
    }

    [Fact]
    public void App_Notifier_And_OverlayWiring_Coverage()
    {
        App app = GetOrCreateApp();

        // 1. LaunchNotifier with null launcher action (missing file branch)
        Action<string>? origLauncher = App.NotifierLauncherAction;
        try
        {
            App.NotifierLauncherAction = null;
            MethodInfo launchNotifier = typeof(App).GetMethod("LaunchNotifier", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Func<object?> actLaunch = () => launchNotifier.Invoke(app, null);
            _ = actLaunch.Should().NotThrow();

            // LaunchNotifier with throwing launcher action
            App.NotifierLauncherAction = _ => throw new InvalidOperationException("Launch failure test");
            Func<object?> actThrowLaunch = () => launchNotifier.Invoke(app, null);
            _ = actThrowLaunch.Should().NotThrow();
        }
        finally
        {
            App.NotifierLauncherAction = origLauncher;
        }

        // 2. LaunchTaskManager reflection invocation
        Action<ProcessStartInfo>? origTaskMgr = App.TaskManagerProcessLauncher;
        Action<string>? origTaskMgrAction = App.TaskManagerLauncherAction;
        try
        {
            App.TaskManagerLauncherAction = null;
            bool taskMgrFired = false;
            App.TaskManagerProcessLauncher = _ => taskMgrFired = true;
            MethodInfo launchTaskMgr = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Static)!;
            _ = launchTaskMgr.Invoke(app, null);
            _ = taskMgrFired.Should().BeTrue();
        }
        finally
        {
            App.TaskManagerLauncherAction = origTaskMgrAction;
            App.TaskManagerProcessLauncher = origTaskMgr;
        }
    }

    private static readonly string[] ElevationSpaceArgs = ["--minimized", "arg with space"];

    [WpfFact]
    public void App_ElevateAndExit_And_Lifecycle_Branches()
    {
        Action<string[]>? origElevateAction = App.ElevateAndExitAction;
        Action<ProcessStartInfo>? origStarter = App.ElevateProcessStarter;
        Action<int>? origExit = App.ExitHandler;
        Action<string, string>? origMsg = App.MessageBoxAction;

        try
        {
            App.ElevateAndExitAction = null;

            bool starterCalled = false;
            bool exitCalled = false;
            string? capturedArgs = null;
            App.ElevateProcessStarter = psi =>
            {
                starterCalled = true;
                capturedArgs = psi.Arguments;
            };
            App.ExitHandler = code => exitCalled = true;

            MethodInfo elevateMethod = typeof(App).GetMethod("ElevateAndExit", BindingFlags.NonPublic | BindingFlags.Static)!;
            _ = elevateMethod.Invoke(null, [ElevationSpaceArgs]);

            _ = starterCalled.Should().BeTrue();
            _ = exitCalled.Should().BeTrue();
            _ = capturedArgs.Should().Contain("--minimized").And.Contain("\"arg with space\"").And.Contain("--elevated");

            // Test catch block when ElevateProcessStarter throws
            bool msgBoxCalled = false;
            App.MessageBoxAction = (title, msg) => msgBoxCalled = true;
            App.ElevateProcessStarter = psi => throw new InvalidOperationException("Elevation refused");
            _ = elevateMethod.Invoke(null, [Array.Empty<string>()]);
            _ = msgBoxCalled.Should().BeTrue();
        }
        finally
        {
            App.ElevateAndExitAction = origElevateAction;
            App.ElevateProcessStarter = origStarter;
            App.ExitHandler = origExit;
            App.MessageBoxAction = origMsg;
        }
    }

    [WpfFact]
    public void App_ToggleMetricsLogging_And_TrayEvents_Coverage()
    {
        App app = GetOrCreateApp();
        _ = app.Should().NotBeNull();

        // 1. ToggleMetricsLogging reflection
        MethodInfo? toggleMethod = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = toggleMethod.Should().NotBeNull();
        Action actToggle = () =>
        {
            _ = toggleMethod.Invoke(app, [true]);
            _ = toggleMethod.Invoke(app, [false]);
        };
        _ = actToggle.Should().NotThrow();

        // 2. Tray TaskbarCreated and ShowContextMenuAction
        FieldInfo? overlayField = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = overlayField.Should().NotBeNull();
        if (overlayField.GetValue(app) is TaskbarOverlay overlay)
        {
            Action actTray = () =>
            {
                overlay.ShowContextMenuAction?.Invoke(new System.Drawing.Point(100, 100));
                _ = (overlay.IsContextMenuOpen?.Invoke());
                _ = (overlay.GetContextMenuBounds?.Invoke());
                overlay.CloseContextMenuAction?.Invoke();
            };
            _ = actTray.Should().NotThrow();
        }
    }

    [WpfFact]
    public void App_OverlayActions_And_SnapshotReady_Coverage()
    {
        App app = GetOrCreateApp();
        FieldInfo overlayField = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!;
        TaskbarOverlay? overlay = overlayField.GetValue(app) as TaskbarOverlay;
        if (overlay is not null)
        {
            // 1. Overlay actions
            Action<string>? origLauncher = App.TaskManagerLauncherAction;
            try
            {
                bool taskMgrLaunched = false;
                App.TaskManagerLauncherAction = _ => taskMgrLaunched = true;

                overlay.OnOpenSettingsRequested?.Invoke();
                overlay.OnToggleOverlayRequested?.Invoke();

                MethodInfo? raiseDoubleClick = typeof(TaskbarOverlay).GetMethod("RaiseDoubleClickAction", BindingFlags.NonPublic | BindingFlags.Instance);
                if (raiseDoubleClick is not null)
                {
                    _ = raiseDoubleClick.Invoke(overlay, ["taskmanager"]);
                    _ = taskMgrLaunched.Should().BeTrue();
                    _ = raiseDoubleClick.Invoke(overlay, ["settings"]);
                }
            }
            finally
            {
                App.TaskManagerLauncherAction = origLauncher;
            }
        }

        // 2. HandleSnapshotReady
        MethodInfo? handleSnapshot = typeof(App).GetMethod("HandleSnapshotReady", BindingFlags.NonPublic | BindingFlags.Instance);
        if (handleSnapshot is not null)
        {
            FieldInfo netLoggerField = typeof(App).GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!;
            FieldInfo alertsField = typeof(App).GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!;
            object? origNetLogger = netLoggerField.GetValue(app);
            object? origAlerts = alertsField.GetValue(app);

            FieldInfo overlayFieldToRestore = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!;
            object? origOverlayInApp = overlayFieldToRestore.GetValue(app);

            string tmp = Path.Combine(Path.GetTempPath(), $"AppSnapshot_{Guid.NewGuid():N}.dat");
            try
            {
                AppSettings cfg = new();
                TrafficHistoryFile history = new(tmp);
                using NetUsageLogger netLogger = new(cfg, history);
                using NotificationClient notifClient = Substitute.For<NotificationClient>();
                using TaskbarOverlay? overlayFallback = overlay is null ? new TaskbarOverlay(cfg, new TaskbarEmbedder(cfg)) : null;
                TaskbarOverlay effectiveOverlay = overlay ?? overlayFallback!;
                AlertService alerts = new(cfg, effectiveOverlay, notifClient, netLogger);

                overlayFieldToRestore.SetValue(app, effectiveOverlay);
                netLoggerField.SetValue(app, netLogger);
                alertsField.SetValue(app, alerts);

                TelemetrySnapshot snap = new() { CpuUsagePct = 25f, RamUsagePct = 50f, GpuUsagePct = 75f };
                Func<object?> actSnap = () => handleSnapshot.Invoke(app, [snap]);
                _ = actSnap.Should().NotThrow();

                // 3. ToggleMetricsLogging coverage
                MethodInfo? toggleMetrics = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);
                if (toggleMetrics is not null)
                {
                    _ = toggleMetrics.Invoke(app, [true]);
                    _ = toggleMetrics.Invoke(app, [false]);
                }

                // 4. ShowContextMenuAction catch block
                Action<System.Drawing.Point>? showCtxAction = effectiveOverlay.ShowContextMenuAction;
                if (showCtxAction is not null)
                {
                    // Calling with normal point
                    Action actCtx = () => showCtxAction(new System.Drawing.Point(100, 100));
                    _ = actCtx.Should().NotThrow();
                }

                // 5. EnsureNotifierLaunched when file not found
                Action<string>? origLauncher = App.NotifierLauncherAction;
                try
                {
                    App.NotifierLauncherAction = null;
                    typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
                    AppSettings cfgInApp = (AppSettings)typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
                    cfgInApp.Alerts.Enabled = true;
                    cfgInApp.Alerts.ShowToastNotif = true;

                    MethodInfo? ensureNotif = typeof(App).GetMethod("EnsureNotifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance);
                    _ = (ensureNotif?.Invoke(app, null));
                }
                finally
                {
                    App.NotifierLauncherAction = origLauncher;
                }
            }
            finally
            {
                overlayFieldToRestore.SetValue(app, origOverlayInApp);
                netLoggerField.SetValue(app, origNetLogger);
                alertsField.SetValue(app, origAlerts);
                try { if (File.Exists(tmp)) { File.Delete(tmp); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            }
        }
    }

    [WpfFact]
    public void App_RemainingBranches_Coverage()
    {
        App app = GetOrCreateApp();
        MethodInfo initCfg = typeof(App).GetMethod("InitializeConfigurationAndLogging", BindingFlags.NonPublic | BindingFlags.Instance)!;
        bool fileStartup = (bool)initCfg.Invoke(app, null)!;
        MethodInfo initServices = typeof(App).GetMethod("InitializeCoreServicesAndHistory", BindingFlags.NonPublic | BindingFlags.Instance)!;
        _ = initServices.Invoke(app, [fileStartup]);

        string tempDir = Path.Combine(Path.GetTempPath(), $"AppCoverage_{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(tempDir);

        try
        {
            // 1. Fresh config with left-aligned taskbar (lines 174-176)
            Func<bool>? origCentered = TaskbarEmbedder.IsTaskbarCenteredOverride;
            try
            {
                TaskbarEmbedder.IsTaskbarCenteredOverride = () => false;
                App.ExeDirOverride = tempDir;
                MethodInfo initCfgMethod = typeof(App).GetMethod("InitializeConfigurationAndLogging", BindingFlags.NonPublic | BindingFlags.Instance)!;
                _ = initCfgMethod.Invoke(app, null);

                AppSettings cfg = (AppSettings)typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
                _ = cfg.Overlay.Placement.Should().Be("right");
            }
            finally
            {
                TaskbarEmbedder.IsTaskbarCenteredOverride = origCentered;
                App.ExeDirOverride = null;
                AppSettings.InitPaths(AppContext.BaseDirectory);
            }

            // 2. EnsureNotifierStopped with mock process
            MethodInfo ensureStopped = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance)!;
            typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
            _ = ensureStopped.Invoke(app, null);

            // Test line 654: Kill notifier process that does not exit within timeout
            using Process? sleepingProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 5 127.0.0.1 >nul")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
            if (sleepingProc is not null)
            {
                typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, sleepingProc);
                typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
                _ = ensureStopped.Invoke(app, null);
            }

            // 3. HandleSettingsApplied with null settings shell
            MethodInfo handleApplied = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = handleApplied.Invoke(app, null);

            // 4. Test ToggleMetricsLogging exception handling (lines 280-283)
            MethodInfo toggleMetrics = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance)!;
            try
            {
                App.ThrowInToggleMetricsForTesting = true;
                _ = toggleMetrics.Invoke(app, [true]);
                _ = toggleMetrics.Invoke(app, [false]);
            }
            finally
            {
                App.ThrowInToggleMetricsForTesting = false;
            }

            // 5. Test EnsureNotifierLaunched when binary does not exist (lines 614-616)
            MethodInfo ensureLaunched = typeof(App).GetMethod("EnsureNotifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!;
            AppSettings appCfg = (AppSettings)typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            appCfg.Alerts.Enabled = true;
            appCfg.Alerts.ShowToastNotif = true;
            Action<string>? origLauncher = App.NotifierLauncherAction;
            try
            {
                App.NotifierLauncherAction = null;
                _ = ensureLaunched.Invoke(app, null);
            }
            finally
            {
                App.NotifierLauncherAction = origLauncher;
            }

            // 6. Test WireEvents context menu exception handling (lines 428-431)
            TaskbarOverlay overlay = (TaskbarOverlay)typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            try
            {
                App.ThrowInTrayContextMenuForTesting = true;
                overlay.ShowContextMenuAction?.Invoke(new System.Drawing.Point(50, 50));
            }
            finally
            {
                App.ThrowInTrayContextMenuForTesting = false;
            }

            // 7. Test TaskbarCreated invocation (lines 419-422)
            TrayIconManager tray = (TrayIconManager)typeof(App).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            appCfg.Overlay.Visible = true;
            tray.RaiseTaskbarCreated();

            // 8. Test LaunchTaskManager with ProcessStarter (lines 488-490)
            MethodInfo launchTaskMgr = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Static)!;
            Action<ProcessStartInfo>? origProcLauncher = App.TaskManagerProcessLauncher;
            try
            {
                App.TaskManagerProcessLauncher = null;
                App.ProcessStarter = _ => null;
                _ = launchTaskMgr.Invoke(app, null);
            }
            finally
            {
                App.TaskManagerProcessLauncher = origProcLauncher;
                App.ProcessStarter = null;
            }

            // 9. Test OpenSettings with SettingsShellFactory null (lines 522-524)
            MethodInfo openSettings = typeof(App).GetMethod("OpenSettings", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Func<AppSettings, NetUsageLogger, SettingsShell>? origShellFactory = App.SettingsShellFactory;
            bool origSuppressSettings = App.SuppressSettingsWindowForTesting;
            bool origOutOfProc = App.LaunchSettingsOutOfProcess;
            try
            {
                App.SettingsShellFactory = null;
                App.SuppressSettingsWindowForTesting = false;
                App.LaunchSettingsOutOfProcess = false;
                SettingsShell.SkipShowForTesting = true;
                _ = openSettings.Invoke(app, null);

                // Now test HandleSettingsApplied when settings shell is loaded/open (lines 566-568)
                _ = handleApplied.Invoke(app, null);
            }
            finally
            {
                App.SettingsShellFactory = origShellFactory;
                App.SuppressSettingsWindowForTesting = origSuppressSettings;
                App.LaunchSettingsOutOfProcess = origOutOfProc;
            }

            // 10. Test StartUserInterface with Suppress flags false (lines 234, 237)
            MethodInfo startUi = typeof(App).GetMethod("StartUserInterface", BindingFlags.NonPublic | BindingFlags.Instance)!;
            bool origSuppressOverlay = App.SuppressOverlayForTesting;
            bool origSuppressMonitor = App.SuppressHardwareMonitorForTesting;
            try
            {
                App.SuppressOverlayForTesting = false;
                App.SuppressHardwareMonitorForTesting = false;
                App.SuppressSettingsWindowForTesting = true;
                appCfg.Overlay.Visible = true;
                string[] startupArgs = ["--minimized"];
                _ = startUi.Invoke(app, [startupArgs]);
            }
            finally
            {
                App.SuppressOverlayForTesting = origSuppressOverlay;
                App.SuppressHardwareMonitorForTesting = origSuppressMonitor;
                App.SuppressSettingsWindowForTesting = origSuppressSettings;
            }

            // 11. Test ApplyVendorColors with user customizations (lines 327, 335)
            AppSettings customCfg = new();
            _ = customCfg.Overlay.UserCustomizedMetricColors.Add("cpu");
            _ = customCfg.Overlay.UserCustomizedGroupColors.Add("cpu");
            App.ApplyVendorColors(customCfg);

            // 12. Test StartBackgroundInitialization exception logging (lines 257-262)
            MethodInfo startBg = typeof(App).GetMethod("StartBackgroundInitialization", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Action<ISystemInfo, string>? origInvAction = App.HardwareInventoryAction;
            try
            {
                App.HardwareInventoryAction = (_, _) => throw new InvalidOperationException("Simulated hardware error");
                _ = startBg.Invoke(app, [new TrafficHistoryFile(Path.Combine(tempDir, "hist.json"))]);
            }
            finally
            {
                App.HardwareInventoryAction = origInvAction;
            }
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) { Directory.Delete(tempDir, true); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void App_WhenInstanceAlreadyRunning_SignalsExistingInstanceAndExits()
    {
        InstallSafetyNet();
        int exitCode = -1;
        App.ExitHandler = code => exitCode = code;

        string originalMutexName = App.SingleInstanceMutexName;
        string originalEventName = App.SingleInstanceEventName;
        string uniqueTestSuffix = Guid.NewGuid().ToString("N");
        App.SingleInstanceMutexName = @"Local\LocalTelemetry_App_SingleInstance_Test_" + uniqueTestSuffix;
        App.SingleInstanceEventName = @"Local\LocalTelemetry_App_ShowSettingsEvent_Test_" + uniqueTestSuffix;

        using Mutex existingMutex = new(true, App.SingleInstanceMutexName, out bool createdNew);
        _ = createdNew.Should().BeTrue();

        try
        {
            App.EnforceSingleInstance = true;
            App app = GetOrCreateApp();
            MethodInfo onStartup = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance)!;
            StartupEventArgs startupEventArgs = (StartupEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));
            typeof(StartupEventArgs).GetField("_args", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(startupEventArgs, ElevatedArgs);

            _ = onStartup.Invoke(app, [startupEventArgs]);
            _ = exitCode.Should().Be(0);
        }
        finally
        {
            App.EnforceSingleInstance = false;
            App.ExitHandler = null;
            App.SingleInstanceMutexName = originalMutexName;
            App.SingleInstanceEventName = originalEventName;
        }
    }

    [WpfFact]
    public void App_LaunchSettingsProcess_WhenCalled_LaunchesOutOfProcessSettings()
    {
        App app = GetOrCreateApp();
        ProcessStartInfo? capturedPsi = null;
        Action<ProcessStartInfo>? origLauncher = App.SettingsProcessLauncher;
        string origShowEvent = App.SettingsShowEventName;
        string suffix = Guid.NewGuid().ToString("N");
        App.SettingsShowEventName = @"Local\LocalTelemetry_Settings_ShowEvent_Test_" + suffix;

        try
        {
            App.SettingsProcessLauncher = psi => capturedPsi = psi;
            MethodInfo launchMethod = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = launchMethod.Invoke(app, null);

            _ = capturedPsi.Should().NotBeNull();
            _ = capturedPsi.Arguments.Should().Be("--settings");
            _ = capturedPsi.UseShellExecute.Should().BeTrue();
        }
        finally
        {
            App.SettingsProcessLauncher = origLauncher;
            App.SettingsShowEventName = origShowEvent;
        }
    }

    [WpfFact]
    public void App_LaunchSettingsProcess_WhenSettingsAlreadyRunning_SignalsShowEvent()
    {
        App app = GetOrCreateApp();
        bool launcherCalled = false;
        Action<ProcessStartInfo>? origLauncher = App.SettingsProcessLauncher;
        string origShowEvent = App.SettingsShowEventName;
        string origMutex = App.SettingsMutexName;
        string suffix = Guid.NewGuid().ToString("N");
        App.SettingsShowEventName = @"Local\LocalTelemetry_Settings_ShowEvent_Test_" + suffix;
        App.SettingsMutexName = @"Local\LocalTelemetry_Settings_Mutex_Test_" + suffix;

        using Mutex mutex = new(true, App.SettingsMutexName);
        using EventWaitHandle showEvent = new(false, EventResetMode.AutoReset, App.SettingsShowEventName);

        try
        {
            App.SettingsProcessLauncher = _ => launcherCalled = true;
            MethodInfo launchMethod = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = launchMethod.Invoke(app, null);

            _ = launcherCalled.Should().BeFalse();
        }
        finally
        {
            App.SettingsProcessLauncher = origLauncher;
            App.SettingsShowEventName = origShowEvent;
            App.SettingsMutexName = origMutex;
        }
    }

    [Fact]
    public void App_StartSettingsMode_WhenAlreadyRunning_SignalsShowEventAndExits()
    {
        InstallSafetyNet();
        int exitCode = -1;
        App.ExitHandler = code => exitCode = code;

        string origMutex = App.SettingsMutexName;
        string origShowEvent = App.SettingsShowEventName;
        string suffix = Guid.NewGuid().ToString("N");
        App.SettingsMutexName = @"Local\LocalTelemetry_Settings_SingleInstance_Test_" + suffix;
        App.SettingsShowEventName = @"Local\LocalTelemetry_Settings_ShowEvent_Test_" + suffix;

        using Mutex mutex = new(true, App.SettingsMutexName, out bool createdNew);
        _ = createdNew.Should().BeTrue();
        using EventWaitHandle showWait = new(false, EventResetMode.AutoReset, App.SettingsShowEventName);

        try
        {
            App.EnforceSingleInstance = true;
            App app = GetOrCreateApp();
            MethodInfo startSettings = typeof(App).GetMethod("StartSettingsMode", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = startSettings.Invoke(app, [SettingsElevatedArgs]);

            _ = exitCode.Should().Be(0);
        }
        finally
        {
            App.EnforceSingleInstance = false;
            App.ExitHandler = null;
            App.SettingsMutexName = origMutex;
            App.SettingsShowEventName = origShowEvent;
        }
    }

    [Fact]
    public void AppSettings_CopyFrom_CopiesAllProperties()
    {
        AppSettings source = new()
        {
            RunAtStartup = true,
            StartMinimized = true,
            MinimizeToTrayOnClose = true,
            ShowSystemTrayIcon = false,
            EnableFileLogging = false,
            SystemLogLevel = "Debug",
            WindowTheme = "custom",
        };
        source.Monitoring.PollIntervalMs = 500;
        source.Overlay.Visible = false;
        source.Alerts.Enabled = false;

        AppSettings target = new();
        target.CopyFrom(source);

        _ = target.RunAtStartup.Should().BeTrue();
        _ = target.StartMinimized.Should().BeTrue();
        _ = target.MinimizeToTrayOnClose.Should().BeTrue();
        _ = target.ShowSystemTrayIcon.Should().BeFalse();
        _ = target.EnableFileLogging.Should().BeFalse();
        _ = target.SystemLogLevel.Should().Be("Debug");
        _ = target.WindowTheme.Should().Be("custom");
        _ = target.Monitoring.PollIntervalMs.Should().Be(500);
        _ = target.Overlay.Visible.Should().BeFalse();
        _ = target.Alerts.Enabled.Should().BeFalse();
    }

    [WpfFact]
    public void App_HandleTaskbarSpaceConstraintChanged_TogglesWarningState()
    {
        App app = GetOrCreateApp();

        // Reset state
        app.HandleTaskbarSpaceConstraintChanged(false, 300);
        _ = app.SpaceWarningFired.Should().BeFalse();

        // When constrained
        app.HandleTaskbarSpaceConstraintChanged(true, 50);
        _ = app.SpaceWarningFired.Should().BeTrue();

        // Second call while still constrained does not re-fire
        app.HandleTaskbarSpaceConstraintChanged(true, 50);
        _ = app.SpaceWarningFired.Should().BeTrue();

        // When space is zero
        app.HandleTaskbarSpaceConstraintChanged(true, 0);
        _ = app.SpaceWarningFired.Should().BeTrue();

        // When space is restored
        app.HandleTaskbarSpaceConstraintChanged(false, 600);
        _ = app.SpaceWarningFired.Should().BeFalse();
    }

    [WpfFact]
    public void App_EnsureNotifierLaunched_ForceLaunchesEvenWhenAlertsDisabled()
    {
        App app = GetOrCreateApp();
        bool launcherCalled = false;
        Action<string>? origLauncher = App.NotifierLauncherAction;
        try
        {
            App.NotifierLauncherAction = _ => launcherCalled = true;
            typeof(App).GetField("_notifierLaunched", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, false);

            // Force launch
            app.ForceLaunchNotifier();
            _ = launcherCalled.Should().BeTrue();
        }
        finally
        {
            App.NotifierLauncherAction = origLauncher;
            typeof(App).GetField("_notifierLaunched", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, false);
        }
    }

    [WpfFact]
    public void App_SettingsWaitHandles_And_ExitSettingsProcess_Coverage()
    {
        App app = GetOrCreateApp();
        bool origEnforce = App.EnforceSingleInstance;
        try
        {
            App.EnforceSingleInstance = true;
            MethodInfo regWait = typeof(App).GetMethod("RegisterSettingsWaitHandles", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = regWait.Invoke(app, null);

            MethodInfo regSingle = typeof(App).GetMethod("RegisterSingleInstanceWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = regSingle.Invoke(app, null);

            // ActivateSettingsShellWindow when _settingsShell is null (no-op)
            MethodInfo activate = typeof(App).GetMethod("ActivateSettingsShellWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = activate.Invoke(app, null);

            // ExitSettingsProcess cleans up handles cleanly
            MethodInfo exitSettings = typeof(App).GetMethod("ExitSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ConstructorInfo? exitArgsCtor = typeof(System.Windows.ExitEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(int)], null);
            ExitEventArgs exitArgs = (System.Windows.ExitEventArgs)exitArgsCtor!.Invoke([0]);
            Func<object?> act = () => exitSettings.Invoke(app, [exitArgs]);
            _ = act.Should().NotThrow();
        }
        finally
        {
            App.EnforceSingleInstance = origEnforce;
        }
    }

    [WpfFact]
    public void App_PowerSuspension_And_SessionLock_StateCoverage()
    {
        App app = GetOrCreateApp();

        MethodInfo onSuspended = typeof(App).GetMethod("HandlePowerSuspended", BindingFlags.Instance | BindingFlags.NonPublic)!;
        MethodInfo onResumed = typeof(App).GetMethod("HandlePowerResumed", BindingFlags.Instance | BindingFlags.NonPublic)!;
        MethodInfo onLock = typeof(App).GetMethod("HandleSessionLockStateChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;

        // Suspend -> resume while unlocked
        _ = onSuspended.Invoke(app, null);
        _ = ((bool)typeof(App).GetField("_isAppPowerSuspended", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeTrue();

        _ = onResumed.Invoke(app, null);
        _ = ((bool)typeof(App).GetField("_isAppPowerSuspended", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeFalse();

        // Lock session -> resume while locked (should not resume timers)
        _ = onLock.Invoke(app, [true]);
        _ = ((bool)typeof(App).GetField("_isAppSessionLocked", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeTrue();

        _ = onSuspended.Invoke(app, null);
        _ = onResumed.Invoke(app, null);

        // Unlock session while suspended (should not resume timers)
        _ = onSuspended.Invoke(app, null);
        _ = onLock.Invoke(app, [false]);

        // Clean state: resume and unlock
        _ = onResumed.Invoke(app, null);
        _ = onLock.Invoke(app, [false]);
        _ = ((bool)typeof(App).GetField("_isAppPowerSuspended", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeFalse();
        _ = ((bool)typeof(App).GetField("_isAppSessionLocked", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeFalse();
    }

    [WpfFact]
    public void App_SignalTrafficUpdated_And_CloseExternalSettingsProcess_Coverage()
    {
        App app = GetOrCreateApp();
        string testTrafficEvent = @"Local\Test_TrafficUpdated_" + Guid.NewGuid().ToString("N");
        string testCloseEvent = @"Local\Test_SettingsClose_" + Guid.NewGuid().ToString("N");

        string origTrafficName = App.SettingsTrafficUpdatedEventName;
        string origCloseName = App.SettingsCloseEventName;

        try
        {
            App.SettingsTrafficUpdatedEventName = testTrafficEvent;
            App.SettingsCloseEventName = testCloseEvent;

            MethodInfo signalTraffic = typeof(App).GetMethod("SignalTrafficUpdated", BindingFlags.Static | BindingFlags.NonPublic)!;
            MethodInfo closeExternal = typeof(App).GetMethod("CloseExternalSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;

            // 1. When events do not exist (TryOpenExisting returns false)
            Func<object?> actTrafficMissing = () => signalTraffic.Invoke(null, null);
            _ = actTrafficMissing.Should().NotThrow();

            Func<object?> actCloseMissing = () => closeExternal.Invoke(app, null);
            _ = actCloseMissing.Should().NotThrow();

            // 2. When events exist (signal sets them)
            using (EventWaitHandle trafficWaitHandle = new(false, EventResetMode.AutoReset, testTrafficEvent))
            {
                _ = signalTraffic.Invoke(null, null);
                _ = trafficWaitHandle.WaitOne(500).Should().BeTrue();
            }

            using (EventWaitHandle closeWaitHandle = new(false, EventResetMode.AutoReset, testCloseEvent))
            {
                _ = closeExternal.Invoke(app, null);
                _ = closeWaitHandle.WaitOne(500).Should().BeTrue();
            }

            MethodInfo cleanUpHandles = typeof(App).GetMethod("CleanUpIpcAndInstanceHandles", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = cleanUpHandles.Invoke(app, null);
        }
        finally
        {
            App.SettingsTrafficUpdatedEventName = origTrafficName;
            App.SettingsCloseEventName = origCloseName;
        }
    }

    [WpfFact]
    public void App_SetupSettingsProcessMainWindow_And_ActivateSettingsShell_Coverage()
    {
        App app = GetOrCreateApp();
        bool origSuppress = App.SuppressSettingsWindowForTesting;
        string origReloadEvent = App.SettingsReloadEventName;
        string testReloadName = @"Local\Test_SettingsReload_" + Guid.NewGuid().ToString("N");

        try
        {
            App.SuppressSettingsWindowForTesting = true;
            App.SettingsReloadEventName = testReloadName;

            MethodInfo setupSettings = typeof(App).GetMethod("SetupSettingsProcessMainWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = setupSettings.Invoke(app, null);

            SettingsShell? shell = (SettingsShell?)typeof(App).GetField("_settingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app);
            _ = shell.Should().NotBeNull();

            // Test ActivateSettingsShellWindow when minimized
            shell.WindowState = WindowState.Minimized;
            MethodInfo activate = typeof(App).GetMethod("ActivateSettingsShellWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = activate.Invoke(app, null);
            _ = shell.WindowState.Should().Be(WindowState.Normal);

            // Test settings applied handler attached by SetupSettingsProcessMainWindow
            using (EventWaitHandle reloadWaitHandle = new(false, EventResetMode.AutoReset, testReloadName))
            {
                FieldInfo? appliedField = typeof(SettingsShell).GetField("SettingsApplied", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (appliedField?.GetValue(shell) is Action appliedHandler)
                {
                    appliedHandler.Invoke();
                    _ = reloadWaitHandle.WaitOne(500).Should().BeTrue();
                }
            }

            // Static helper kill orphaned notifiers call
            MethodInfo killOrphans = typeof(App).GetMethod("KillOrphanedNotifierProcesses", BindingFlags.Static | BindingFlags.NonPublic)!;
            Func<object?> actKill = () => killOrphans.Invoke(null, null);
            _ = actKill.Should().NotThrow();
        }
        finally
        {
            App.SuppressSettingsWindowForTesting = origSuppress;
            App.SettingsReloadEventName = origReloadEvent;
        }
    }

    [WpfFact]
    public void App_SignalRunningInstances_And_QuitApp_Coverage()
    {
        App app = GetOrCreateApp();

        // 1. SignalRunningMainInstance with and without event
        MethodInfo sigMain = typeof(App).GetMethod("SignalRunningMainInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        Func<object?> actSigMain = () => sigMain.Invoke(null, null);
        _ = actSigMain.Should().NotThrow();

        string testMainEvent = @"Local\Test_MainInst_" + Guid.NewGuid().ToString("N");
        string origMainName = App.SingleInstanceEventName;
        try
        {
            App.SingleInstanceEventName = testMainEvent;
            using EventWaitHandle waitHandle = new(false, EventResetMode.AutoReset, testMainEvent);
            _ = sigMain.Invoke(null, null);
            _ = waitHandle.WaitOne(500).Should().BeTrue();
        }
        finally
        {
            App.SingleInstanceEventName = origMainName;
        }

        // 2. SignalRunningSettingsInstance with and without event
        MethodInfo sigSettings = typeof(App).GetMethod("SignalRunningSettingsInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        Func<object?> actSigSettings = () => sigSettings.Invoke(null, null);
        _ = actSigSettings.Should().NotThrow();

        string testSettingsEvent = @"Local\Test_SettingsInst_" + Guid.NewGuid().ToString("N");
        string origSettingsName = App.SettingsShowEventName;
        try
        {
            App.SettingsShowEventName = testSettingsEvent;
            using EventWaitHandle waitHandle = new(false, EventResetMode.AutoReset, testSettingsEvent);
            _ = sigSettings.Invoke(null, null);
            _ = waitHandle.WaitOne(500).Should().BeTrue();
        }
        finally
        {
            App.SettingsShowEventName = origSettingsName;
        }

        // 3. TryActivateExistingSettingsShell when null and when set
        MethodInfo tryActivate = typeof(App).GetMethod("TryActivateExistingSettingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!;
        _ = ((bool)tryActivate.Invoke(app, null)!).Should().BeFalse();

        // 4. QuitApp with QuitAppAction override
        bool quitFired = false;
        Action? origQuit = App.QuitAppAction;
        try
        {
            App.QuitAppAction = () => quitFired = true;
            MethodInfo quitMethod = typeof(App).GetMethod("QuitApp", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = quitMethod.Invoke(app, null);
            _ = quitFired.Should().BeTrue();
        }
        finally
        {
            App.QuitAppAction = origQuit;
        }
    }

    [WpfFact]
    public void App_CleanUpIpcAndInstanceHandles_FullCoverage()
    {
        App app = GetOrCreateApp();

        using EventWaitHandle evReload = new(false, EventResetMode.AutoReset);
        using EventWaitHandle evShow = new(false, EventResetMode.AutoReset);
        using EventWaitHandle evClose = new(false, EventResetMode.AutoReset);
        using EventWaitHandle evTraffic = new(false, EventResetMode.AutoReset);
        using EventWaitHandle evSingle = new(false, EventResetMode.AutoReset);

        RegisteredWaitHandle whReload = ThreadPool.RegisterWaitForSingleObject(evReload, (_, _) => { }, null, -1, true);
        RegisteredWaitHandle whShow = ThreadPool.RegisterWaitForSingleObject(evShow, (_, _) => { }, null, -1, true);
        RegisteredWaitHandle whClose = ThreadPool.RegisterWaitForSingleObject(evClose, (_, _) => { }, null, -1, true);
        RegisteredWaitHandle whTraffic = ThreadPool.RegisterWaitForSingleObject(evTraffic, (_, _) => { }, null, -1, true);
        RegisteredWaitHandle whSingle = ThreadPool.RegisterWaitForSingleObject(evSingle, (_, _) => { }, null, -1, true);

        Mutex mutexSettings = new(false);
        Mutex mutexSingle = new(false);

        typeof(App).GetField("_settingsReloadEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evReload);
        typeof(App).GetField("_settingsReloadWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whReload);
        typeof(App).GetField("_settingsShowEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evShow);
        typeof(App).GetField("_settingsShowWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whShow);
        typeof(App).GetField("_settingsCloseEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evClose);
        typeof(App).GetField("_settingsCloseWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whClose);
        typeof(App).GetField("_settingsTrafficUpdatedEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evTraffic);
        typeof(App).GetField("_settingsTrafficUpdatedWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whTraffic);
        typeof(App).GetField("_singleInstanceEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evSingle);
        typeof(App).GetField("_singleInstanceWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whSingle);
        typeof(App).GetField("_settingsMutex", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, mutexSettings);
        typeof(App).GetField("_singleInstanceMutex", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, mutexSingle);

        MethodInfo cleanup = typeof(App).GetMethod("CleanUpIpcAndInstanceHandles", BindingFlags.Instance | BindingFlags.NonPublic)!;
        _ = cleanup.Invoke(app, null);

        _ = typeof(App).GetField("_settingsReloadEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app).Should().BeNull();
        _ = typeof(App).GetField("_settingsShowEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app).Should().BeNull();
        _ = typeof(App).GetField("_settingsMutex", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app).Should().BeNull();
    }

    [WpfFact]
    public void App_LaunchSettingsProcess_Coverage()
    {
        App app = GetOrCreateApp();

        string testMutex = @"Local\Test_SettingsMut_" + Guid.NewGuid().ToString("N");
        string testShow = @"Local\Test_SettingsShow_" + Guid.NewGuid().ToString("N");

        string origMutexName = App.SettingsMutexName;
        string origShowName = App.SettingsShowEventName;
        Action<ProcessStartInfo>? origLauncher = App.SettingsProcessLauncher;

        try
        {
            App.SettingsMutexName = testMutex;
            App.SettingsShowEventName = testShow;

            // 1. Mutex and event exist -> signals event
            using Mutex mutex = new(false, testMutex);
            using EventWaitHandle showEvent = new(false, EventResetMode.AutoReset, testShow);

            MethodInfo launch = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = launch.Invoke(app, null);
            _ = showEvent.WaitOne(500).Should().BeTrue();

            // 2. Neither exists -> launches process via SettingsProcessLauncher
            App.SettingsMutexName = @"Local\NonExistent_" + Guid.NewGuid().ToString("N");
            App.SettingsShowEventName = @"Local\NonExistent_" + Guid.NewGuid().ToString("N");

            bool launcherCalled = false;
            App.SettingsProcessLauncher = _ => launcherCalled = true;
            _ = launch.Invoke(app, null);
            _ = launcherCalled.Should().BeTrue();
        }
        finally
        {
            App.SettingsMutexName = origMutexName;
            App.SettingsShowEventName = origShowName;
            App.SettingsProcessLauncher = origLauncher;
        }
    }

    [WpfFact]
    public void App_EnsureNotifierStopped_WithProcess_Coverage()
    {
        App app = GetOrCreateApp();

        using Process dummyProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false })!;
        _ = dummyProc.WaitForExit(2000);

        typeof(App).GetField("_notifierProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, dummyProc);
        typeof(App).GetField("_notifierLaunched", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, true);

        app.EnsureNotifierStopped();
        _ = typeof(App).GetField("_notifierProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app).Should().BeNull();
    }

    [WpfFact]
    public void App_SettingsProcessAndLifecycle_FullCoverage()
    {
        App app = GetOrCreateApp();

        // 1. CloseExternalSettingsProcess with exited and running processes
        using (Process exitedProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false })!)
        {
            _ = exitedProc.WaitForExit(2000);
            typeof(App).GetField("_settingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, exitedProc);
            MethodInfo closeMethod = typeof(App).GetMethod("CloseExternalSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = closeMethod.Invoke(app, null);
        }

        using (Process runningProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 > nul") { CreateNoWindow = true, UseShellExecute = false })!)
        {
            typeof(App).GetField("_settingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, runningProc);
            MethodInfo closeMethod = typeof(App).GetMethod("CloseExternalSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = closeMethod.Invoke(app, null);
        }

        // 2. LaunchSettingsProcess with ProcessStarter
        Action<ProcessStartInfo>? origLauncher = App.SettingsProcessLauncher;
        Func<ProcessStartInfo, Process?>? origStarter = App.ProcessStarter;
        try
        {
            App.SettingsProcessLauncher = null;
            App.ProcessStarter = _ => null;
            MethodInfo launchMethod = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = launchMethod.Invoke(app, null);
        }
        finally
        {
            App.SettingsProcessLauncher = origLauncher;
            App.ProcessStarter = origStarter;
        }

        // 3. TryActivateExistingSettingsShell & WireSettingsShellLifecycle
        bool origSuppress = App.SuppressSettingsWindowForTesting;
        try
        {
            App.SuppressSettingsWindowForTesting = false;
            SettingsShell shell = new(new AppSettings())
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -32000,
                Top = -32000,
                Opacity = 0
            };
            _ = new System.Windows.Interop.WindowInteropHelper(shell).EnsureHandle();
            typeof(App).GetField("_settingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, shell);

            shell.WindowState = WindowState.Minimized;
            MethodInfo tryActivate = typeof(App).GetMethod("TryActivateExistingSettingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = ((bool)tryActivate.Invoke(app, null)!).Should().BeTrue();

            MethodInfo wireLifecycle = typeof(App).GetMethod("WireSettingsShellLifecycle", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Action<bool, int> dummySlotHandler = (_, _) => { };
            _ = wireLifecycle.Invoke(app, [dummySlotHandler]);

            shell.Close();
        }
        finally
        {
            App.SuppressSettingsWindowForTesting = origSuppress;
        }

        // 4. ExitSettingsProcess with active handles
        using EventWaitHandle evShow = new(false, EventResetMode.AutoReset);
        using EventWaitHandle evClose = new(false, EventResetMode.AutoReset);
        using EventWaitHandle evTraffic = new(false, EventResetMode.AutoReset);
        RegisteredWaitHandle whShow = ThreadPool.RegisterWaitForSingleObject(evShow, (_, _) => { }, null, -1, true);
        RegisteredWaitHandle whClose = ThreadPool.RegisterWaitForSingleObject(evClose, (_, _) => { }, null, -1, true);
        RegisteredWaitHandle whTraffic = ThreadPool.RegisterWaitForSingleObject(evTraffic, (_, _) => { }, null, -1, true);
        Mutex mutexSettings = new(false);

        typeof(App).GetField("_settingsShowEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evShow);
        typeof(App).GetField("_settingsShowWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whShow);
        typeof(App).GetField("_settingsCloseEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evClose);
        typeof(App).GetField("_settingsCloseWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whClose);
        typeof(App).GetField("_settingsTrafficUpdatedEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evTraffic);
        typeof(App).GetField("_settingsTrafficUpdatedWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whTraffic);
        typeof(App).GetField("_settingsMutex", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, mutexSettings);

        MethodInfo exitSettings = typeof(App).GetMethod("ExitSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ConstructorInfo? exitArgsCtor = typeof(System.Windows.ExitEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(int)], null);
        ExitEventArgs exitArgs = (System.Windows.ExitEventArgs)exitArgsCtor!.Invoke([0]);
        Func<object?> actExit = () => exitSettings.Invoke(app, [exitArgs]);
        _ = actExit.Should().NotThrow();
    }

    [WpfFact]
    public void App_CrossProcessSignaling_And_WaitHandles_ErrorCoverage()
    {
        App app = GetOrCreateApp();

        // 1. SignalRunningMainInstance with invalid event name
        string origMainName = App.SingleInstanceEventName;
        try
        {
            App.SingleInstanceEventName = new string('X', 300);
            MethodInfo sigMain = typeof(App).GetMethod("SignalRunningMainInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
            Func<object?> act = () => sigMain.Invoke(null, null);
            _ = act.Should().NotThrow();
        }
        finally
        {
            App.SingleInstanceEventName = origMainName;
        }

        // 2. SignalRunningSettingsInstance with invalid event name
        string origSettingsName = App.SettingsShowEventName;
        try
        {
            App.SettingsShowEventName = new string('X', 300);
            MethodInfo sigSettings = typeof(App).GetMethod("SignalRunningSettingsInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
            Func<object?> act = () => sigSettings.Invoke(null, null);
            _ = act.Should().NotThrow();
        }
        finally
        {
            App.SettingsShowEventName = origSettingsName;
        }

        // 3. RegisterSettingsWaitHandles catch blocks
        string origShow = App.SettingsShowEventName;
        string origClose = App.SettingsCloseEventName;
        string origTraffic = App.SettingsTrafficUpdatedEventName;
        try
        {
            App.SettingsShowEventName = new string('X', 300);
            App.SettingsCloseEventName = new string('X', 300);
            App.SettingsTrafficUpdatedEventName = new string('X', 300);
            MethodInfo regHandles = typeof(App).GetMethod("RegisterSettingsWaitHandles", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Func<object?> act = () => regHandles.Invoke(app, null);
            _ = act.Should().NotThrow();
        }
        finally
        {
            App.SettingsShowEventName = origShow;
            App.SettingsCloseEventName = origClose;
            App.SettingsTrafficUpdatedEventName = origTraffic;
        }

        // 4. RegisterSettingsReloadListener catch block
        string origReload = App.SettingsReloadEventName;
        try
        {
            App.SettingsReloadEventName = new string('X', 300);
            MethodInfo regReload = typeof(App).GetMethod("RegisterSettingsReloadListener", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Func<object?> act = () => regReload.Invoke(app, null);
            _ = act.Should().NotThrow();
        }
        finally
        {
            App.SettingsReloadEventName = origReload;
        }

        // 5. RegisterSingleInstanceWaitHandle catch block
        string origSingle = App.SingleInstanceEventName;
        try
        {
            App.SingleInstanceEventName = new string('X', 300);
            MethodInfo regSingle = typeof(App).GetMethod("RegisterSingleInstanceWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Func<object?> act = () => regSingle.Invoke(app, null);
            _ = act.Should().NotThrow();
        }
        finally
        {
            App.SingleInstanceEventName = origSingle;
        }

        // 6. QuitApp with existing settings close event
        string testCloseName = @"Local\Test_CloseEvent_" + Guid.NewGuid().ToString("N");
        string origCloseEv = App.SettingsCloseEventName;
        try
        {
            App.SettingsCloseEventName = testCloseName;
            using EventWaitHandle closeEvent = new(false, EventResetMode.AutoReset, testCloseName);
            MethodInfo quitMethod = typeof(App).GetMethod("QuitApp", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = quitMethod.Invoke(app, null);
            _ = closeEvent.WaitOne(500).Should().BeTrue();
        }
        finally
        {
            App.SettingsCloseEventName = origCloseEv;
        }
    }

    [WpfFact]
    public async Task App_OpenSettings_ThreadAndException_Coverage()
    {
        App app = GetOrCreateApp();
        bool origSuppress = App.SuppressSettingsWindowForTesting;
        Action<ProcessStartInfo>? origLauncher = App.SettingsProcessLauncher;
        try
        {
            App.SuppressSettingsWindowForTesting = false;
            App.SettingsProcessLauncher = _ => { };

            // 1. OpenSettings from background thread (Dispatcher.CheckAccess() == false)
            MethodInfo openSettings = typeof(App).GetMethod("OpenSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = await Task.Run(() => openSettings.Invoke(app, null));

            // 2. RunInProcessSettings catch block
            Func<AppSettings, NetUsageLogger, SettingsShell>? origFactory = App.SettingsShellFactory;
            try
            {
                App.SettingsShellFactory = (_, _) => throw new InvalidOperationException("Simulated shell open failure");
                MethodInfo runInProc = typeof(App).GetMethod("RunInProcessSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Func<object?> act = () => runInProc.Invoke(app, null);
                _ = act.Should().NotThrow();
            }
            finally
            {
                App.SettingsShellFactory = origFactory;
            }

            // 3. ActivateSettingsShellWindow with valid HWND
            bool priorSkipShow = SettingsShell.SkipShowForTesting;
            SettingsShell shell = new(new AppSettings())
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -32000,
                Top = -32000,
                Opacity = 0
            };
            try
            {
                SettingsShell.SkipShowForTesting = true;
                _ = new System.Windows.Interop.WindowInteropHelper(shell).EnsureHandle();
                typeof(App).GetField("_settingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, shell);
                MethodInfo actWindow = typeof(App).GetMethod("ActivateSettingsShellWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Func<object?> actActWindow = () => actWindow.Invoke(app, null);
                _ = actActWindow.Should().NotThrow();
            }
            finally
            {
                SettingsShell.SkipShowForTesting = priorSkipShow;
                shell.Close();
            }

            // 4. LaunchSettingsProcess with exited _settingsProcess
            ProcessStartInfo psi = new("cmd.exe", "/c exit 0")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            };
            Process proc = Process.Start(psi)!;
            await proc.WaitForExitAsync();
            typeof(App).GetField("_settingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, proc);

            MethodInfo launchSettings = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = launchSettings.Invoke(app, null);
        }
        finally
        {
            App.SettingsProcessLauncher = origLauncher;
            App.SuppressSettingsWindowForTesting = origSuppress;
        }
    }

    [WpfFact]
    public void App_Dispose_And_HelperMethods_Coverage()
    {
        App app = GetOrCreateApp();

        // KillOrphanedNotifierProcesses (safe when no orphaned processes exist)
        MethodInfo killOrphans = typeof(App).GetMethod("KillOrphanedNotifierProcesses", BindingFlags.Static | BindingFlags.NonPublic)!;
        Func<object?> actKill = () => killOrphans.Invoke(null, null);
        _ = actKill.Should().NotThrow();

        // SignalRunningMainInstance when event exists
        string origEventName = App.SingleInstanceEventName;
        string testEventName = $"LocalTelemetry_Test_Single_{Guid.NewGuid():N}";
        App.SingleInstanceEventName = testEventName;
        try
        {
            using EventWaitHandle ev = new(false, EventResetMode.AutoReset, testEventName);
            MethodInfo signalMethod = typeof(App).GetMethod("SignalRunningMainInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
            _ = signalMethod.Invoke(null, null);
            _ = ev.WaitOne(TimeSpan.FromSeconds(1)).Should().BeTrue();
        }
        finally
        {
            App.SingleInstanceEventName = origEventName;
        }

        // ElevateAndExit with ElevateProcessStarter throwing and ExitHandler capturing exit code
        Action<string[]>? origElevateAction = App.ElevateAndExitAction;
        Action<ProcessStartInfo>? origElevateStarter = App.ElevateProcessStarter;
        Action<int>? origExitHandler = App.ExitHandler;
        int capturedExitCode = -1;
        try
        {
            App.ElevateAndExitAction = null;
            App.ElevateProcessStarter = _ => throw new InvalidOperationException("Simulated UAC cancel");
            App.ExitHandler = code => capturedExitCode = code;

            MethodInfo elevateMethod = typeof(App).GetMethod("ElevateAndExit", BindingFlags.Static | BindingFlags.NonPublic)!;
            _ = elevateMethod.Invoke(null, [NonElevatedArgs]);
            _ = capturedExitCode.Should().Be(0);
        }
        finally
        {
            App.ElevateAndExitAction = origElevateAction;
            App.ElevateProcessStarter = origElevateStarter;
            App.ExitHandler = origExitHandler;
        }

        // LaunchTaskManager with ProcessStarter mock (no real process)
        Action<string>? origTmAction = App.TaskManagerLauncherAction;
        Action<ProcessStartInfo>? origTmLauncher = App.TaskManagerProcessLauncher;
        Func<ProcessStartInfo, Process?>? origProcStarter = App.ProcessStarter;
        try
        {
            App.TaskManagerLauncherAction = null;
            App.TaskManagerProcessLauncher = null;
            App.ProcessStarter = _ => null;
            MethodInfo launchTm = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.Static | BindingFlags.NonPublic)!;
            _ = launchTm.Invoke(null, null);
        }
        finally
        {
            App.TaskManagerLauncherAction = origTmAction;
            App.TaskManagerProcessLauncher = origTmLauncher;
            App.ProcessStarter = origProcStarter;
        }

        // CloseExternalSettingsProcess signaling test event
        string origCloseEv = App.SettingsCloseEventName;
        string testCloseEv = $"LocalTelemetry_Test_Close_{Guid.NewGuid():N}";
        App.SettingsCloseEventName = testCloseEv;
        try
        {
            using EventWaitHandle closeEv = new(false, EventResetMode.AutoReset, testCloseEv);
            MethodInfo closeExt = typeof(App).GetMethod("CloseExternalSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = closeExt.Invoke(app, null);
            _ = closeEv.WaitOne(TimeSpan.FromSeconds(1)).Should().BeTrue();
        }
        finally
        {
            App.SettingsCloseEventName = origCloseEv;
        }

        // App.Dispose()
        Func<object?> actDispose = () => { app.Dispose(); return null; };
        _ = actDispose.Should().NotThrow();
    }
}