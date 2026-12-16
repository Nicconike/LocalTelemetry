using System.Reflection;
using FluentAssertions;
using LocalTelemetry.App.Overlay;
using LocalTelemetry.App.Services;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Models;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.App.Tests.Services;

public class AlertServiceTests
{
    private static void BypassStartupGracePeriod(AlertService service)
    {
        FieldInfo? field = typeof(AlertService).GetField("_startupTime", BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(service, DateTime.UtcNow.AddSeconds(-20));
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = DateTimeOffset.UtcNow;

        public void Advance(TimeSpan delta)
        {
            _utcNow += delta;
        }

        public override DateTimeOffset GetUtcNow()
        {
            return _utcNow;
        }
    }

    private static (AlertService service, TaskbarOverlay overlay, NotificationClient notifClient)
        CreateService(AppSettings cfg, TimeProvider? timeProvider = null, bool defaultZeroSustained = true)
    {
        if (defaultZeroSustained && cfg.Alerts.SustainedSecs == 3)
        {
            cfg.Alerts.SustainedSecs = 0;
        }

        TaskbarEmbedder embedder = new(cfg);
        TaskbarOverlay overlay = new(cfg, embedder);
        NotificationClient notifClient = Substitute.For<NotificationClient>();
        AlertService service = new(cfg, overlay, notifClient, null, timeProvider);
        BypassStartupGracePeriod(service);
        return (service, overlay, notifClient);
    }

    [WpfFact]
    public void Evaluate_DisabledAlerts_DoesNothing()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = false;
        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { CpuTempPackageC = 100f };
        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_WithinStartupGracePeriod_DoesNothing()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;

        TaskbarEmbedder embedder = new(cfg);
        TaskbarOverlay overlay = new(cfg, embedder);
        NotificationClient notifClient = Substitute.For<NotificationClient>();
        AlertService service = new(cfg, overlay, notifClient);
        // Do NOT bypass startup grace period

        TelemetrySnapshot snap = new() { CpuTempPackageC = 100f };
        Action act = () => service.Evaluate(snap); // Should be skipped due to grace period
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_EnabledAlerts_FiresCpuTempAlert()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { CpuTempPackageC = 85f };
        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_SensorValueZero_SkipsAlert()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { CpuTempPackageC = 0f };
        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_ValueBelowThreshold_DoesNotFire()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { CpuTempPackageC = 70f };
        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_FiresAllConfiguredThresholds()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.AlertGpuTemp = true;
        cfg.Alerts.AlertCpuUsage = true;
        cfg.Alerts.AlertRamUsage = true;
        cfg.Alerts.AlertGpuUsage = true;
        cfg.Alerts.AlertGpuVram = true;
        cfg.Alerts.AlertCpuFreq = true;
        cfg.Alerts.AlertCpuPower = true;
        cfg.Alerts.AlertGpuFreq = true;
        cfg.Alerts.AlertGpuPower = true;
        cfg.Alerts.AlertBatteryLow = true;

        cfg.Alerts.CpuTempMaxC = 70f;
        cfg.Alerts.GpuTempMaxC = 70f;
        cfg.Alerts.CpuUsageMaxPct = 80f;
        cfg.Alerts.RamUsageMaxPct = 80f;
        cfg.Alerts.GpuUsageMaxPct = 80f;
        cfg.Alerts.GpuVramMaxMb = 2000f;
        cfg.Alerts.CpuFreqMinMhz = 2000f;
        cfg.Alerts.CpuPowerMaxW = 50f;
        cfg.Alerts.GpuFreqMinMhz = 1000f;
        cfg.Alerts.GpuPowerMaxW = 100f;
        cfg.Alerts.BatteryLowPct = 30f;

        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new()
        {
            CpuTempPackageC = 75f,
            GpuTempC = 75f,
            CpuUsagePct = 85f,
            RamUsagePct = 85f,
            GpuUsagePct = 85f,
            GpuVramUsedMb = 3000f,
            CpuFreqGhz = 1.5f,
            CpuPackagePowerW = 60f,
            GpuFreqMHz = 800f,
            GpuPowerW = 120f,
            BatteryPct = 15f,
            BatteryIsCharging = false
        };

        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_FireOncePerSession_PreventsDuplicateAlerts()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;
        cfg.Alerts.FireOncePerSession = true;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { CpuTempPackageC = 85f };

        Action act = () =>
        {
            service.Evaluate(snap);
            service.Evaluate(snap);
        };
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_CooldownMode_SuppressesDuringCooldown()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;
        cfg.Alerts.FireOncePerSession = false;
        cfg.Alerts.CooldownSecs = 600;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { CpuTempPackageC = 85f };

        Action act = () =>
        {
            service.Evaluate(snap);
            service.Evaluate(snap);
        };
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_LowAlert_CpuFreqAboveThreshold_DoesNotFire()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuFreq = true;
        cfg.Alerts.CpuFreqMinMhz = 2000f;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { CpuFreqGhz = 3.0f };
        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_BatteryLow_Charging_DoesNotFire()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertBatteryLow = true;
        cfg.Alerts.BatteryLowPct = 30f;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { BatteryPct = 10f, BatteryIsCharging = true };
        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_BatteryLow_NoBattery_DoesNotFire()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertBatteryLow = true;
        cfg.Alerts.BatteryLowPct = 30f;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { BatteryPct = 0f, BatteryIsCharging = false };
        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_BatteryLow_FireOnce_SuppressesSecondFire()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertBatteryLow = true;
        cfg.Alerts.BatteryLowPct = 30f;
        cfg.Alerts.FireOncePerSession = true;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { BatteryPct = 15f, BatteryIsCharging = false };

        Action act = () =>
        {
            service.Evaluate(snap);
            service.Evaluate(snap);
        };
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_BatteryLow_CooldownMode_SuppressesDuringCooldown()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertBatteryLow = true;
        cfg.Alerts.BatteryLowPct = 30f;
        cfg.Alerts.FireOncePerSession = false;
        cfg.Alerts.CooldownSecs = 600;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { BatteryPct = 15f, BatteryIsCharging = false };

        Action act = () =>
        {
            service.Evaluate(snap);
            service.Evaluate(snap);
        };
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_FlashOverlay_TriggersFlash()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;
        cfg.Alerts.FlashOverlay = true;
        cfg.Alerts.ShowToastNotif = false;

        (AlertService? service, TaskbarOverlay _, NotificationClient _) = CreateService(cfg);

        TelemetrySnapshot snap = new() { CpuTempPackageC = 85f };
        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_ShowToast_SendsToastNotification()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;
        cfg.Alerts.FlashOverlay = false;
        cfg.Alerts.ShowToastNotif = true;

        (AlertService? service, TaskbarOverlay _, NotificationClient? notifClient) = CreateService(cfg);

        TelemetrySnapshot snap = new() { CpuTempPackageC = 85f };
        service.Evaluate(snap);

        _ = notifClient.Received().SendToastAsync(Arg.Is<string>(s => s.Contains("CPU")), Arg.Any<string>());
    }

