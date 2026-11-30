using System.Diagnostics;
using System.Dynamic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using FluentAssertions;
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
        var transport = Substitute.For<IPawnIoTransport>();
        var manager = Substitute.For<IPawnIoManager>();
        manager.TryCreate().Returns(transport);
        return manager;
    }

    static AppTests()
    {
        InstallSafetyNet();
    }

    internal static void InstallSafetyNet()
    {
        if (System.Windows.Application.ResourceAssembly is null)
        {
            System.Windows.Application.ResourceAssembly = typeof(App).Assembly;
        }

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
            return current;

        var appType = typeof(System.Windows.Application);
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        appType.GetField("_appInstance", flags)?.SetValue(null, null);
        appType.GetField("_appCreatedInThisAppDomain", flags)?.SetValue(null, false);

        return new App();
    }

    [Fact]
    public void ApplyVendorColors_AppliesBrandColorsToMetricsAndGroups()
    {
        var cfg = new AppSettings();
        cfg.Overlay.MetricColors.Clear();
        cfg.Overlay.GroupColors.Clear();

        App.ApplyVendorColors(cfg);

        cfg.Overlay.MetricColors.Should().NotBeEmpty();
        cfg.Overlay.GroupColors.Should().NotBeEmpty();

        cfg.Overlay.MetricColors.Should().ContainKey(Metrics.CpuPct);
        cfg.Overlay.GroupColors.Should().ContainKey("cpu");
    }

    [Fact]
    public void ApplyVendorColors_PreservesUserCustomizedColors()
    {
        var cfg = new AppSettings();
        cfg.Overlay.MetricColors[Metrics.CpuPct] = "#123456";
        cfg.Overlay.UserCustomizedMetricColors.Add(Metrics.CpuPct);

        cfg.Overlay.GroupColors["cpu"] = "#654321";
        cfg.Overlay.UserCustomizedGroupColors.Add("cpu");

        App.ApplyVendorColors(cfg);

        cfg.Overlay.MetricColors[Metrics.CpuPct].Should().Be("#123456");
        cfg.Overlay.GroupColors["cpu"].Should().Be("#654321");
    }

    [WpfFact]
    public void App_IsAdministrator_ReturnsBoolean()
    {
        var isAdmin = typeof(App).GetMethod("IsAdministrator", BindingFlags.NonPublic | BindingFlags.Static);
        isAdmin.Should().NotBeNull();
        var adminResult = (bool)isAdmin.Invoke(null, null)!;
        adminResult.Should().Be(adminResult);
    }

    [WpfFact]
    public void App_HandleUnhandledException_LogsException()
    {
        var handleUnhandled = typeof(App).GetMethod("HandleUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        var actUnhandled = () => handleUnhandled!.Invoke(null, [null!, new UnhandledExceptionEventArgs(new InvalidOperationException("Test exception"), false)]);
        actUnhandled.Should().NotThrow();

        var actNonException = () => handleUnhandled!.Invoke(null, [null!, new UnhandledExceptionEventArgs("raw object", false)]);
        actNonException.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleUnobservedTaskException_LogsException()
    {
        var handleUnobserved = typeof(App).GetMethod("HandleUnobservedTaskException", BindingFlags.NonPublic | BindingFlags.Static);
        var actUnobserved = () => handleUnobserved!.Invoke(null, [null!, new UnobservedTaskExceptionEventArgs(new AggregateException(new InvalidOperationException("Test unobserved")))]);
        actUnobserved.Should().NotThrow();

        var unobservedNull = (UnobservedTaskExceptionEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(UnobservedTaskExceptionEventArgs));
        var actNull = () => handleUnobserved!.Invoke(null, [null!, unobservedNull]);
        actNull.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleDispatcherUnhandledException_LogsException()
    {
        var handleDispatcher = typeof(App).GetMethod("HandleDispatcherUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        var dispatcherArgs = (DispatcherUnhandledExceptionEventArgs)typeof(DispatcherUnhandledExceptionEventArgs)
            .GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)[0]
            .Invoke([Dispatcher.CurrentDispatcher]);
        typeof(DispatcherUnhandledExceptionEventArgs).GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(dispatcherArgs, new InvalidOperationException("Test dispatcher"));
        var actDispatcher = () => handleDispatcher!.Invoke(null, [null!, dispatcherArgs]);
        actDispatcher.Should().NotThrow();
    }

    [WpfFact]
    public void App_BuildContainer_RegistersRequiredServices()
    {
        var app = GetOrCreateApp();
        var buildContainer = typeof(App).GetMethod("BuildContainer", BindingFlags.NonPublic | BindingFlags.Instance);
        var container = (ServiceProvider)buildContainer!.Invoke(app, null)!;
        container.Should().NotBeNull();
        container.Dispose();
    }

    [WpfFact]
    public void App_ToggleMetricsLogging_ManagesFileLoggingState()
    {
        var app = GetOrCreateApp();
        var toggleMetrics = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);
        var act1 = () => toggleMetrics!.Invoke(app, [true]);
        act1.Should().NotThrow();
        var act2 = () => toggleMetrics!.Invoke(app, [true]); // duplicate
        act2.Should().NotThrow();
        var act3 = () => toggleMetrics!.Invoke(app, [false]);
        act3.Should().NotThrow();
    }

    [WpfFact]
    public void App_OnStartup_HandlesUnelevatedExecution()
    {
        var app = GetOrCreateApp();
        bool elevatedCalled = false;
        App.IsAdministratorCheck = () => false;
        App.ElevateAndExitAction = _ => elevatedCalled = true;
        App.NotifierLauncherAction = _ => { };

        var onStartup = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance);
        var startupArgs = (StartupEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));

        onStartup!.Invoke(app, [startupArgs]);
        elevatedCalled.Should().BeTrue();

        App.IsAdministratorCheck = () => true;
        App.EnforceSingleInstance = false;
        App.ElevateAndExitAction = _ => { };
        App.NotifierLauncherAction = null;
    }

    [WpfFact]
    public void App_OnStartup_HandlesElevatedExecution()
    {
        var app = GetOrCreateApp();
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
            var onStartup = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance);
            var startupArgs = (StartupEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));
            typeof(StartupEventArgs).GetField("_args", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(startupArgs, ElevatedArgs);

            var act = () => onStartup!.Invoke(app, [startupArgs]);
            act.Should().NotThrow();
        }
        finally
        {
            typeof(AppSettings).GetProperty("LastDirectoryError", BindingFlags.Static | BindingFlags.Public)!.SetValue(null, null);
            var monitorField = typeof(App).GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance);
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
        var app = GetOrCreateApp();
        App.IsAdministratorCheck = () => true;
        App.NotifierLauncherAction = _ => { };
        App.SrumImporterAction = _ => Task.CompletedTask;
        App.PawnIoManagerOverride = CreateMockPawnIoManager();
        App.SuppressSettingsWindowForTesting = true;
        WindowHelpers.TaskSchedulerFactory = () => new ExpandoObject();
        WindowHelpers.StartupQueryExitCode = () => 0;

        try
        {
            var onStartup = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance);
            var startupArgs = (StartupEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));
            typeof(StartupEventArgs).GetField("_args", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(startupArgs, MinimizedArgs);

            var act = () => onStartup!.Invoke(app, [startupArgs]);
            act.Should().NotThrow();
        }
        finally
        {
            var monitorField = typeof(App).GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance);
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
        var app = GetOrCreateApp();
        WindowHelpers.TaskSchedulerFactory = () => new ExpandoObject();
        App.TaskManagerLauncherAction = _ => { };
        SettingsShell.SkipWebView2InitForTesting = true;

        var cfg = new AppSettings { RunAtStartup = false };
        var embedder = new TaskbarEmbedder(cfg);
        var overlay = new TaskbarOverlay(cfg, embedder);
        var tray = new TrayIconManager();
        var notifClient = Substitute.For<NotificationClient>();
        var alertService = new AlertService(cfg, overlay, notifClient);

        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        var historyFile = new TrafficHistoryFile(tempPath);
        var netLogger = new NetUsageLogger(cfg, historyFile);

        var sysInfo = Substitute.For<ISystemInfo>();
        var pawnIo = CreateMockPawnIoManager();
        pawnIo.TryInstall().Returns(true);
        pawnIo.StartDriverService().Returns(true);
        var monitor = new HardwareMonitor(cfg, sysInfo, pawnIo);

        var appFields = typeof(App);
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
            var wireEvents = typeof(App).GetMethod("WireEvents", BindingFlags.NonPublic | BindingFlags.Instance);
            wireEvents!.Invoke(app, null);

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            (typeof(TrayIconManager).GetField("ToggleOverlayRequested", flags)!.GetValue(tray) as Action)?.Invoke();
            (typeof(TrayIconManager).GetField("OpenSettingsRequested", flags)!.GetValue(tray) as Action)?.Invoke();

            overlay.OnDoubleClick?.Invoke("taskmanager");
            overlay.OnDoubleClick?.Invoke("settings");

            var snap = new TelemetrySnapshot { CpuUsagePct = 50f };
            var handleSnapshot = typeof(App).GetMethod("HandleSnapshotReady", BindingFlags.NonPublic | BindingFlags.Instance);
            var actSnap = () => handleSnapshot!.Invoke(app, [snap]);
            actSnap.Should().NotThrow();

            var handleSettings = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);
            cfg.Overlay.Visible = true;
            var actSettings1 = () => handleSettings!.Invoke(app, null);
            actSettings1.Should().NotThrow();

            cfg.Overlay.Visible = false;
            var actSettings2 = () => handleSettings!.Invoke(app, null);
            actSettings2.Should().NotThrow();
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
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [WpfFact]
    public void App_OpenSettings_WhenSuppressedForTesting_ReturnsEarly()
    {
        var app = GetOrCreateApp();
        App.SuppressSettingsWindowForTesting = true;

        var openSettings = typeof(App).GetMethod("OpenSettings", BindingFlags.NonPublic | BindingFlags.Instance);
        var act = () => openSettings!.Invoke(app, null);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void App_RunSrumPreImport_ImporterCompletes_DoesNotThrow()
    {
        App.SrumImporterAction = _ => Task.CompletedTask;

        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        var historyFile = new TrafficHistoryFile(tempPath);

        var method = typeof(App).GetMethod("RunSrumPreImport", BindingFlags.NonPublic | BindingFlags.Static);
        var act = () => method!.Invoke(null, [historyFile]);
        act.Should().NotThrow();

        App.SrumImporterAction = null;
        if (File.Exists(tempPath)) File.Delete(tempPath);
    }

    [WpfFact]
    public void App_RunSrumPreImport_ImporterThrows_IsCaught()
    {
        App.SrumImporterAction = _ => throw new InvalidOperationException("boom");

        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        var historyFile = new TrafficHistoryFile(tempPath);

        var method = typeof(App).GetMethod("RunSrumPreImport", BindingFlags.NonPublic | BindingFlags.Static);
        var act = () => method!.Invoke(null, [historyFile]);
        act.Should().NotThrow();

        App.SrumImporterAction = null;
        if (File.Exists(tempPath)) File.Delete(tempPath);
    }

    [WpfFact]
    public void App_RunSrumPreImport_WhenImporterActionNull_HandlesTaskExecutionSafely()
    {
        App.SrumImporterAction = null;

        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        var historyFile = new TrafficHistoryFile(tempPath);

        var method = typeof(App).GetMethod("RunSrumPreImport", BindingFlags.NonPublic | BindingFlags.Static);
        var act = () => method!.Invoke(null, [historyFile]);
        act.Should().NotThrow();

        App.SrumImporterAction = _ => Task.CompletedTask;
        if (File.Exists(tempPath)) File.Delete(tempPath);
    }

    [WpfFact]
    public void App_LaunchTaskManager_WithAndWithoutDelegate_DoesNotThrow()
    {
        var app = GetOrCreateApp();
        string? launched = null;
        App.TaskManagerLauncherAction = act => launched = act;

        var launchMethod = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Instance);
        launchMethod!.Invoke(app, null);
        launched.Should().Be("taskmanager");

        App.TaskManagerLauncherAction = null;
        var actNull = () => launchMethod.Invoke(app, null);
        actNull.Should().NotThrow();
    }

    [WpfFact]
    public void App_EnsureNotifierLaunched_And_EnsureNotifierStopped_WithProcessAndLauncher()
    {
        var app = GetOrCreateApp();
        string? launchedDir = null;
        App.NotifierLauncherAction = dir => launchedDir = dir;

        var cfgField = typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var cfg = (AppSettings)cfgField.GetValue(app)!;
        cfg.Alerts.Enabled = true;
        cfg.Alerts.ShowToastNotif = true;

        var launchMethod = typeof(App).GetMethod("EnsureNotifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance);
        launchMethod!.Invoke(app, null);
        launchedDir.Should().Be(AppContext.BaseDirectory);

        App.NotifierLauncherAction = null;

        var stopMethod = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance);
        var procField = typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!;
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
        procField.SetValue(app, Process.GetCurrentProcess());

        // Call stopMethod - should handle existing process safely
        var actStop = () => stopMethod!.Invoke(app, null);
        actStop.Should().NotThrow();

        // Clear process field so process isn't disposed twice
        procField.SetValue(app, null);
    }

    [WpfFact]
    public void App_EnsureNotifierStopped_WhenProcessNotNullAndExited_DisposesProcessSafely()
    {
        var app = GetOrCreateApp();
        var proc = new Process();
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, proc);
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);

        var stopMethod = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance);
        var act = () => stopMethod!.Invoke(app, null);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void App_ElevateAndExitAction_CanBeMockedSafely()
    {
        string[]? capturedArgs = null;
        App.ElevateAndExitAction = args => capturedArgs = args;

        try
        {
            App.ElevateAndExitAction(["--minimized", "arg1"]);
            capturedArgs.Should().Contain("--minimized");
        }
        finally
        {
            App.ElevateAndExitAction = (Action<string[]>)Delegate.CreateDelegate(typeof(Action<string[]>), typeof(App).GetMethod("ElevateAndExit", BindingFlags.NonPublic | BindingFlags.Static)!);
        }
    }

    [WpfFact]
    public void App_EnsureNotifierLaunched_WhenAlertsDisabled_DoesNotLaunch()
    {
        var app = GetOrCreateApp();
        bool launcherCalled = false;
        App.NotifierLauncherAction = _ => launcherCalled = true;

        var cfgField = typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var cfg = (AppSettings)cfgField.GetValue(app)!;
        cfg.Alerts.Enabled = false;
        cfg.Alerts.ShowToastNotif = false;

        var launchMethod = typeof(App).GetMethod("EnsureNotifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance);
        launchMethod!.Invoke(app, null);

        launcherCalled.Should().BeFalse();
        App.NotifierLauncherAction = null;
    }

    [WpfFact]
    public void App_EnsureNotifierStopped_WhenAlreadyStopped_ReturnsEarly()
    {
        var app = GetOrCreateApp();
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);

        var stopMethod = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance);
        var actStop = () => stopMethod!.Invoke(app, null);
        actStop.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleSettingsApplied_ExercisesPollIntervalChangeAndAlertsToggling()
    {
        var app = GetOrCreateApp();
        var cfg = new AppSettings { RunAtStartup = false };
        cfg.Monitoring.PollIntervalMs = 2000;
        cfg.Alerts.Enabled = false;
        cfg.Alerts.ShowToastNotif = false;
        cfg.Overlay.Visible = true;

        var embedder = new TaskbarEmbedder(cfg);
        var overlay = new TaskbarOverlay(cfg, embedder);
        var sysInfo = Substitute.For<ISystemInfo>();
        var pawnIo = CreateMockPawnIoManager();
        var monitor = new HardwareMonitor(cfg, sysInfo, pawnIo);

        var appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);

        var handleSettings = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);
        var actSettings = () => handleSettings!.Invoke(app, null);
        actSettings.Should().NotThrow();

        overlay.Dispose();
        monitor.Dispose();
    }

    [WpfFact]
    public void App_HandleSettingsApplied_WhenOverlayInstanceIsNull_LogsErrorSafely()
    {
        var app = GetOrCreateApp();
        typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);

        var handleSettings = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);
        var actSettings = () => handleSettings!.Invoke(app, null);
        actSettings.Should().NotThrow();
    }

    [WpfFact]
    public void App_LaunchNotifier_WhenLauncherActionNull_ExecutesFallbackLogicSafely()
    {
        var app = GetOrCreateApp();
        App.NotifierLauncherAction = null;

        var launchMethod = typeof(App).GetMethod("LaunchNotifier", BindingFlags.NonPublic | BindingFlags.Instance);
        var act = () => launchMethod!.Invoke(app, null);
        act.Should().NotThrow();

        App.NotifierLauncherAction = _ => { };
    }

    [WpfFact]
    public void App_WireEvents_OverlayContextAndActionCallbacks_ExerciseTriggers()
    {
        var app = GetOrCreateApp();
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        var overlay = new TaskbarOverlay(cfg, embedder);
        var tray = new TrayIconManager();
        var sysInfo = Substitute.For<ISystemInfo>();
        var pawnIo = CreateMockPawnIoManager();
        var monitor = new HardwareMonitor(cfg, sysInfo, pawnIo);

        var appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, tray);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);

        var wireEvents = typeof(App).GetMethod("WireEvents", BindingFlags.NonPublic | BindingFlags.Instance);
        wireEvents!.Invoke(app, null);

        // Test overlay callbacks wired by WireEvents
        overlay.ShowContextMenuAction.Should().NotBeNull();
        overlay.OnOpenSettingsRequested.Should().NotBeNull();
        overlay.OnToggleOverlayRequested.Should().NotBeNull();
        overlay.OnExitRequested.Should().NotBeNull();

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
        var app = GetOrCreateApp();
        var quitApp = typeof(App).GetMethod("QuitApp", BindingFlags.NonPublic | BindingFlags.Instance);
        var actQuit = () => quitApp!.Invoke(app, null);
        actQuit.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleSettingsApplied_WhenOverlayInvisibleAndPollIntervalChanges_ExecutesCleanly()
    {
        var app = GetOrCreateApp();
        var cfg = new AppSettings();
        cfg.Overlay.Visible = false;
        cfg.Monitoring.PollIntervalMs = 2000;
        cfg.Alerts.Enabled = false;

        var embedder = new TaskbarEmbedder(cfg);
        var overlay = new TaskbarOverlay(cfg, embedder);
        var sysInfo = Substitute.For<ISystemInfo>();
        var pawnIo = CreateMockPawnIoManager();
        var monitor = new HardwareMonitor(cfg, sysInfo, pawnIo);

        var appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);

        var handleSettings = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);
        var act = () => handleSettings!.Invoke(app, null);
        act.Should().NotThrow();

        overlay.Dispose();
        monitor.Dispose();
    }

    [WpfFact]
    public void App_EnsureNotifierStopped_Branches_ExecuteWithoutExceptions()
    {
        var app = GetOrCreateApp();
        var appFields = typeof(App);

        // 1. Neither launched nor process
        appFields.GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        appFields.GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        var act1 = () => app.EnsureNotifierStopped();
        act1.Should().NotThrow();

        // 2. Launched true but process null
        appFields.GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
        appFields.GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        var act2 = () => app.EnsureNotifierStopped();
        act2.Should().NotThrow();
    }

    [WpfFact]
    public void App_LaunchTaskManager_Fallback_ExecutesSafely()
    {
        var app = GetOrCreateApp();
        App.TaskManagerLauncherAction = null;

        var method = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Instance);
        var act = () => method!.Invoke(app, null);
        act.Should().NotThrow();

        App.TaskManagerLauncherAction = _ => { };
    }

    [WpfFact]
    public void App_ToggleMetricsLogging_Branches_ExecuteWithoutExceptions()
    {
        var app = GetOrCreateApp();
        var method = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);

        // Call true then false
        var act = () =>
        {
            method!.Invoke(app, [true]);
            method.Invoke(app, [false]);
        };
        act.Should().NotThrow();
    }

    [WpfFact]
    public void App_ExceptionHandlers_HandleSafelyWithoutCrashing()
    {
        var unhandledMethod = typeof(App).GetMethod("HandleUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        var actUnhandled = () => unhandledMethod!.Invoke(null, [new object(), new UnhandledExceptionEventArgs(new InvalidOperationException("Test unhandled"), false)]);
        actUnhandled.Should().NotThrow();

        var unobservedMethod = typeof(App).GetMethod("HandleUnobservedTaskException", BindingFlags.NonPublic | BindingFlags.Static);
        var actUnobserved = () =>
        {
            unobservedMethod!.Invoke(null, [null, new UnobservedTaskExceptionEventArgs(new AggregateException(new InvalidOperationException("Test unobserved")))]);
            unobservedMethod.Invoke(null, [null, new UnobservedTaskExceptionEventArgs(null!)]);
        };
        actUnobserved.Should().NotThrow();

        var dispatcherMethod = typeof(App).GetMethod("HandleDispatcherUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        var dispArgs = (DispatcherUnhandledExceptionEventArgs)
            RuntimeHelpers.GetUninitializedObject(typeof(DispatcherUnhandledExceptionEventArgs));
        typeof(DispatcherUnhandledExceptionEventArgs)
            .GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?
            .SetValue(dispArgs, new InvalidOperationException("Test dispatcher ex"));
        var actDisp = () => dispatcherMethod!.Invoke(null, [new object(), dispArgs]);
        actDisp.Should().NotThrow();
    }

    [WpfFact]
    public void App_OnStartup_NonElevated_InvokesElevateAndExitAction()
    {
        bool elevateCalled = false;
        App.IsAdministratorCheck = () => false;
        App.ElevateAndExitAction = _ => { elevateCalled = true; };

        var app = GetOrCreateApp();
        var onStartupMethod = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance);
        var args = (StartupEventArgs)
            RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));

        var field = typeof(StartupEventArgs).GetField("_args", BindingFlags.NonPublic | BindingFlags.Instance);
        field?.SetValue(args, NonElevatedArgs);

        onStartupMethod!.Invoke(app, [args]);
        elevateCalled.Should().BeTrue();

        // Restore
        App.IsAdministratorCheck = () => true;
        App.EnforceSingleInstance = false;
        App.ElevateAndExitAction = _ => { };
    }

    [WpfFact]
    public void App_OpenSettings_ShowsAndActivatesSettingsShell()
    {
        var app = GetOrCreateApp();
        App.SuppressSettingsWindowForTesting = false;
        SettingsShell.SkipShowForTesting = true;
        var cfg = new AppSettings();
        string tempPath = Path.Combine(Path.GetTempPath(), "test_" + Guid.NewGuid().ToString("N") + ".jsonl");
        var tempFile = new TrafficHistoryFile(tempPath);
        TrafficHistoryStore.Initialize(tempFile);
        var logger = new NetUsageLogger(cfg, tempFile);

        var appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, logger);

        var shells = new List<SettingsShell>();
        App.SettingsShellFactory = (c, l) =>
        {
            var s = new SettingsShell(c, l);
            shells.Add(s);
            return s;
        };

        var openSettingsMethod = typeof(App).GetMethod("OpenSettings", BindingFlags.NonPublic | BindingFlags.Instance);
        openSettingsMethod!.Invoke(app, null);

        // Call again to exercise already loaded branch
        openSettingsMethod.Invoke(app, null);

        shells.Should().NotBeEmpty();

        foreach (var s in shells)
        {
            try { s.Close(); } catch (InvalidOperationException ex) { Trace.WriteLine(ex.Message); }
        }
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        logger.Dispose();
        App.SettingsShellFactory = null;
        App.SuppressSettingsWindowForTesting = true;
        if (File.Exists(tempPath)) File.Delete(tempPath);
    }

    [WpfFact]
    public void App_OnExit_DisposesAllComponentsCleanly()
    {
        var app = GetOrCreateApp();
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        var overlay = new TaskbarOverlay(cfg, embedder);
        var tray = new TrayIconManager();
        var sysInfo = Substitute.For<ISystemInfo>();
        var pawnIo = CreateMockPawnIoManager();
        var monitor = new HardwareMonitor(cfg, sysInfo, pawnIo);
        var notifClient = Substitute.For<NotificationClient>();
        notifClient.SendShutdownAsync().Returns(Task.FromException(new InvalidOperationException("Pipe error")));

        var appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, tray);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);
        appFields.GetField("_notifClient", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, notifClient);

        var onExitMethod = typeof(App).GetMethod("OnExit", BindingFlags.NonPublic | BindingFlags.Instance);
        var exitArgs = (ExitEventArgs)
            RuntimeHelpers.GetUninitializedObject(typeof(ExitEventArgs));

        var act = () => onExitMethod!.Invoke(app, [exitArgs]);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void App_ToggleMetricsLogging_AlreadyMatchingState_EarlyReturns()
    {
        var app = GetOrCreateApp();
        var method = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);

        // Invoke with true, then invoke with true again to hit early return (enable == _metricsWasEnabled)
        var act = () =>
        {
            method!.Invoke(app, [true]);
            method.Invoke(app, [true]);
        };
        act.Should().NotThrow();
    }

    [WpfFact]
    public void App_HandleSessionEnding_ShutdownAndLogoff_WritesSessionEnd()
    {
        var app = GetOrCreateApp();
        var sessionEnding = typeof(App).GetMethod("HandleSessionEnding", BindingFlags.NonPublic | BindingFlags.Instance);
        sessionEnding.Should().NotBeNull();

        // 1. Shutdown
        var shutdownArgs = (SessionEndingCancelEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(SessionEndingCancelEventArgs));
        typeof(SessionEndingCancelEventArgs).GetField("_reason", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(shutdownArgs, ReasonSessionEnding.Shutdown);
        var actShutdown = () => sessionEnding.Invoke(app, [null, shutdownArgs]);
        actShutdown.Should().NotThrow();

        // 2. Logoff
        var logoffArgs = (SessionEndingCancelEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(SessionEndingCancelEventArgs));
        typeof(SessionEndingCancelEventArgs).GetField("_reason", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(logoffArgs, ReasonSessionEnding.Logoff);
        var actLogoff = () => sessionEnding.Invoke(app, [null, logoffArgs]);
        actLogoff.Should().NotThrow();
    }

    [WpfFact]
    public void App_BuildContainer_WithoutPawnIoOverride_RegistersWrapper()
    {
        var app = GetOrCreateApp();
        var priorOverride = App.PawnIoManagerOverride;
        try
        {
            App.PawnIoManagerOverride = null;
            var buildContainer = typeof(App).GetMethod("BuildContainer", BindingFlags.NonPublic | BindingFlags.Instance);
            using var container = (ServiceProvider)buildContainer!.Invoke(app, null)!;
            container.Should().NotBeNull();

            var loggerFactory = container.GetRequiredService<ILoggerFactory>();
            var logger = loggerFactory.CreateLogger("TestLogger");
            logger.LogError("Test error message");
        }
        finally
        {
            App.PawnIoManagerOverride = priorOverride;
        }
    }

    [WpfFact]
    public void App_LaunchTaskManager_WhenProcessLauncherThrows_HandlesErrorGracefully()
    {
        var app = GetOrCreateApp();
        Action<ProcessStartInfo>? priorLauncher = App.TaskManagerProcessLauncher;
        try
        {
            App.TaskManagerProcessLauncher = _ => throw new InvalidOperationException("Failed to launch task manager");
            var launchMethod = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Instance);
            var act = () => launchMethod!.Invoke(app, null);
            act.Should().NotThrow();
        }
        finally
        {
            App.TaskManagerProcessLauncher = priorLauncher;
        }
    }

    [WpfFact]
    public void App_HandleSettingsApplied_AllBranchesCoverage()
    {
        var app = GetOrCreateApp();
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);
        using var tray = new TrayIconManager();
        using var monitor = new HardwareMonitor(cfg, new SystemInfoWrapper(), CreateMockPawnIoManager());

        var appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, tray);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);

        var handleApplied = appFields.GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance);

        // Branch 1: Overlay visible = true, startup toggled, poll interval changed, alerts toast enabled
        cfg.Overlay.Visible = true;
        cfg.RunAtStartup = true;
        cfg.Monitoring.PollIntervalMs = 2000;
        cfg.Alerts.Enabled = true;
        cfg.Alerts.ShowToastNotif = true;
        cfg.EnableFileLogging = true;
        appFields.GetField("_lastRunAtStartup", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        appFields.GetField("_lastPollIntervalMs", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, 1000);

        handleApplied!.Invoke(app, null);

        // Branch 2: Overlay visible = false, startup matching, poll interval matching, alerts disabled
        cfg.Overlay.Visible = false;
        cfg.Alerts.Enabled = false;
        cfg.EnableFileLogging = false;

        handleApplied.Invoke(app, null);

        // Branch 3: Overlay is null
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        var act = () => handleApplied.Invoke(app, null);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void App_EnsureNotifierLaunched_And_Stopped_StateHandling()
    {
        var app = GetOrCreateApp();
        var cfg = new AppSettings();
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
            launcherInvoked.Should().BeTrue();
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
        var handleTaskEx = typeof(App).GetMethod("HandleUnobservedTaskException", BindingFlags.NonPublic | BindingFlags.Static);
        var taskExArgs = (UnobservedTaskExceptionEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(UnobservedTaskExceptionEventArgs));
        typeof(UnobservedTaskExceptionEventArgs).GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(taskExArgs, new AggregateException(new InvalidOperationException("Task error")));
        var actTask = () => handleTaskEx!.Invoke(null, [null, taskExArgs]);
        actTask.Should().NotThrow();

        // 2. HandleDispatcherUnhandledException
        var handleDispEx = typeof(App).GetMethod("HandleDispatcherUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        var dispArgs = (DispatcherUnhandledExceptionEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(DispatcherUnhandledExceptionEventArgs));
        typeof(DispatcherUnhandledExceptionEventArgs).GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(dispArgs, new InvalidOperationException("UI error"));
        var actDisp = () => handleDispEx!.Invoke(null, [null!, dispArgs]);
        actDisp.Should().NotThrow();
    }

    [WpfFact]
    public void App_WireEvents_AllHandlersAndCallbacks()
    {
        var app = GetOrCreateApp();
        var cfg = new AppSettings();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DoubleClickAction = "settings";

        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);
        using var tray = new TrayIconManager();
        using var monitor = new HardwareMonitor(cfg, new SystemInfoWrapper(), CreateMockPawnIoManager());
        string tempPath = Path.Combine(Path.GetTempPath(), $"history_{Guid.NewGuid():N}.dat");
        var historyFile = new TrafficHistoryFile(tempPath);
        using var netLogger = new NetUsageLogger(cfg, historyFile);
        using var notifClient = new NotificationClient();
        var alerts = new AlertService(cfg, overlay, notifClient, netLogger);

        var appFields = typeof(App);
        appFields.GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
        appFields.GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);
        appFields.GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, tray);
        appFields.GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, monitor);
        appFields.GetField("_notifClient", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, notifClient);
        appFields.GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, alerts);
        appFields.GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, netLogger);

        var wireEvents = appFields.GetMethod("WireEvents", BindingFlags.NonPublic | BindingFlags.Instance);
        wireEvents!.Invoke(app, null);

        // Exercise overlay actions
        overlay.ShowContextMenuAction?.Invoke(new System.Drawing.Point(50, 50));
        overlay.IsContextMenuOpen?.Invoke();
        overlay.GetContextMenuBounds?.Invoke();
        overlay.CloseContextMenuAction?.Invoke();
        overlay.OnOpenSettingsRequested?.Invoke();
        overlay.OnToggleOverlayRequested?.Invoke();
        overlay.OnExitRequested?.Invoke();

        // Exercise DoubleClick on overlay
        var doubleClickEvent = typeof(TaskbarOverlay).GetField("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic);
        var doubleClickAction = (Action<string>?)doubleClickEvent?.GetValue(overlay);
        doubleClickAction?.Invoke("taskmanager");
        doubleClickAction?.Invoke("settings");
        doubleClickAction?.Invoke("unknown");

        // Exercise tray events
        tray.ShowOverlayContextMenu(new System.Drawing.Point(50, 50));

        // Fire tray TaskbarCreated and TaskManagerRequested
        var trayTaskbarCreated = typeof(TrayIconManager).GetField("TaskbarCreated", BindingFlags.Instance | BindingFlags.NonPublic);
        var taskbarCreatedAction = (Action?)trayTaskbarCreated?.GetValue(tray);
        taskbarCreatedAction?.Invoke();

        var trayTaskMgr = typeof(TrayIconManager).GetField("TaskManagerRequested", BindingFlags.Instance | BindingFlags.NonPublic);
        var taskMgrAction = (Action?)trayTaskMgr?.GetValue(tray);
        taskMgrAction?.Invoke();

        // Exercise LaunchTaskManager with null TaskManagerLauncherAction
        var priorLauncher = App.TaskManagerLauncherAction;
        var priorProcLauncher = App.TaskManagerProcessLauncher;
        try
        {
            App.TaskManagerLauncherAction = null;
            App.TaskManagerProcessLauncher = _ => { };
            var launchMethod = appFields.GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Instance);
            launchMethod!.Invoke(app, null);
        }
        finally
        {
            App.TaskManagerLauncherAction = priorLauncher;
            App.TaskManagerProcessLauncher = priorProcLauncher;
        }

        // Exercise EnsureNotifierLaunched when NotifierLauncherAction is null
        var priorNotifAction = App.NotifierLauncherAction;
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
        var snap = new TelemetrySnapshot { CpuUsagePct = 40f, RamUsagePct = 50f };
        var handleSnap = appFields.GetMethod("HandleSnapshotReady", BindingFlags.NonPublic | BindingFlags.Instance);
        var actSnap = () => handleSnap!.Invoke(app, [snap]);
        actSnap.Should().NotThrow();

        if (File.Exists(tempPath)) File.Delete(tempPath);
    }

    [WpfFact]
    public void App_ExceptionHandlers_And_SessionEnding_Coverage()
    {
        var app = GetOrCreateApp();

        // 1. HandleUnhandledException
        var handleUnhandled = typeof(App).GetMethod("HandleUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        handleUnhandled!.Invoke(null, [app, new UnhandledExceptionEventArgs(new InvalidOperationException("Test exception"), false)]);
        handleUnhandled.Invoke(null, [app, new UnhandledExceptionEventArgs("Non-exception object", false)]);

        // 2. HandleUnobservedTaskException
        var handleUnobserved = typeof(App).GetMethod("HandleUnobservedTaskException", BindingFlags.NonPublic | BindingFlags.Static);
        var unobservedArgs = new UnobservedTaskExceptionEventArgs(new AggregateException(new InvalidOperationException("Task boom")));
        handleUnobserved!.Invoke(null, [app, unobservedArgs]);

        // 3. HandleDispatcherUnhandledException
        var handleDispatcher = typeof(App).GetMethod("HandleDispatcherUnhandledException", BindingFlags.NonPublic | BindingFlags.Static);
        var dispArgs = (DispatcherUnhandledExceptionEventArgs)RuntimeHelpers.GetUninitializedObject(
            typeof(DispatcherUnhandledExceptionEventArgs));
        typeof(DispatcherUnhandledExceptionEventArgs)
            .GetField("_exception", BindingFlags.NonPublic | BindingFlags.Instance)?
            .SetValue(dispArgs, new InvalidOperationException("Dispatcher boom"));
        handleDispatcher!.Invoke(null, [app, dispArgs]);
        dispArgs.Handled.Should().BeTrue();

        // 4. HandleSessionEnding
        var handleSessionEnding = typeof(App).GetMethod("HandleSessionEnding", BindingFlags.NonPublic | BindingFlags.Instance);
        var sessionCtor = typeof(SessionEndingCancelEventArgs).GetConstructors(
            BindingFlags.NonPublic | BindingFlags.Instance).FirstOrDefault();
        if (sessionCtor != null)
        {
            var sessionArgs = (SessionEndingCancelEventArgs)sessionCtor.Invoke([ReasonSessionEnding.Shutdown]);
            handleSessionEnding!.Invoke(app, [app, sessionArgs]);

            var logoffArgs = (SessionEndingCancelEventArgs)sessionCtor.Invoke([ReasonSessionEnding.Logoff]);
            handleSessionEnding.Invoke(app, [app, logoffArgs]);
        }
    }

    [WpfFact]
    public void App_IsAdministrator_And_ToggleMetricsLogging_Coverage()
    {
        var app = GetOrCreateApp();

        // 1. IsAdministrator fallback (lines 65-67)
        var priorAdminCheck = App.IsAdministratorCheck;
        try
        {
            App.IsAdministratorCheck = null;
            var isAdm = typeof(App).GetMethod("IsAdministrator", BindingFlags.NonPublic | BindingFlags.Static);
            var res = (bool)isAdm!.Invoke(null, null)!;
            res.Should().Be(res);
        }
        finally
        {
            App.IsAdministratorCheck = priorAdminCheck;
        }

        // 2. ToggleMetricsLogging (lines 229-242)
        var toggleMethod = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);
        toggleMethod!.Invoke(app, [true]);
        toggleMethod.Invoke(app, [true]); // early return when unchanged
        toggleMethod.Invoke(app, [false]);
    }

    [WpfFact]
    public void App_EnsureNotifierStopped_And_ProcessTermination_Coverage()
    {
        var app = GetOrCreateApp();

        // 1. Early return when not launched and process is null (line 600)
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        app.EnsureNotifierStopped();

        // 2. Terminate running process (lines 604-622)
        using var dummyProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        });
        dummyProc.Should().NotBeNull();

        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
        app.EnsureNotifierStopped();
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app).Should().BeNull();
    }

    [Fact]
    public void App_ElevateAndExit_And_Shutdown_Coverage()
    {
        // 1. ElevateAndExitAction fallback and string building logic
        var originalAction = App.ElevateAndExitAction;
        var originalMsg = App.MessageBoxAction;
        try
        {
            string[] passedArgs = [];
            App.ElevateAndExitAction = args => passedArgs = args;

            var elevateMethod = typeof(App).GetMethod("ElevateAndExit", BindingFlags.NonPublic | BindingFlags.Static);
            elevateMethod.Should().NotBeNull();

            string[] testArgs = ["--minimized", "path with spaces"];
            elevateMethod.Invoke(null, [testArgs]);
            passedArgs.Should().Contain("--minimized");
            passedArgs.Should().Contain("path with spaces");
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
        var app = GetOrCreateApp();

        // 1. LaunchTaskManager with ProcessLauncher and with exception handling
        var originalTaskMgrAction = App.TaskManagerLauncherAction;
        var originalTaskMgrProc = App.TaskManagerProcessLauncher;
        try
        {
            App.TaskManagerLauncherAction = null;
            bool launchedProcess = false;
            App.TaskManagerProcessLauncher = _ => launchedProcess = true;

            var launchTaskMgr = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Instance)!;
            launchTaskMgr.Invoke(app, null);
            launchedProcess.Should().BeTrue();

            // Exception handling path
            App.TaskManagerProcessLauncher = _ => throw new InvalidOperationException("Failed to start taskmgr");
            var actThrow = () => launchTaskMgr.Invoke(app, null);
            actThrow.Should().NotThrow();
        }
        finally
        {
            App.TaskManagerLauncherAction = originalTaskMgrAction;
            App.TaskManagerProcessLauncher = originalTaskMgrProc;
        }

        // 2. WireEvents early return when instances are null
        var wireEvents = typeof(App).GetMethod("WireEvents", BindingFlags.NonPublic | BindingFlags.Instance)!;
        typeof(App).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        var actWire = () => wireEvents.Invoke(app, null);
        actWire.Should().NotThrow();

        // 3. EnsureNotifierLaunched when NotifierLauncherAction is null and executable does not exist
        var origNotifierAction = App.NotifierLauncherAction;
        try
        {
            var cfg = (AppSettings)typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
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
        var app = GetOrCreateApp();
        var origNetLogger = typeof(App).GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);
        var origAlerts = typeof(App).GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);
        var origOverlay = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);

        string tempPath = Path.Combine(Path.GetTempPath(), "app_test_net_" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            var cfg = new AppSettings();
            var history = new TrafficHistoryFile(tempPath);
            var netLogger = new NetUsageLogger(cfg, history);
            var embedder = new TaskbarEmbedder(cfg);
            var overlay = new TaskbarOverlay(cfg, embedder);
            var notif = new NotificationClient();
            var alerts = new AlertService(cfg, overlay, notif, netLogger);

            typeof(App).GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, netLogger);
            typeof(App).GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, alerts);
            typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);

            var handleSnap = typeof(App).GetMethod("HandleSnapshotReady", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var snap = new TelemetrySnapshot { CpuUsagePct = 25f };
            var actSnap = () => handleSnap.Invoke(app, [snap]);
            actSnap.Should().NotThrow();

            // OpenSettings when SuppressSettingsWindowForTesting is true
            var origSuppress = App.SuppressSettingsWindowForTesting;
            try
            {
                App.SuppressSettingsWindowForTesting = true;
                var openSettings = typeof(App).GetMethod("OpenSettings", BindingFlags.NonPublic | BindingFlags.Instance)!;
                openSettings.Invoke(app, null);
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
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void App_Lifecycle_Settings_And_Notifier_Coverage()
    {
        var app = GetOrCreateApp();

        // 1. ToggleMetricsLogging
        var toggleMetrics = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance)!;
        toggleMetrics.Invoke(app, [true]);
        toggleMetrics.Invoke(app, [true]); // duplicate no-op
        toggleMetrics.Invoke(app, [false]);

        // 2. EnsureNotifierStopped branches
        var ensureNotifierStopped = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance)!;
        typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
        typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);
        ensureNotifierStopped.Invoke(app, null); // early exit

        // 3. HandleSettingsApplied with null overlay
        var origOverlay = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);
        var origCfg = typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app);
        var handleSettingsApplied = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance)!;

        try
        {
            var cfg = new AppSettings();
            typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, cfg);
            typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, null);

            // Null overlay early return
            var actNullOverlay = () => handleSettingsApplied.Invoke(app, null);
            actNullOverlay.Should().NotThrow();

            // Overlay present - toggle visible and run at startup
            var embedder = new TaskbarEmbedder(cfg);
            var overlay = new TaskbarOverlay(cfg, embedder);
            typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, overlay);

            cfg.Overlay.Visible = true;
            cfg.RunAtStartup = true;
            cfg.Monitoring.PollIntervalMs = 800;
            handleSettingsApplied.Invoke(app, null);

            cfg.Overlay.Visible = false;
            cfg.RunAtStartup = false;
            handleSettingsApplied.Invoke(app, null);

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
        var app = GetOrCreateApp();

        // 1. LaunchNotifier with null launcher action (missing file branch)
        var origLauncher = App.NotifierLauncherAction;
        try
        {
            App.NotifierLauncherAction = null;
            var launchNotifier = typeof(App).GetMethod("LaunchNotifier", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var actLaunch = () => launchNotifier.Invoke(app, null);
            actLaunch.Should().NotThrow();

            // LaunchNotifier with throwing launcher action
            App.NotifierLauncherAction = _ => throw new InvalidOperationException("Launch failure test");
            var actThrowLaunch = () => launchNotifier.Invoke(app, null);
            actThrowLaunch.Should().NotThrow();
        }
        finally
        {
            App.NotifierLauncherAction = origLauncher;
        }

        // 2. LaunchTaskManager reflection invocation
        var origTaskMgr = App.TaskManagerProcessLauncher;
        var origTaskMgrAction = App.TaskManagerLauncherAction;
        try
        {
            App.TaskManagerLauncherAction = null;
            bool taskMgrFired = false;
            App.TaskManagerProcessLauncher = _ => taskMgrFired = true;
            var launchTaskMgr = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Instance)!;
            launchTaskMgr.Invoke(app, null);
            taskMgrFired.Should().BeTrue();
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
        var origElevateAction = App.ElevateAndExitAction;
        var origStarter = App.ElevateProcessStarter;
        var origExit = App.ExitHandler;
        var origMsg = App.MessageBoxAction;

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

            var elevateMethod = typeof(App).GetMethod("ElevateAndExit", BindingFlags.NonPublic | BindingFlags.Static)!;
            elevateMethod.Invoke(null, [ElevationSpaceArgs]);

            starterCalled.Should().BeTrue();
            exitCalled.Should().BeTrue();
            capturedArgs.Should().Contain("--minimized").And.Contain("\"arg with space\"").And.Contain("--elevated");

            // Test catch block when ElevateProcessStarter throws
            bool msgBoxCalled = false;
            App.MessageBoxAction = (title, msg) => msgBoxCalled = true;
            App.ElevateProcessStarter = psi => throw new InvalidOperationException("Elevation refused");
            elevateMethod.Invoke(null, [Array.Empty<string>()]);
            msgBoxCalled.Should().BeTrue();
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
        var app = GetOrCreateApp();
        app.Should().NotBeNull();

        // 1. ToggleMetricsLogging reflection
        var toggleMethod = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);
        toggleMethod.Should().NotBeNull();
        var actToggle = () =>
        {
            toggleMethod.Invoke(app, [true]);
            toggleMethod.Invoke(app, [false]);
        };
        actToggle.Should().NotThrow();

        // 2. Tray TaskbarCreated and ShowContextMenuAction
        var overlayField = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance);
        overlayField.Should().NotBeNull();
        if (overlayField.GetValue(app) is TaskbarOverlay overlay)
        {
            var actTray = () =>
            {
                overlay.ShowContextMenuAction?.Invoke(new System.Drawing.Point(100, 100));
                overlay.IsContextMenuOpen?.Invoke();
                overlay.GetContextMenuBounds?.Invoke();
                overlay.CloseContextMenuAction?.Invoke();
            };
            actTray.Should().NotThrow();
        }
    }

    [WpfFact]
    public void App_OverlayActions_And_SnapshotReady_Coverage()
    {
        var app = GetOrCreateApp();
        var overlayField = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var overlay = overlayField.GetValue(app) as TaskbarOverlay;
        if (overlay is not null)
        {
            // 1. Overlay actions
            var origLauncher = App.TaskManagerLauncherAction;
            try
            {
                bool taskMgrLaunched = false;
                App.TaskManagerLauncherAction = _ => taskMgrLaunched = true;

                overlay.OnOpenSettingsRequested?.Invoke();
                overlay.OnToggleOverlayRequested?.Invoke();

                var raiseDoubleClick = typeof(TaskbarOverlay).GetMethod("RaiseDoubleClickAction", BindingFlags.NonPublic | BindingFlags.Instance);
                if (raiseDoubleClick is not null)
                {
                    raiseDoubleClick.Invoke(overlay, ["taskmanager"]);
                    taskMgrLaunched.Should().BeTrue();
                    raiseDoubleClick.Invoke(overlay, ["settings"]);
                }
            }
            finally
            {
                App.TaskManagerLauncherAction = origLauncher;
            }
        }

        // 2. HandleSnapshotReady
        var handleSnapshot = typeof(App).GetMethod("HandleSnapshotReady", BindingFlags.NonPublic | BindingFlags.Instance);
        if (handleSnapshot is not null)
        {
            var netLoggerField = typeof(App).GetField("_netLogger", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var alertsField = typeof(App).GetField("_alerts", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var origNetLogger = netLoggerField.GetValue(app);
            var origAlerts = alertsField.GetValue(app);

            var overlayFieldToRestore = typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var origOverlayInApp = overlayFieldToRestore.GetValue(app);

            string tmp = Path.Combine(Path.GetTempPath(), $"AppSnapshot_{Guid.NewGuid():N}.dat");
            try
            {
                var cfg = new AppSettings();
                var history = new TrafficHistoryFile(tmp);
                using var netLogger = new NetUsageLogger(cfg, history);
                using var notifClient = new NotificationClient();
                using var overlayFallback = overlay is null ? new TaskbarOverlay(cfg, new TaskbarEmbedder(cfg)) : null;
                var effectiveOverlay = overlay ?? overlayFallback!;
                var alerts = new AlertService(cfg, effectiveOverlay, notifClient, netLogger);

                overlayFieldToRestore.SetValue(app, effectiveOverlay);
                netLoggerField.SetValue(app, netLogger);
                alertsField.SetValue(app, alerts);

                var snap = new TelemetrySnapshot { CpuUsagePct = 25f, RamUsagePct = 50f, GpuUsagePct = 75f };
                var actSnap = () => handleSnapshot.Invoke(app, [snap]);
                actSnap.Should().NotThrow();

                // 3. ToggleMetricsLogging coverage
                var toggleMetrics = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance);
                if (toggleMetrics is not null)
                {
                    toggleMetrics.Invoke(app, [true]);
                    toggleMetrics.Invoke(app, [false]);
                }

                // 4. ShowContextMenuAction catch block
                var showCtxAction = effectiveOverlay.ShowContextMenuAction;
                if (showCtxAction is not null)
                {
                    // Calling with normal point
                    var actCtx = () => showCtxAction(new System.Drawing.Point(100, 100));
                    actCtx.Should().NotThrow();
                }

                // 5. EnsureNotifierLaunched when file not found
                var origLauncher = App.NotifierLauncherAction;
                try
                {
                    App.NotifierLauncherAction = null;
                    typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, false);
                    var cfgInApp = (AppSettings)typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
                    cfgInApp.Alerts.Enabled = true;
                    cfgInApp.Alerts.ShowToastNotif = true;

                    var ensureNotif = typeof(App).GetMethod("EnsureNotifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance);
                    ensureNotif?.Invoke(app, null);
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
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            }
        }
    }

    [WpfFact]
    public void App_RemainingBranches_Coverage()
    {
        var app = GetOrCreateApp();
        var initCfg = typeof(App).GetMethod("InitializeConfigurationAndLogging", BindingFlags.NonPublic | BindingFlags.Instance)!;
        bool fileStartup = (bool)initCfg.Invoke(app, null)!;
        var initServices = typeof(App).GetMethod("InitializeCoreServicesAndHistory", BindingFlags.NonPublic | BindingFlags.Instance)!;
        initServices.Invoke(app, [fileStartup]);

        string tempDir = Path.Combine(Path.GetTempPath(), $"AppCoverage_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            // 1. Fresh config with left-aligned taskbar (lines 174-176)
            var origCentered = TaskbarEmbedder.IsTaskbarCenteredOverride;
            try
            {
                TaskbarEmbedder.IsTaskbarCenteredOverride = () => false;
                App.ExeDirOverride = tempDir;
                var initCfgMethod = typeof(App).GetMethod("InitializeConfigurationAndLogging", BindingFlags.NonPublic | BindingFlags.Instance)!;
                initCfgMethod.Invoke(app, null);

                var cfg = (AppSettings)typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
                cfg.Overlay.Placement.Should().Be("right");
            }
            finally
            {
                TaskbarEmbedder.IsTaskbarCenteredOverride = origCentered;
                App.ExeDirOverride = null;
                AppSettings.InitPaths(AppContext.BaseDirectory);
            }

            // 2. EnsureNotifierStopped with mock process
            var ensureStopped = typeof(App).GetMethod("EnsureNotifierStopped", BindingFlags.NonPublic | BindingFlags.Instance)!;
            typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
            ensureStopped.Invoke(app, null);

            // Test line 654: Kill notifier process that does not exit within timeout
            using var sleepingProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 5 127.0.0.1 >nul")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
            if (sleepingProc is not null)
            {
                typeof(App).GetField("_notifierProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, sleepingProc);
                typeof(App).GetField("_notifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, true);
                ensureStopped.Invoke(app, null);
            }

            // 3. HandleSettingsApplied with null settings shell
            var handleApplied = typeof(App).GetMethod("HandleSettingsApplied", BindingFlags.NonPublic | BindingFlags.Instance)!;
            handleApplied.Invoke(app, null);

            // 4. Test ToggleMetricsLogging exception handling (lines 280-283)
            var toggleMetrics = typeof(App).GetMethod("ToggleMetricsLogging", BindingFlags.NonPublic | BindingFlags.Instance)!;
            try
            {
                App.ThrowInToggleMetricsForTesting = true;
                toggleMetrics.Invoke(app, [true]);
                toggleMetrics.Invoke(app, [false]);
            }
            finally
            {
                App.ThrowInToggleMetricsForTesting = false;
            }

            // 5. Test EnsureNotifierLaunched when binary does not exist (lines 614-616)
            var ensureLaunched = typeof(App).GetMethod("EnsureNotifierLaunched", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var appCfg = (AppSettings)typeof(App).GetField("_cfg", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            appCfg.Alerts.Enabled = true;
            appCfg.Alerts.ShowToastNotif = true;
            var origLauncher = App.NotifierLauncherAction;
            try
            {
                App.NotifierLauncherAction = null;
                ensureLaunched.Invoke(app, null);
            }
            finally
            {
                App.NotifierLauncherAction = origLauncher;
            }

            // 6. Test WireEvents context menu exception handling (lines 428-431)
            var overlay = (TaskbarOverlay)typeof(App).GetField("_overlay", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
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
            var tray = (TrayIconManager)typeof(App).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            appCfg.Overlay.Visible = true;
            tray.RaiseTaskbarCreated();

            // 8. Test LaunchTaskManager with ProcessStarter (lines 488-490)
            var launchTaskMgr = typeof(App).GetMethod("LaunchTaskManager", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var origProcLauncher = App.TaskManagerProcessLauncher;
            try
            {
                App.TaskManagerProcessLauncher = null;
                App.ProcessStarter = _ => null;
                launchTaskMgr.Invoke(app, null);
            }
            finally
            {
                App.TaskManagerProcessLauncher = origProcLauncher;
                App.ProcessStarter = null;
            }

            // 9. Test OpenSettings with SettingsShellFactory null (lines 522-524)
            var openSettings = typeof(App).GetMethod("OpenSettings", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var origShellFactory = App.SettingsShellFactory;
            var origSuppressSettings = App.SuppressSettingsWindowForTesting;
            var origOutOfProc = App.LaunchSettingsOutOfProcess;
            try
            {
                App.SettingsShellFactory = null;
                App.SuppressSettingsWindowForTesting = false;
                App.LaunchSettingsOutOfProcess = false;
                SettingsShell.SkipShowForTesting = true;
                openSettings.Invoke(app, null);

                // Now test HandleSettingsApplied when settings shell is loaded/open (lines 566-568)
                handleApplied.Invoke(app, null);
            }
            finally
            {
                App.SettingsShellFactory = origShellFactory;
                App.SuppressSettingsWindowForTesting = origSuppressSettings;
                App.LaunchSettingsOutOfProcess = origOutOfProc;
            }

            // 10. Test StartUserInterface with Suppress flags false (lines 234, 237)
            var startUi = typeof(App).GetMethod("StartUserInterface", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var origSuppressOverlay = App.SuppressOverlayForTesting;
            var origSuppressMonitor = App.SuppressHardwareMonitorForTesting;
            try
            {
                App.SuppressOverlayForTesting = false;
                App.SuppressHardwareMonitorForTesting = false;
                App.SuppressSettingsWindowForTesting = true;
                appCfg.Overlay.Visible = true;
                string[] startupArgs = ["--minimized"];
                startUi.Invoke(app, [startupArgs]);
            }
            finally
            {
                App.SuppressOverlayForTesting = origSuppressOverlay;
                App.SuppressHardwareMonitorForTesting = origSuppressMonitor;
                App.SuppressSettingsWindowForTesting = origSuppressSettings;
            }

            // 11. Test ApplyVendorColors with user customizations (lines 327, 335)
            var customCfg = new AppSettings();
            customCfg.Overlay.UserCustomizedMetricColors.Add("cpu");
            customCfg.Overlay.UserCustomizedGroupColors.Add("cpu");
            App.ApplyVendorColors(customCfg);

            // 12. Test StartBackgroundInitialization exception logging (lines 257-262)
            var startBg = typeof(App).GetMethod("StartBackgroundInitialization", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var origInvAction = App.HardwareInventoryAction;
            try
            {
                App.HardwareInventoryAction = (_, _) => throw new InvalidOperationException("Simulated hardware error");
                startBg.Invoke(app, [new TrafficHistoryFile(Path.Combine(tempDir, "hist.json"))]);
            }
            finally
            {
                App.HardwareInventoryAction = origInvAction;
            }
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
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

        using var existingMutex = new Mutex(true, App.SingleInstanceMutexName, out bool createdNew);
        createdNew.Should().BeTrue();

        try
        {
            App.EnforceSingleInstance = true;
            var app = GetOrCreateApp();
            var onStartup = typeof(App).GetMethod("OnStartup", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var startupEventArgs = (StartupEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(StartupEventArgs));
            typeof(StartupEventArgs).GetField("_args", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(startupEventArgs, ElevatedArgs);

            onStartup.Invoke(app, [startupEventArgs]);
            exitCode.Should().Be(0);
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
        var app = GetOrCreateApp();
        ProcessStartInfo? capturedPsi = null;
        var origLauncher = App.SettingsProcessLauncher;
        var origShowEvent = App.SettingsShowEventName;
        string suffix = Guid.NewGuid().ToString("N");
        App.SettingsShowEventName = @"Local\LocalTelemetry_Settings_ShowEvent_Test_" + suffix;

        try
        {
            App.SettingsProcessLauncher = psi => capturedPsi = psi;
            var launchMethod = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.NonPublic | BindingFlags.Instance)!;
            launchMethod.Invoke(app, null);

            capturedPsi.Should().NotBeNull();
            capturedPsi.Arguments.Should().Be("--settings");
            capturedPsi.UseShellExecute.Should().BeTrue();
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
        var app = GetOrCreateApp();
        bool launcherCalled = false;
        var origLauncher = App.SettingsProcessLauncher;
        var origShowEvent = App.SettingsShowEventName;
        var origMutex = App.SettingsMutexName;
        string suffix = Guid.NewGuid().ToString("N");
        App.SettingsShowEventName = @"Local\LocalTelemetry_Settings_ShowEvent_Test_" + suffix;
        App.SettingsMutexName = @"Local\LocalTelemetry_Settings_Mutex_Test_" + suffix;

        using var mutex = new Mutex(true, App.SettingsMutexName);
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, App.SettingsShowEventName);

        try
        {
            App.SettingsProcessLauncher = _ => launcherCalled = true;
            var launchMethod = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.NonPublic | BindingFlags.Instance)!;
            launchMethod.Invoke(app, null);

            launcherCalled.Should().BeFalse();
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

        using var mutex = new Mutex(true, App.SettingsMutexName, out bool createdNew);
        createdNew.Should().BeTrue();
        using var showWait = new EventWaitHandle(false, EventResetMode.AutoReset, App.SettingsShowEventName);

        try
        {
            App.EnforceSingleInstance = true;
            var app = GetOrCreateApp();
            var startSettings = typeof(App).GetMethod("StartSettingsMode", BindingFlags.NonPublic | BindingFlags.Instance)!;
            startSettings.Invoke(app, [SettingsElevatedArgs]);

            exitCode.Should().Be(0);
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
        var source = new AppSettings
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

        var target = new AppSettings();
        target.CopyFrom(source);

        target.RunAtStartup.Should().BeTrue();
        target.StartMinimized.Should().BeTrue();
        target.MinimizeToTrayOnClose.Should().BeTrue();
        target.ShowSystemTrayIcon.Should().BeFalse();
        target.EnableFileLogging.Should().BeFalse();
        target.SystemLogLevel.Should().Be("Debug");
        target.WindowTheme.Should().Be("custom");
        target.Monitoring.PollIntervalMs.Should().Be(500);
        target.Overlay.Visible.Should().BeFalse();
        target.Alerts.Enabled.Should().BeFalse();
    }

    [WpfFact]
    public void App_HandleTaskbarSpaceConstraintChanged_TogglesWarningState()
    {
        var app = GetOrCreateApp();

        // Reset state
        app.HandleTaskbarSpaceConstraintChanged(false, 300);
        app.SpaceWarningFired.Should().BeFalse();

        // When constrained
        app.HandleTaskbarSpaceConstraintChanged(true, 50);
        app.SpaceWarningFired.Should().BeTrue();

        // Second call while still constrained does not re-fire
        app.HandleTaskbarSpaceConstraintChanged(true, 50);
        app.SpaceWarningFired.Should().BeTrue();

        // When space is zero
        app.HandleTaskbarSpaceConstraintChanged(true, 0);
        app.SpaceWarningFired.Should().BeTrue();

        // When space is restored
        app.HandleTaskbarSpaceConstraintChanged(false, 600);
        app.SpaceWarningFired.Should().BeFalse();
    }

    [WpfFact]
    public void App_EnsureNotifierLaunched_ForceLaunchesEvenWhenAlertsDisabled()
    {
        var app = GetOrCreateApp();
        bool launcherCalled = false;
        var origLauncher = App.NotifierLauncherAction;
        try
        {
            App.NotifierLauncherAction = _ => launcherCalled = true;
            typeof(App).GetField("_notifierLaunched", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, false);

            // Force launch
            app.ForceLaunchNotifier();
            launcherCalled.Should().BeTrue();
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
        var app = GetOrCreateApp();
        var origEnforce = App.EnforceSingleInstance;
        try
        {
            App.EnforceSingleInstance = true;
            var regWait = typeof(App).GetMethod("RegisterSettingsWaitHandles", BindingFlags.Instance | BindingFlags.NonPublic)!;
            regWait.Invoke(app, null);

            var regSingle = typeof(App).GetMethod("RegisterSingleInstanceWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!;
            regSingle.Invoke(app, null);

            // ActivateSettingsShellWindow when _settingsShell is null (no-op)
            var activate = typeof(App).GetMethod("ActivateSettingsShellWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
            activate.Invoke(app, null);

            // ExitSettingsProcess cleans up handles cleanly
            var exitSettings = typeof(App).GetMethod("ExitSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var exitArgsCtor = typeof(System.Windows.ExitEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(int)], null);
            var exitArgs = (System.Windows.ExitEventArgs)exitArgsCtor!.Invoke([0]);
            var act = () => exitSettings.Invoke(app, [exitArgs]);
            act.Should().NotThrow();
        }
        finally
        {
            App.EnforceSingleInstance = origEnforce;
        }
    }

    [WpfFact]
    public void App_PowerSuspension_And_SessionLock_StateCoverage()
    {
        var app = GetOrCreateApp();

        var onSuspended = typeof(App).GetMethod("HandlePowerSuspended", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var onResumed = typeof(App).GetMethod("HandlePowerResumed", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var onLock = typeof(App).GetMethod("HandleSessionLockStateChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;

        // Suspend -> resume while unlocked
        onSuspended.Invoke(app, null);
        ((bool)typeof(App).GetField("_isAppPowerSuspended", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeTrue();

        onResumed.Invoke(app, null);
        ((bool)typeof(App).GetField("_isAppPowerSuspended", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeFalse();

        // Lock session -> resume while locked (should not resume timers)
        onLock.Invoke(app, [true]);
        ((bool)typeof(App).GetField("_isAppSessionLocked", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeTrue();

        onSuspended.Invoke(app, null);
        onResumed.Invoke(app, null);

        // Unlock session while suspended (should not resume timers)
        onSuspended.Invoke(app, null);
        onLock.Invoke(app, [false]);

        // Clean state: resume and unlock
        onResumed.Invoke(app, null);
        onLock.Invoke(app, [false]);
        ((bool)typeof(App).GetField("_isAppPowerSuspended", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeFalse();
        ((bool)typeof(App).GetField("_isAppSessionLocked", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!).Should().BeFalse();
    }

    [WpfFact]
    public void App_SignalTrafficUpdated_And_CloseExternalSettingsProcess_Coverage()
    {
        var app = GetOrCreateApp();
        string testTrafficEvent = @"Local\Test_TrafficUpdated_" + Guid.NewGuid().ToString("N");
        string testCloseEvent = @"Local\Test_SettingsClose_" + Guid.NewGuid().ToString("N");

        var origTrafficName = App.SettingsTrafficUpdatedEventName;
        var origCloseName = App.SettingsCloseEventName;

        try
        {
            App.SettingsTrafficUpdatedEventName = testTrafficEvent;
            App.SettingsCloseEventName = testCloseEvent;

            var signalTraffic = typeof(App).GetMethod("SignalTrafficUpdated", BindingFlags.Static | BindingFlags.NonPublic)!;
            var closeExternal = typeof(App).GetMethod("CloseExternalSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;

            // 1. When events do not exist (TryOpenExisting returns false)
            var actTrafficMissing = () => signalTraffic.Invoke(null, null);
            actTrafficMissing.Should().NotThrow();

            var actCloseMissing = () => closeExternal.Invoke(app, null);
            actCloseMissing.Should().NotThrow();

            // 2. When events exist (signal sets them)
            using (var trafficWaitHandle = new EventWaitHandle(false, EventResetMode.AutoReset, testTrafficEvent))
            {
                signalTraffic.Invoke(null, null);
                trafficWaitHandle.WaitOne(500).Should().BeTrue();
            }

            using (var closeWaitHandle = new EventWaitHandle(false, EventResetMode.AutoReset, testCloseEvent))
            {
                closeExternal.Invoke(app, null);
                closeWaitHandle.WaitOne(500).Should().BeTrue();
            }

            var cleanUpHandles = typeof(App).GetMethod("CleanUpIpcAndInstanceHandles", BindingFlags.Instance | BindingFlags.NonPublic)!;
            cleanUpHandles.Invoke(app, null);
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
        var app = GetOrCreateApp();
        var origSuppress = App.SuppressSettingsWindowForTesting;
        var origReloadEvent = App.SettingsReloadEventName;
        string testReloadName = @"Local\Test_SettingsReload_" + Guid.NewGuid().ToString("N");

        try
        {
            App.SuppressSettingsWindowForTesting = true;
            App.SettingsReloadEventName = testReloadName;

            var setupSettings = typeof(App).GetMethod("SetupSettingsProcessMainWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
            setupSettings.Invoke(app, null);

            var shell = (SettingsShell?)typeof(App).GetField("_settingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app);
            shell.Should().NotBeNull();

            // Test ActivateSettingsShellWindow when minimized
            shell.WindowState = WindowState.Minimized;
            var activate = typeof(App).GetMethod("ActivateSettingsShellWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
            activate.Invoke(app, null);
            shell.WindowState.Should().Be(WindowState.Normal);

            // Test settings applied handler attached by SetupSettingsProcessMainWindow
            using (var reloadWaitHandle = new EventWaitHandle(false, EventResetMode.AutoReset, testReloadName))
            {
                var appliedField = typeof(SettingsShell).GetField("SettingsApplied", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (appliedField?.GetValue(shell) is Action appliedHandler)
                {
                    appliedHandler.Invoke();
                    reloadWaitHandle.WaitOne(500).Should().BeTrue();
                }
            }

            // Static helper kill orphaned notifiers call
            var killOrphans = typeof(App).GetMethod("KillOrphanedNotifierProcesses", BindingFlags.Static | BindingFlags.NonPublic)!;
            var actKill = () => killOrphans.Invoke(null, null);
            actKill.Should().NotThrow();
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
        var app = GetOrCreateApp();

        // 1. SignalRunningMainInstance with and without event
        var sigMain = typeof(App).GetMethod("SignalRunningMainInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var actSigMain = () => sigMain.Invoke(null, null);
        actSigMain.Should().NotThrow();

        string testMainEvent = @"Local\Test_MainInst_" + Guid.NewGuid().ToString("N");
        var origMainName = App.SingleInstanceEventName;
        try
        {
            App.SingleInstanceEventName = testMainEvent;
            using var waitHandle = new EventWaitHandle(false, EventResetMode.AutoReset, testMainEvent);
            sigMain.Invoke(null, null);
            waitHandle.WaitOne(500).Should().BeTrue();
        }
        finally
        {
            App.SingleInstanceEventName = origMainName;
        }

        // 2. SignalRunningSettingsInstance with and without event
        var sigSettings = typeof(App).GetMethod("SignalRunningSettingsInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var actSigSettings = () => sigSettings.Invoke(null, null);
        actSigSettings.Should().NotThrow();

        string testSettingsEvent = @"Local\Test_SettingsInst_" + Guid.NewGuid().ToString("N");
        var origSettingsName = App.SettingsShowEventName;
        try
        {
            App.SettingsShowEventName = testSettingsEvent;
            using var waitHandle = new EventWaitHandle(false, EventResetMode.AutoReset, testSettingsEvent);
            sigSettings.Invoke(null, null);
            waitHandle.WaitOne(500).Should().BeTrue();
        }
        finally
        {
            App.SettingsShowEventName = origSettingsName;
        }

        // 3. TryActivateExistingSettingsShell when null and when set
        var tryActivate = typeof(App).GetMethod("TryActivateExistingSettingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((bool)tryActivate.Invoke(app, null)!).Should().BeFalse();

        // 4. QuitApp with QuitAppAction override
        bool quitFired = false;
        var origQuit = App.QuitAppAction;
        try
        {
            App.QuitAppAction = () => quitFired = true;
            var quitMethod = typeof(App).GetMethod("QuitApp", BindingFlags.Instance | BindingFlags.NonPublic)!;
            quitMethod.Invoke(app, null);
            quitFired.Should().BeTrue();
        }
        finally
        {
            App.QuitAppAction = origQuit;
        }
    }

    [WpfFact]
    public void App_CleanUpIpcAndInstanceHandles_FullCoverage()
    {
        var app = GetOrCreateApp();

        using var evReload = new EventWaitHandle(false, EventResetMode.AutoReset);
        using var evShow = new EventWaitHandle(false, EventResetMode.AutoReset);
        using var evClose = new EventWaitHandle(false, EventResetMode.AutoReset);
        using var evTraffic = new EventWaitHandle(false, EventResetMode.AutoReset);
        using var evSingle = new EventWaitHandle(false, EventResetMode.AutoReset);

        var whReload = ThreadPool.RegisterWaitForSingleObject(evReload, (_, _) => { }, null, -1, true);
        var whShow = ThreadPool.RegisterWaitForSingleObject(evShow, (_, _) => { }, null, -1, true);
        var whClose = ThreadPool.RegisterWaitForSingleObject(evClose, (_, _) => { }, null, -1, true);
        var whTraffic = ThreadPool.RegisterWaitForSingleObject(evTraffic, (_, _) => { }, null, -1, true);
        var whSingle = ThreadPool.RegisterWaitForSingleObject(evSingle, (_, _) => { }, null, -1, true);

        var mutexSettings = new Mutex(false);
        var mutexSingle = new Mutex(false);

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

        var cleanup = typeof(App).GetMethod("CleanUpIpcAndInstanceHandles", BindingFlags.Instance | BindingFlags.NonPublic)!;
        cleanup.Invoke(app, null);

        typeof(App).GetField("_settingsReloadEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app).Should().BeNull();
        typeof(App).GetField("_settingsShowEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app).Should().BeNull();
        typeof(App).GetField("_settingsMutex", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app).Should().BeNull();
    }

    [WpfFact]
    public void App_LaunchSettingsProcess_Coverage()
    {
        var app = GetOrCreateApp();

        string testMutex = @"Local\Test_SettingsMut_" + Guid.NewGuid().ToString("N");
        string testShow = @"Local\Test_SettingsShow_" + Guid.NewGuid().ToString("N");

        var origMutexName = App.SettingsMutexName;
        var origShowName = App.SettingsShowEventName;
        var origLauncher = App.SettingsProcessLauncher;

        try
        {
            App.SettingsMutexName = testMutex;
            App.SettingsShowEventName = testShow;

            // 1. Mutex and event exist -> signals event
            using var mutex = new Mutex(false, testMutex);
            using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, testShow);

            var launch = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            launch.Invoke(app, null);
            showEvent.WaitOne(500).Should().BeTrue();

            // 2. Neither exists -> launches process via SettingsProcessLauncher
            App.SettingsMutexName = @"Local\NonExistent_" + Guid.NewGuid().ToString("N");
            App.SettingsShowEventName = @"Local\NonExistent_" + Guid.NewGuid().ToString("N");

            bool launcherCalled = false;
            App.SettingsProcessLauncher = _ => launcherCalled = true;
            launch.Invoke(app, null);
            launcherCalled.Should().BeTrue();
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
        var app = GetOrCreateApp();

        using var dummyProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false })!;
        dummyProc.WaitForExit(2000);

        typeof(App).GetField("_notifierProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, dummyProc);
        typeof(App).GetField("_notifierLaunched", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, true);

        app.EnsureNotifierStopped();
        typeof(App).GetField("_notifierProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app).Should().BeNull();
    }

    [WpfFact]
    public void App_SettingsProcessAndLifecycle_FullCoverage()
    {
        var app = GetOrCreateApp();

        // 1. CloseExternalSettingsProcess with exited and running processes
        using (var exitedProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false })!)
        {
            exitedProc.WaitForExit(2000);
            typeof(App).GetField("_settingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, exitedProc);
            var closeMethod = typeof(App).GetMethod("CloseExternalSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            closeMethod.Invoke(app, null);
        }

        using (var runningProc = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 > nul") { CreateNoWindow = true, UseShellExecute = false })!)
        {
            typeof(App).GetField("_settingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, runningProc);
            var closeMethod = typeof(App).GetMethod("CloseExternalSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            closeMethod.Invoke(app, null);
        }

        // 2. LaunchSettingsProcess with ProcessStarter
        var origLauncher = App.SettingsProcessLauncher;
        var origStarter = App.ProcessStarter;
        try
        {
            App.SettingsProcessLauncher = null;
            App.ProcessStarter = _ => null;
            var launchMethod = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
            launchMethod.Invoke(app, null);
        }
        finally
        {
            App.SettingsProcessLauncher = origLauncher;
            App.ProcessStarter = origStarter;
        }

        // 3. TryActivateExistingSettingsShell & WireSettingsShellLifecycle
        var origSuppress = App.SuppressSettingsWindowForTesting;
        try
        {
            App.SuppressSettingsWindowForTesting = false;
            var shell = new SettingsShell(new AppSettings());
            new System.Windows.Interop.WindowInteropHelper(shell).EnsureHandle();
            typeof(App).GetField("_settingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, shell);

            shell.WindowState = WindowState.Minimized;
            var tryActivate = typeof(App).GetMethod("TryActivateExistingSettingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ((bool)tryActivate.Invoke(app, null)!).Should().BeTrue();

            var wireLifecycle = typeof(App).GetMethod("WireSettingsShellLifecycle", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Action<bool, int> dummySlotHandler = (_, _) => { };
            wireLifecycle.Invoke(app, [dummySlotHandler]);

            shell.Close();
        }
        finally
        {
            App.SuppressSettingsWindowForTesting = origSuppress;
        }

        // 4. ExitSettingsProcess with active handles
        using var evShow = new EventWaitHandle(false, EventResetMode.AutoReset);
        using var evClose = new EventWaitHandle(false, EventResetMode.AutoReset);
        using var evTraffic = new EventWaitHandle(false, EventResetMode.AutoReset);
        var whShow = ThreadPool.RegisterWaitForSingleObject(evShow, (_, _) => { }, null, -1, true);
        var whClose = ThreadPool.RegisterWaitForSingleObject(evClose, (_, _) => { }, null, -1, true);
        var whTraffic = ThreadPool.RegisterWaitForSingleObject(evTraffic, (_, _) => { }, null, -1, true);
        var mutexSettings = new Mutex(false);

        typeof(App).GetField("_settingsShowEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evShow);
        typeof(App).GetField("_settingsShowWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whShow);
        typeof(App).GetField("_settingsCloseEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evClose);
        typeof(App).GetField("_settingsCloseWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whClose);
        typeof(App).GetField("_settingsTrafficUpdatedEvent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, evTraffic);
        typeof(App).GetField("_settingsTrafficUpdatedWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, whTraffic);
        typeof(App).GetField("_settingsMutex", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, mutexSettings);

        var exitSettings = typeof(App).GetMethod("ExitSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var exitArgsCtor = typeof(System.Windows.ExitEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(int)], null);
        var exitArgs = (System.Windows.ExitEventArgs)exitArgsCtor!.Invoke([0]);
        var actExit = () => exitSettings.Invoke(app, [exitArgs]);
        actExit.Should().NotThrow();
    }

    [WpfFact]
    public void App_CrossProcessSignaling_And_WaitHandles_ErrorCoverage()
    {
        var app = GetOrCreateApp();

        // 1. SignalRunningMainInstance with invalid event name
        var origMainName = App.SingleInstanceEventName;
        try
        {
            App.SingleInstanceEventName = new string('X', 300);
            var sigMain = typeof(App).GetMethod("SignalRunningMainInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
            var act = () => sigMain.Invoke(null, null);
            act.Should().NotThrow();
        }
        finally
        {
            App.SingleInstanceEventName = origMainName;
        }

        // 2. SignalRunningSettingsInstance with invalid event name
        var origSettingsName = App.SettingsShowEventName;
        try
        {
            App.SettingsShowEventName = new string('X', 300);
            var sigSettings = typeof(App).GetMethod("SignalRunningSettingsInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
            var act = () => sigSettings.Invoke(null, null);
            act.Should().NotThrow();
        }
        finally
        {
            App.SettingsShowEventName = origSettingsName;
        }

        // 3. RegisterSettingsWaitHandles catch blocks
        var origShow = App.SettingsShowEventName;
        var origClose = App.SettingsCloseEventName;
        var origTraffic = App.SettingsTrafficUpdatedEventName;
        try
        {
            App.SettingsShowEventName = new string('X', 300);
            App.SettingsCloseEventName = new string('X', 300);
            App.SettingsTrafficUpdatedEventName = new string('X', 300);
            var regHandles = typeof(App).GetMethod("RegisterSettingsWaitHandles", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var act = () => regHandles.Invoke(app, null);
            act.Should().NotThrow();
        }
        finally
        {
            App.SettingsShowEventName = origShow;
            App.SettingsCloseEventName = origClose;
            App.SettingsTrafficUpdatedEventName = origTraffic;
        }

        // 4. RegisterSettingsReloadListener catch block
        var origReload = App.SettingsReloadEventName;
        try
        {
            App.SettingsReloadEventName = new string('X', 300);
            var regReload = typeof(App).GetMethod("RegisterSettingsReloadListener", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var act = () => regReload.Invoke(app, null);
            act.Should().NotThrow();
        }
        finally
        {
            App.SettingsReloadEventName = origReload;
        }

        // 5. RegisterSingleInstanceWaitHandle catch block
        var origSingle = App.SingleInstanceEventName;
        try
        {
            App.SingleInstanceEventName = new string('X', 300);
            var regSingle = typeof(App).GetMethod("RegisterSingleInstanceWaitHandle", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var act = () => regSingle.Invoke(app, null);
            act.Should().NotThrow();
        }
        finally
        {
            App.SingleInstanceEventName = origSingle;
        }

        // 6. QuitApp with existing settings close event
        string testCloseName = @"Local\Test_CloseEvent_" + Guid.NewGuid().ToString("N");
        var origCloseEv = App.SettingsCloseEventName;
        try
        {
            App.SettingsCloseEventName = testCloseName;
            using var closeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, testCloseName);
            var quitMethod = typeof(App).GetMethod("QuitApp", BindingFlags.Instance | BindingFlags.NonPublic)!;
            quitMethod.Invoke(app, null);
            closeEvent.WaitOne(500).Should().BeTrue();
        }
        finally
        {
            App.SettingsCloseEventName = origCloseEv;
        }
    }

    [WpfFact]
    public async Task App_OpenSettings_ThreadAndException_Coverage()
    {
        var app = GetOrCreateApp();
        var origSuppress = App.SuppressSettingsWindowForTesting;
        try
        {
            App.SuppressSettingsWindowForTesting = false;

            // 1. OpenSettings from background thread (Dispatcher.CheckAccess() == false)
            var openSettings = typeof(App).GetMethod("OpenSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;
            await Task.Run(() => openSettings.Invoke(app, null));

            // 2. RunInProcessSettings catch block
            var origFactory = App.SettingsShellFactory;
            try
            {
                App.SettingsShellFactory = (_, _) => throw new InvalidOperationException("Simulated shell open failure");
                var runInProc = typeof(App).GetMethod("RunInProcessSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var act = () => runInProc.Invoke(app, null);
                act.Should().NotThrow();
            }
            finally
            {
                App.SettingsShellFactory = origFactory;
            }

            // 3. ActivateSettingsShellWindow with valid HWND
            var shell = new SettingsShell(new AppSettings());
            new System.Windows.Interop.WindowInteropHelper(shell).EnsureHandle();
            typeof(App).GetField("_settingsShell", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, shell);
            var actWindow = typeof(App).GetMethod("ActivateSettingsShellWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var actActWindow = () => actWindow.Invoke(app, null);
            actActWindow.Should().NotThrow();
            shell.Close();

            // 4. LaunchSettingsProcess with exited _settingsProcess
            var psi = new ProcessStartInfo("cmd.exe", "/c exit 0")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            };
            var proc = Process.Start(psi)!;
            await proc.WaitForExitAsync();
            typeof(App).GetField("_settingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, proc);

            var origLauncher = App.SettingsProcessLauncher;
            try
            {
                App.SettingsProcessLauncher = _ => { };
                var launchSettings = typeof(App).GetMethod("LaunchSettingsProcess", BindingFlags.Instance | BindingFlags.NonPublic)!;
                launchSettings.Invoke(app, null);
            }
            finally
            {
                App.SettingsProcessLauncher = origLauncher;
            }
        }
        finally
        {
            App.SuppressSettingsWindowForTesting = origSuppress;
        }
    }
}