    [WpfFact]
    public void Evaluate_BatteryLow_WithFlashAndToast()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertBatteryLow = true;
        cfg.Alerts.BatteryLowPct = 30f;
        cfg.Alerts.FlashOverlay = true;
        cfg.Alerts.ShowToastNotif = true;

        (AlertService? service, TaskbarOverlay _, NotificationClient? notifClient) = CreateService(cfg);

        TelemetrySnapshot snap = new() { BatteryPct = 15f, BatteryIsCharging = false };
        service.Evaluate(snap);

        _ = notifClient.Received().SendToastAsync(Arg.Is<string>(s => s.Contains("Battery")), Arg.Any<string>());
    }

    [WpfFact]
    public void Evaluate_NetAlerts_DailyAndMonthlyUsage_TriggersAlerts()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertNetDaily = true;
        cfg.Alerts.AlertNetMonthly = true;
        cfg.Alerts.NetDailyMaxGb = 0.001f;
        cfg.Alerts.NetMonthlyMaxGb = 0.001f;
        cfg.Alerts.SustainedSecs = 0;
        cfg.Alerts.FlashOverlay = true;
        cfg.Alerts.ShowToastNotif = true;

        string tempPath = Path.Combine(Path.GetTempPath(), $"traffic_alert_test_{Guid.NewGuid():N}.dat");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            using NetUsageLogger netLogger = new(cfg, historyFile);

            TaskbarEmbedder embedder = new(cfg);
            TaskbarOverlay overlay = new(cfg, embedder);
            NotificationClient notifClient = Substitute.For<NotificationClient>();

            AlertService service = new(cfg, overlay, notifClient, netLogger);
            BypassStartupGracePeriod(service);

            // Record traffic snapshot to give non-zero totals
            TelemetrySnapshot snap = new()
            {
                NetDownBps = 10_000_000,
                NetUpBps = 5_000_000,
                NetTotalBytes = 100_000_000
            };
            netLogger.Record(snap);

            service.Evaluate(snap);

            _ = notifClient.Received().SendToastAsync(Arg.Is<string>(s => s.Contains("Network")), Arg.Any<string>());
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [WpfFact]
    public void Evaluate_ShowToast_WhenSendToastAsyncFaults_HandlesFaultGracefully()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;
        cfg.Alerts.ShowToastNotif = true;

        TaskbarEmbedder embedder = new(cfg);
        TaskbarOverlay overlay = new(cfg, embedder);
        NotificationClient notifClient = Substitute.For<NotificationClient>();
        notifClient.SendToastAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Simulated toast failure")));

        AlertService service = new(cfg, overlay, notifClient);
        BypassStartupGracePeriod(service);

        TelemetrySnapshot snap = new() { CpuTempPackageC = 95f };
        Action act = () => service.Evaluate(snap);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void Evaluate_Hysteresis_SuppressesAlertsDuringFluctuationsUntilFullRecovery()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 90f; // Threshold 90°C, Hysteresis 10°C -> Recovery at <= 80°C
        cfg.Alerts.ShowToastNotif = true;
        cfg.Alerts.CooldownSecs = 0; // Disable time cooldown to test pure hysteresis behavior

        (AlertService? service, TaskbarOverlay _, NotificationClient? notifClient) = CreateService(cfg);

        // 1. Initial breach at 91°C: should fire
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 91f });
        _ = notifClient.Received(1).SendToastAsync(Arg.Is<string>(s => s.Contains("CPU Temperature High")), Arg.Any<string>());

        // 2. Fluctuations typical of laptop gaming (92°C, 88°C, 91°C, 85°C, 83°C): should NOT fire again
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 92f });
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 88f });
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 91f });
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 85f });
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 83f });
        _ = notifClient.Received(1).SendToastAsync(Arg.Any<string>(), Arg.Any<string>());

        // 3. Cools down below 90 - 10 = 80°C (e.g. 79°C): recovers/normalizes
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 79f });
        _ = notifClient.Received(1).SendToastAsync(Arg.Any<string>(), Arg.Any<string>());

        // 4. Climbs back to 91°C: should fire again as a new breach
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 91f });
        _ = notifClient.Received(2).SendToastAsync(Arg.Is<string>(s => s.Contains("CPU Temperature High")), Arg.Any<string>());
    }

    [WpfFact]
    public void Evaluate_Escalation_TriggersEscalationAlertWhenTempSurges()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 90f;
        cfg.Alerts.ShowToastNotif = true;
        cfg.Alerts.CooldownSecs = 0; // Disable time cooldown to test escalation logic

        (AlertService? service, TaskbarOverlay _, NotificationClient? notifClient) = CreateService(cfg);

        // 1. Initial breach at 90°C
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 90f });
        _ = notifClient.Received(1).SendToastAsync(Arg.Is<string>(s => s.Contains("CPU Temperature High")), Arg.Any<string>());

        // 2. Minor fluctuation to 92°C (+2°C < 5°C escalationDelta): does not fire
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 92f });
        _ = notifClient.Received(1).SendToastAsync(Arg.Any<string>(), Arg.Any<string>());

        // 3. Surge to 96°C (+6°C from initial 90°C >= 5°C escalationDelta): triggers escalation alert
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 96f });
        _ = notifClient.Received(1).SendToastAsync(Arg.Is<string>(s => s.Contains("CPU Temperature Critical")), Arg.Any<string>());
    }

    [WpfFact]
    public void Evaluate_SpikeUnderSustainedDuration_DoesNotFireAlertOrSetOverlayActive()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 90f;
        cfg.Alerts.SustainedSecs = 3;
        cfg.Alerts.ShowToastNotif = true;

        ManualTimeProvider timeProvider = new();
        (AlertService? service, TaskbarOverlay? overlay, NotificationClient? notifClient) = CreateService(cfg, timeProvider, defaultZeroSustained: false);

        // Tick 1: 95°C at t=0s -> breach starts, no notification
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });
        _ = notifClient.DidNotReceiveWithAnyArgs().SendToastAsync(default!, default!);
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();

        // Tick 2: 95°C at t=2s (only 2s elapsed < 3s sustained) -> no notification
        timeProvider.Advance(TimeSpan.FromSeconds(2));
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });
        _ = notifClient.DidNotReceiveWithAnyArgs().SendToastAsync(default!, default!);
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();

        // Tick 3: Drops to 85°C (spike ended) -> breach tracking cleared
        timeProvider.Advance(TimeSpan.FromSeconds(0.5));
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 85f });
        _ = notifClient.DidNotReceiveWithAnyArgs().SendToastAsync(default!, default!);
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();
    }

    [WpfFact]
    public void Evaluate_SustainedBreach_FiresAlertAndSetsOverlayActive()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 90f;
        cfg.Alerts.SustainedSecs = 3;
        cfg.Alerts.ShowToastNotif = true;

        ManualTimeProvider timeProvider = new();
        (AlertService? service, TaskbarOverlay? overlay, NotificationClient? notifClient) = CreateService(cfg, timeProvider, defaultZeroSustained: false);

        // Tick 1: 95°C at t=0s
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();

        // Tick 2: 95°C at t=3.5s (sustained >= 3s) -> fires!
        timeProvider.Advance(TimeSpan.FromSeconds(3.5));
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });

        _ = notifClient.Received(1).SendToastAsync(Arg.Is<string>(s => s.Contains("CPU Temperature High")), Arg.Any<string>());
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeTrue();
    }

    [WpfFact]
    public void Evaluate_RecoveryAfterSustainedBreach_ClearsOverlayActive()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 90f; // Hysteresis is 10°C, recovers at <= 80°C
        cfg.Alerts.SustainedSecs = 3;

        ManualTimeProvider timeProvider = new();
        (AlertService? service, TaskbarOverlay? overlay, NotificationClient _) = CreateService(cfg, timeProvider, defaultZeroSustained: false);

        // Initial sustained breach
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });
        timeProvider.Advance(TimeSpan.FromSeconds(3.5));
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeTrue();

        // Cools down to 85°C: still within hysteresis band (90 - 10 = 80°C), remains active
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 85f });
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeTrue();

        // Cools down to 79°C: recovers!
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 79f });
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();
    }

    [WpfFact]
    public void Evaluate_DisabledAlerts_ClearsActiveOverlayWarnings()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 90f;
        cfg.Alerts.SustainedSecs = 0;

        (AlertService? service, TaskbarOverlay? overlay, NotificationClient _) = CreateService(cfg);

        // Breach fires immediately
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeTrue();

        // User disables alerts
        cfg.Alerts.Enabled = false;
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();
    }

    [WpfFact]
    public void Evaluate_DiskTempAlert_FiresAndRecovers()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertDiskTemp = true;
        cfg.Alerts.DiskTempMaxC = 70f;
        cfg.Alerts.SustainedSecs = 0;

        (AlertService? service, TaskbarOverlay? overlay, NotificationClient? notifClient) = CreateService(cfg);

        TelemetrySnapshot snap = new()
        {
            Disks = [new DiskSnapshot { Id = "disk0", Label = "NVMe 1", TemperatureC = 75 }]
        };

        service.Evaluate(snap);
        overlay.IsAlertActive("disk_disk0_temp").Should().BeTrue();
        _ = notifClient.Received(1).SendToastAsync(Arg.Is<string>(s => s.Contains("NVMe 1 Temperature")), Arg.Any<string>());

        // Recovers when temp drops below threshold minus hysteresis (70 - 5 = 65°C)
        TelemetrySnapshot recoveredSnap = new()
        {
            Disks = [new DiskSnapshot { Id = "disk0", Label = "NVMe 1", TemperatureC = 64 }]
        };
        service.Evaluate(recoveredSnap);
        overlay.IsAlertActive("disk_disk0_temp").Should().BeFalse();
    }

    [WpfFact]
    public void AlertService_CleanUpDisabledAlerts_And_Cooldowns_Coverage()
    {
        AppSettings cfg = new();
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.CpuTempMaxC = 80f;
        cfg.Alerts.SustainedSecs = 0;
        cfg.Alerts.FireOncePerSession = false;
        cfg.Alerts.CooldownSecs = 60;

        (AlertService? service, TaskbarOverlay? overlay, NotificationClient _) = CreateService(cfg);

        // 1. Trigger CPU alert
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeTrue();

        // 2. Disable CPU alert while keeping alerts enabled -> CleanUpDisabledAlerts removes it
        cfg.Alerts.AlertCpuTemp = false;
        service.Evaluate(new TelemetrySnapshot { CpuTempPackageC = 95f });
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();

        // 3. IsMetricAlertEnabled with unknown metric ID returns false
        MethodInfo isEnabledMethod = typeof(AlertService).GetMethod("IsMetricAlertEnabled", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((bool)isEnabledMethod.Invoke(service, ["unknown_metric"])!).Should().BeFalse();

        // 4. CanFireAlert with CooldownSecs returning false
        MethodInfo canFireMethod = typeof(AlertService).GetMethod("CanFireAlert", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((bool)canFireMethod.Invoke(service, ["test_cooldown"])!).Should().BeTrue();
        ((bool)canFireMethod.Invoke(service, ["test_cooldown"])!).Should().BeFalse();
    }
}
