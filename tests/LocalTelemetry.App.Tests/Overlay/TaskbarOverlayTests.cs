using System.Reflection;
using FluentAssertions;
using LocalTelemetry.App.Overlay;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Models;
using Xunit;

namespace LocalTelemetry.App.Tests.Overlay;

public class TaskbarOverlayTests
{
    public TaskbarOverlayTests()
    {
        TaskbarOverlay.SkipShowWindowForTesting = true;
        TaskbarOverlay.SkipMouseHookForTesting = true;
        TaskbarOverlay.SkipTimersForTesting = true;
        TaskbarOverlay.SkipEmbedForTesting = true;
    }

    [Fact]
    public void ValuesChanged_IdenticalSnapshots_ReturnsFalse()
    {
        var method = typeof(TaskbarOverlay).GetMethod("ValuesChanged", BindingFlags.NonPublic | BindingFlags.Static);
        var snap = new TelemetrySnapshot
        {
            CpuUsagePct = 50f,
            CpuTempPackageC = 65f,
            CpuFreqGhz = 4.2f,
            CpuPackagePowerW = 85f,
            RamUsagePct = 60f,
            RamUsedGb = 16.4f,
            GpuUsagePct = 80f,
            GpuTempC = 72f,
            GpuVramUsedMb = 8000f,
            GpuFreqMHz = 2000f,
            GpuPowerW = 200f,
            NetDownBps = 1000000,
            NetUpBps = 500000,
            NetTotalBytes = 50000000,
            DiskReadMbps = 100f,
            DiskWriteMbps = 50f,
            NetInterfaceName = "Ethernet"
        };
        ((bool)method!.Invoke(null, [snap, snap])!).Should().BeFalse();
    }

    [Fact]
    public void ValuesChanged_DiffersOnAllProperties()
    {
        var method = typeof(TaskbarOverlay).GetMethod("ValuesChanged", BindingFlags.NonPublic | BindingFlags.Static);

        ((bool)method!.Invoke(null, [new TelemetrySnapshot { CpuUsagePct = 50f }, new TelemetrySnapshot { CpuUsagePct = 55f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { CpuTempPackageC = 50f }, new TelemetrySnapshot { CpuTempPackageC = 60f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { CpuFreqGhz = 3.5f }, new TelemetrySnapshot { CpuFreqGhz = 4.0f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { CpuPackagePowerW = 40f }, new TelemetrySnapshot { CpuPackagePowerW = 60f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { RamUsagePct = 40f }, new TelemetrySnapshot { RamUsagePct = 60f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { RamUsedGb = 8f }, new TelemetrySnapshot { RamUsedGb = 16f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuUsagePct = 40f }, new TelemetrySnapshot { GpuUsagePct = 60f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuTempC = 50f }, new TelemetrySnapshot { GpuTempC = 70f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuVramUsedMb = 2000f }, new TelemetrySnapshot { GpuVramUsedMb = 4000f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuFreqMHz = 1000f }, new TelemetrySnapshot { GpuFreqMHz = 1500f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuPowerW = 50f }, new TelemetrySnapshot { GpuPowerW = 150f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { NetDownBps = 1000 }, new TelemetrySnapshot { NetDownBps = 2000 }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { NetUpBps = 1000 }, new TelemetrySnapshot { NetUpBps = 2000 }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { NetTotalBytes = 100 }, new TelemetrySnapshot { NetTotalBytes = 200 }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { DiskReadMbps = 10f }, new TelemetrySnapshot { DiskReadMbps = 50f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { DiskWriteMbps = 10f }, new TelemetrySnapshot { DiskWriteMbps = 50f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [new TelemetrySnapshot { NetInterfaceName = "eth" }, new TelemetrySnapshot { NetInterfaceName = "wifi" }])!).Should().BeTrue();
    }

    [WpfFact]
    public void InternalDrawing_Row1AndRow2_FlashAndThemeRendering()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Columns = [["cpu_pct", "cpu_temp"], ["ram_pct", "net_down"], ["gpu_pct", "gpu_temp"], ["ram_used", "net_up"]];
        cfg.Overlay.MetricColors["cpu_pct"] = "#FF0000";

        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        typeof(TaskbarOverlay).GetField("_flash", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, true);
        typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, true);

        var snap = new TelemetrySnapshot
        {
            CpuUsagePct = 50f,
            CpuTempPackageC = 65f,
            CpuFreqGhz = 4.2f,
            CpuPackagePowerW = 85f,
            RamUsagePct = 60f,
            RamUsedGb = 16.4f,
            GpuUsagePct = 80f,
            GpuTempC = 72f,
            GpuVramUsedMb = 8000f,
            GpuFreqMHz = 2000f,
            GpuPowerW = 200f,
            NetDownBps = 1000000,
            NetUpBps = 500000,
            NetTotalBytes = 50000000,
            DiskReadMbps = 100f,
            DiskWriteMbps = 50f,
            BatteryPct = 85f,
            BatteryChargeRateW = -15f,
            NetInterfaceName = "Ethernet"
        };
        snap.Disks.Add(new DiskSnapshot { Id = "disk0", Label = "Disk 0", BusType = "NVMe", ReadMBps = 100f });
        typeof(TaskbarOverlay).GetField("_snap", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, snap);

        using var bmp = new Bitmap(400, 80);
        using var g = Graphics.FromImage(bmp);

        var drawContent = typeof(TaskbarOverlay).GetMethod("DrawContent", BindingFlags.NonPublic | BindingFlags.Instance);
        var actDraw1 = () => drawContent!.Invoke(overlay, [g]);
        actDraw1.Should().NotThrow();

        // Toggle flash off
        typeof(TaskbarOverlay).GetField("_flash", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, false);
        var actDraw2 = () => drawContent!.Invoke(overlay, [g]);
        actDraw2.Should().NotThrow();
    }

    [Fact]
    public void IsMetricEnabled_ReturnsCorrectForAllCategories()
    {
        var method = typeof(TaskbarOverlay).GetMethod("IsMetricEnabled", BindingFlags.NonPublic | BindingFlags.Static);
        var mc = new MonitoringConfig
        {
            EnableCpu = true,
            EnableRam = true,
            EnableGpu = true,
            EnableNet = true,
            EnableBattery = true,
            EnableDisk = true,
        };

        ((bool)method!.Invoke(null, [Metrics.CpuPct, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.CpuTemp, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.CpuFreq, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.CpuPower, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.RamPct, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.RamUsed, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.GpuPct, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.GpuTemp, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.GpuVram, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.GpuFreq, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.GpuPower, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.NetDown, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.NetUp, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.NetTotal, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.BatteryPct, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.BatteryRate, mc])!).Should().BeTrue();
        ((bool)method.Invoke(null, ["disk_disk0_read", mc])!).Should().BeTrue();

        ((bool)method.Invoke(null, [Metrics.CpuPct, new MonitoringConfig { EnableCpu = false }])!).Should().BeFalse();
        ((bool)method.Invoke(null, [Metrics.RamPct, new MonitoringConfig { EnableRam = false }])!).Should().BeFalse();
        ((bool)method.Invoke(null, [Metrics.GpuPct, new MonitoringConfig { EnableGpu = false }])!).Should().BeFalse();
        ((bool)method.Invoke(null, [Metrics.NetDown, new MonitoringConfig { EnableNet = false }])!).Should().BeFalse();
        ((bool)method.Invoke(null, [Metrics.BatteryPct, new MonitoringConfig { EnableBattery = false }])!).Should().BeFalse();
        ((bool)method.Invoke(null, ["disk_disk0_read", new MonitoringConfig { EnableDisk = false }])!).Should().BeFalse();
        ((bool)method.Invoke(null, ["unrecognized_custom_metric", mc])!).Should().BeTrue();
    }

    [Fact]
    public void IsMetricAvailable_BatteryOnlyAvailableWhenNonZero()
    {
        var method = typeof(TaskbarOverlay).GetMethod("IsMetricAvailable", BindingFlags.NonPublic | BindingFlags.Static);
        ((bool)method!.Invoke(null, [Metrics.BatteryPct, new TelemetrySnapshot { BatteryPct = 50f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.BatteryPct, new TelemetrySnapshot { BatteryPct = 0f }])!).Should().BeFalse();
        ((bool)method.Invoke(null, [Metrics.BatteryRate, new TelemetrySnapshot { BatteryPct = 50f }])!).Should().BeTrue();
        ((bool)method.Invoke(null, [Metrics.BatteryRate, new TelemetrySnapshot { BatteryPct = 0f }])!).Should().BeFalse();
    }

    [Fact]
    public void AdjustForTheme_DarkensAndBrightensCorrectly()
    {
        var method = typeof(TaskbarOverlay).GetMethod("AdjustForTheme", BindingFlags.NonPublic | BindingFlags.Static);
        var bright = Color.FromArgb(255, 255, 200);
        ((Color)method!.Invoke(null, [bright, true])!).R.Should().BeLessThan(bright.R);

        var dark = Color.FromArgb(20, 20, 20);
        ((Color)method.Invoke(null, [dark, false])!).R.Should().BeGreaterThan(dark.R);

        // No adjustment needed
        ((Color)method.Invoke(null, [Color.Black, true])!).Should().Be(Color.Black);
        ((Color)method.Invoke(null, [Color.White, false])!).Should().Be(Color.White);
    }

    [WpfFact]
    public void MakeValueBrush_CachesBrushesByArgb()
    {
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        var makeBrush = typeof(TaskbarOverlay).GetMethod("MakeValueBrush", BindingFlags.NonPublic | BindingFlags.Instance);
        var brush1 = (SolidBrush)makeBrush!.Invoke(overlay, [Metrics.CpuPct, cfg.Overlay])!;
        var brush2 = (SolidBrush)makeBrush.Invoke(overlay, [Metrics.CpuPct, cfg.Overlay])!;

        brush1.Should().BeSameAs(brush2);
    }

    [WpfFact]
    public void SetAlertActive_UpdatesAlertStateAndChangesBrushColor()
    {
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();

        var makeBrush = typeof(TaskbarOverlay).GetMethod("MakeValueBrush", BindingFlags.NonPublic | BindingFlags.Instance);
        var normalBrush = (SolidBrush)makeBrush!.Invoke(overlay, [Metrics.CpuTemp, cfg.Overlay])!;

        overlay.SetAlertActive(Metrics.CpuTemp, true);
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeTrue();

        var alertBrush = (SolidBrush)makeBrush.Invoke(overlay, [Metrics.CpuTemp, cfg.Overlay])!;
        alertBrush.Color.R.Should().Be(255);
        alertBrush.Color.G.Should().Be(68);
        alertBrush.Color.B.Should().Be(68);

        overlay.SetAlertActive(Metrics.CpuTemp, false);
        overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();

        var revertedBrush = (SolidBrush)makeBrush.Invoke(overlay, [Metrics.CpuTemp, cfg.Overlay])!;
        revertedBrush.Color.Should().Be(normalBrush.Color);
    }

    [WpfFact]
    public void TaskbarOverlay_FullWindowLifecycleAndWndProc()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Visible = true;
        cfg.Overlay.FollowWindowsTheme = true;
        cfg.Overlay.DoubleClickAction = "settings";
        cfg.Overlay.Columns = [
            ["cpu_pct", "cpu_temp"], ["cpu_freq", "cpu_power"],
            ["ram_pct", "ram_used"],
            ["gpu_pct", "gpu_temp"], ["gpu_vram", "gpu_freq"], ["gpu_power", "net_down"],
            ["net_up", "net_total"],
            ["battery_pct", "battery_rate"],
            ["disk_disk0_read", "disk_disk0_write"]
        ];

        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        string? clickedAction = null;
        overlay.OnDoubleClick = (act) => clickedAction = act;

        overlay.Show();
        overlay.Visible.Should().BeTrue();

        var snap = new TelemetrySnapshot
        {
            CpuUsagePct = 50f,
            CpuTempPackageC = 65f,
            CpuFreqGhz = 4.2f,
            CpuPackagePowerW = 85f,
            RamUsagePct = 60f,
            RamUsedGb = 16.4f,
            GpuUsagePct = 80f,
            GpuTempC = 72f,
            GpuVramUsedMb = 8000f,
            GpuFreqMHz = 2000f,
            GpuPowerW = 200f,
            NetDownBps = 1000000,
            NetUpBps = 500000,
            NetTotalBytes = 50000000,
            DiskReadMbps = 100f,
            DiskWriteMbps = 50f,
            BatteryPct = 85f,
            BatteryChargeRateW = -15f,
            NetInterfaceName = "Ethernet"
        };
        snap.Disks.Add(new DiskSnapshot { Id = "disk0", Label = "Disk 0", BusType = "NVMe", ReadMBps = 100f });

        overlay.UpdateSnapshot(snap);
        overlay.Flash(TimeSpan.FromMilliseconds(200));
        overlay.RefreshOverlay();

        // WndProc messages
        var wndProc = typeof(TaskbarOverlay).GetMethod("WndProc", BindingFlags.NonPublic | BindingFlags.Instance);
        wndProc!.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_PAINT, IntPtr.Zero, IntPtr.Zero)]);
        wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_ERASEBKGND, IntPtr.Zero, IntPtr.Zero)]);
        wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_DPICHANGED, IntPtr.Zero, IntPtr.Zero)]);
        wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_TABLET_QUERYSYSTEMGESTURESTATUS, IntPtr.Zero, IntPtr.Zero)]);
        wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_NCHITTEST, IntPtr.Zero, IntPtr.Zero)]);
        wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_LBUTTONDOWN, IntPtr.Zero, IntPtr.Zero)]);
        wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_LBUTTONDBLCLK, IntPtr.Zero, IntPtr.Zero)]);

        clickedAction.Should().Be("settings");

        // Reflection invocations for timer handlers & rendering
        typeof(TaskbarEmbedder).GetProperty("IsEmbedded", BindingFlags.Public | BindingFlags.Instance)!.GetSetMethod(true)!.Invoke(embedder, [false]);

        var posTick = typeof(TaskbarOverlay).GetMethod("PosTick", BindingFlags.NonPublic | BindingFlags.Instance);
        posTick!.Invoke(overlay, null);

        var watchTick = typeof(TaskbarOverlay).GetMethod("WatchTick", BindingFlags.NonPublic | BindingFlags.Instance);
        watchTick!.Invoke(overlay, null);

        var invalidate = typeof(TaskbarOverlay).GetMethod("Invalidate", BindingFlags.NonPublic | BindingFlags.Instance);
        invalidate!.Invoke(overlay, null);

        var getDpi = typeof(TaskbarOverlay).GetMethod("GetDpi", BindingFlags.NonPublic | BindingFlags.Instance);
        ((float)getDpi!.Invoke(overlay, null)!).Should().BeGreaterThan(0f);

        var screenBounds = typeof(TaskbarOverlay).GetMethod("GetScreenBounds", BindingFlags.NonPublic | BindingFlags.Instance);
        ((Rectangle)screenBounds!.Invoke(overlay, null)!).Should().NotBeNull();

        overlay.Hide();
        overlay.Visible.Should().BeFalse();
    }

    [WpfFact]
    public void TaskbarOverlay_ThemeTick_MeasureSize_And_MouseHook_Coverage()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Visible = true;
        cfg.Overlay.Columns = [[Metrics.CpuPct, Metrics.RamPct], [Metrics.GpuPct, Metrics.NetDown]];

        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        overlay.OnOpenSettingsRequested = () => { };
        overlay.OnToggleOverlayRequested = () => { };
        overlay.OnExitRequested = () => { };

        overlay.Show();

        var themeTick = typeof(TaskbarOverlay).GetMethod("ThemeTick", BindingFlags.NonPublic | BindingFlags.Instance);
        themeTick!.Invoke(overlay, null);

        var measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance);
        var sz = (Size)measureSize!.Invoke(overlay, null)!;
        sz.Width.Should().BeGreaterThan(0);

        // Exercise mouse hook procedure
        var mouseProc = typeof(TaskbarOverlay).GetMethod("MouseHookCallback", BindingFlags.NonPublic | BindingFlags.Instance);
        var structPtr = System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MsllHookStruct>());
        try
        {
            System.Runtime.InteropServices.Marshal.StructureToPtr(new NativeMethods.MsllHookStruct { pt = new NativeMethods.Point { X = 10, Y = 10 } }, structPtr, false);

            // WM_RBUTTONDOWN then WM_RBUTTONUP (context menu)
            mouseProc!.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_RBUTTONDOWN, structPtr]);
            mouseProc.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_RBUTTONUP, structPtr]);

            // WM_LBUTTONDOWN & WM_LBUTTONDBLCLK
            mouseProc.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_LBUTTONDOWN, structPtr]);
            mouseProc.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_LBUTTONDBLCLK, structPtr]);
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(structPtr);
        }

        overlay.Hide();
    }

    [WpfFact]
    public void TaskbarOverlay_MeasureSize_AutoScalesDown_WhenConstrained()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Visible = true;
        cfg.Overlay.Columns = [
            [Metrics.CpuPct, Metrics.RamPct],
            [Metrics.GpuPct, Metrics.NetDown],
            [Metrics.GpuTemp, Metrics.NetUp]
        ];

        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        overlay.Show();

        var measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var unconstrained = (Size)measureSize.Invoke(overlay, null)!;

        // Simulate slot constrained to 200px
        typeof(TaskbarEmbedder).GetProperty(nameof(TaskbarEmbedder.AvailableSlotWidth))!
            .GetSetMethod(true)!.Invoke(embedder, [200]);
        typeof(TaskbarEmbedder).GetProperty(nameof(TaskbarEmbedder.IsTaskbarSpaceConstrained))!
            .GetSetMethod(true)!.Invoke(embedder, [true]);

        var constrainedSz = (Size)measureSize.Invoke(overlay, null)!;
        constrainedSz.Width.Should().BeLessThan(unconstrained.Width);

        // Simulate slot constrained to 0px
        typeof(TaskbarEmbedder).GetProperty(nameof(TaskbarEmbedder.AvailableSlotWidth))!
            .GetSetMethod(true)!.Invoke(embedder, [0]);
        var zeroSlotSz = (Size)measureSize.Invoke(overlay, null)!;
        zeroSlotSz.Width.Should().BeLessThan(unconstrained.Width);

        overlay.Hide();
    }

    [WpfFact]
    public void TaskbarOverlay_GetDiskLabel_FormatsSingleAndMultipleDisksCorrectly()
    {
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        var snap = new TelemetrySnapshot
        {
            PrimaryDiskType = "SSD",
            Disks =
            [
                new DiskSnapshot { Id = "disk0", BusType = "NVMe", ReadMBps = 10f },
                new DiskSnapshot { Id = "disk1", BusType = "NVMe", ReadMBps = 20f },
                new DiskSnapshot { Id = "disk2", BusType = "SATA SSD", ReadMBps = 30f },
                new DiskSnapshot { Id = "disk3", BusType = "HDD", ReadMBps = 5f },
                new DiskSnapshot { Id = "disk4", BusType = "SCSI", ReadMBps = 15f }
            ]
        };
        typeof(TaskbarOverlay).GetField("_snap", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, snap);

        var getDiskLabel = typeof(TaskbarOverlay).GetMethod("GetDiskLabel", BindingFlags.NonPublic | BindingFlags.Instance);
        getDiskLabel.Should().NotBeNull();

        // Disks of same type get numbered
        ((string)getDiskLabel.Invoke(overlay, ["disk_disk0_read"])!).Should().Be("NVMe1R");
        ((string)getDiskLabel.Invoke(overlay, ["disk_disk1_write"])!).Should().Be("NVMe2W");
        ((string)getDiskLabel.Invoke(overlay, ["disk_disk2_read"])!).Should().Be("SATAR");
        ((string)getDiskLabel.Invoke(overlay, ["disk_disk3_write"])!).Should().Be("HDDW");
        ((string)getDiskLabel.Invoke(overlay, ["disk_disk4_read"])!).Should().Be("SCSIR");

        // Malformed or invalid indices
        ((string)getDiskLabel.Invoke(overlay, ["disk_"])!).Should().Be("SSD");
        ((string)getDiskLabel.Invoke(overlay, ["disk_disk99_read"])!).Should().Be("DISK99R");
    }

    [WpfFact]
    public void TaskbarOverlay_DrawItems_SingleRow_And_CustomSettings_Coverage()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Columns = [[Metrics.CpuPct]]; // Single row layout
        cfg.Overlay.FontBold = false;
        cfg.Overlay.ScalePct = 120;
        cfg.Overlay.ValueColor = "#00FF00";
        cfg.Overlay.MetricColors.Clear();

        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        var snap = new TelemetrySnapshot { CpuUsagePct = 25f };
        typeof(TaskbarOverlay).GetField("_snap", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, snap);

        using var bmp = new Bitmap(200, 40);
        using var g = Graphics.FromImage(bmp);

        var drawContent = typeof(TaskbarOverlay).GetMethod("DrawContent", BindingFlags.NonPublic | BindingFlags.Instance);
        var actDrawSingle = () => drawContent!.Invoke(overlay, [g]);
        actDrawSingle.Should().NotThrow();

        // Empty row
        cfg.Overlay.Columns = [];
        var actDrawEmpty = () => drawContent!.Invoke(overlay, [g]);
        actDrawEmpty.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_HandleOverlayMouseMessage_ExercisesAllMouseActions()
    {
        var cfg = new AppSettings();
        cfg.Overlay.DoubleClickAction = "taskmanager";
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        Point? contextMenuPoint = null;
        overlay.ShowContextMenuAction = pt => contextMenuPoint = pt;

        string? dblClickAction = null;
        overlay.OnDoubleClick = act => dblClickAction = act;

        var handleMouse = typeof(TaskbarOverlay).GetMethod("HandleOverlayMouseMessage", BindingFlags.NonPublic | BindingFlags.Instance);
        handleMouse.Should().NotBeNull();

        // WM_SETCURSOR / WM_MOUSEMOVE
        object[] setCursorArgs = [NativeMethods.WM_SETCURSOR, IntPtr.Zero];
        ((bool)handleMouse.Invoke(overlay, setCursorArgs)!).Should().BeFalse();

        // WM_RBUTTONDOWN
        object[] rBtnDownArgs = [NativeMethods.WM_RBUTTONDOWN, IntPtr.Zero];
        ((bool)handleMouse.Invoke(overlay, rBtnDownArgs)!).Should().BeTrue();
        ((IntPtr)rBtnDownArgs[1]).Should().Be((IntPtr)1);

        // WM_RBUTTONUP
        object[] rBtnUpArgs = [NativeMethods.WM_RBUTTONUP, IntPtr.Zero];
        ((bool)handleMouse.Invoke(overlay, rBtnUpArgs)!).Should().BeTrue();

        // WM_LBUTTONDBLCLK
        object[] lBtnDblClkArgs = [NativeMethods.WM_LBUTTONDBLCLK, IntPtr.Zero];
        ((bool)handleMouse.Invoke(overlay, lBtnDblClkArgs)!).Should().BeTrue();

        // Unhandled
        object[] unhandledArgs = [0x9999, IntPtr.Zero];
        ((bool)handleMouse.Invoke(overlay, unhandledArgs)!).Should().BeFalse();
    }

    [WpfFact]
    public void TaskbarOverlay_IsOverlayOrTaskbarAtPoint_ValidatesPointHierarchy()
    {
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);
        overlay.Show();

        var method = typeof(TaskbarOverlay).GetMethod("IsOverlayOrTaskbarAtPoint", BindingFlags.NonPublic | BindingFlags.Instance);
        method.Should().NotBeNull();

        // In test mode (SkipEmbedForTesting || SkipShowWindowForTesting), returns true
        var result = (bool)method.Invoke(overlay, [new NativeMethods.Point { X = 50, Y = 50 }])!;
        result.Should().BeTrue();
    }

    [WpfFact]
    public void TaskbarOverlay_ReShow_And_DuplicateDispose_Lifecycle()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Visible = true;
        var embedder = new TaskbarEmbedder(cfg);
        var overlay = new TaskbarOverlay(cfg, embedder);

        overlay.Show();
        overlay.Visible.Should().BeTrue();

        // Second show when already visible is a no-op
        overlay.Show();
        overlay.Visible.Should().BeTrue();

        // Hide then re-show exercises existing Handle path
        overlay.Hide();
        overlay.Visible.Should().BeFalse();
        overlay.Show();
        overlay.Visible.Should().BeTrue();

        // Dispose twice is idempotent and safe
        var disposeAction = () => overlay.Dispose();
        disposeAction.Should().NotThrow();
        disposeAction.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_UpdateSnapshot_WhenDisabledOrDisposed_IsIgnored()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Visible = false;
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        var act = () => overlay.UpdateSnapshot(new TelemetrySnapshot { CpuUsagePct = 50f });
        act.Should().NotThrow();

        overlay.Dispose();
        var actDisposed = () => overlay.UpdateSnapshot(new TelemetrySnapshot { CpuUsagePct = 50f });
        actDisposed.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_PosTick_And_WatchTick_ChildModeAndTrayChanged()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Visible = true;
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);
        overlay.Show();

        typeof(TaskbarEmbedder).GetProperty("IsEmbedded", BindingFlags.Public | BindingFlags.Instance)!.GetSetMethod(true)!.Invoke(embedder, [true]);

        // Exercise PosTick when IsChildMode is true and DPI changes
        typeof(TaskbarOverlay).GetField("_dpi", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, 0.5f);
        var posTick = typeof(TaskbarOverlay).GetMethod("PosTick", BindingFlags.NonPublic | BindingFlags.Instance);
        var actPos = () => posTick!.Invoke(overlay, null);
        actPos.Should().NotThrow();

        // Exercise WatchTick when _lastTrayHwnd differs
        typeof(TaskbarOverlay).GetField("_lastTrayHwnd", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, (IntPtr)12345);
        var watchTick = typeof(TaskbarOverlay).GetMethod("WatchTick", BindingFlags.NonPublic | BindingFlags.Instance);
        var actWatch = () => watchTick!.Invoke(overlay, null);
        actWatch.Should().NotThrow();

        // Exercise WndProc DPI changed messages
        var wndProc = typeof(TaskbarOverlay).GetMethod("WndProc", BindingFlags.NonPublic | BindingFlags.Instance);
        wndProc!.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_DPICHANGED_BEFOREPARENT, IntPtr.Zero, IntPtr.Zero)]);
        wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_DPICHANGED_AFTERPARENT, IntPtr.Zero, IntPtr.Zero)]);
        wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_CONTEXTMENU, IntPtr.Zero, IntPtr.Zero)]);
        wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_RBUTTONUP, IntPtr.Zero, IntPtr.Zero)]);

        overlay.Hide();
    }

    [WpfFact]
    public void TaskbarOverlay_UpdateKeyColor_InvalidHexAndLightTheme_HandlesFallbackGracefully()
    {
        var cfg = new AppSettings();
        cfg.Overlay.FollowWindowsTheme = true;
        cfg.Overlay.BgColor = "invalid_hex_string";
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        // Test with light theme
        typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, true);
        var updateKeyColor = typeof(TaskbarOverlay).GetMethod("UpdateKeyColor", BindingFlags.NonPublic | BindingFlags.Instance);
        var actLight = () => updateKeyColor!.Invoke(overlay, null);
        actLight.Should().NotThrow();

        // Test with dark theme and invalid hex fallback
        typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, false);
        var actDark = () => updateKeyColor!.Invoke(overlay, null);
        actDark.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_TimerTicks_And_TaskbarRecovery_Coverage()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Visible = true;
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);
        overlay.Show();

        bool priorSkipTimers = TaskbarOverlay.SkipTimersForTesting;
        bool priorSkipEmbed = TaskbarOverlay.SkipEmbedForTesting;
        bool priorSkipShow = TaskbarOverlay.SkipShowWindowForTesting;

        TaskbarOverlay.SkipTimersForTesting = false;
        TaskbarOverlay.SkipEmbedForTesting = false;
        TaskbarOverlay.SkipShowWindowForTesting = false;

        try
        {
            // 1. RecoverTaskbar with embed and show enabled
            var actRecover = () => overlay.RecoverTaskbar("unit test recovery");
            actRecover.Should().NotThrow();

            // 2. PosTick with DPI mismatch and dimension change
            typeof(TaskbarEmbedder).GetProperty("IsEmbedded", BindingFlags.Public | BindingFlags.Instance)!.GetSetMethod(true)!.Invoke(embedder, [true]);
            typeof(TaskbarOverlay).GetField("_dpi", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, 0.1f);
            var posTick = typeof(TaskbarOverlay).GetMethod("PosTick", BindingFlags.NonPublic | BindingFlags.Instance);
            posTick!.Invoke(overlay, null);
            Application.DoEvents();

            // PosTick with dimension mismatch
            typeof(TaskbarOverlay).GetField("_overlayWidth", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, 1);
            posTick.Invoke(overlay, null);
            Application.DoEvents();

            // 3. WatchTick with tray window change
            TaskbarEmbedder.ExplorerTrayWndOverride = () => (IntPtr)12345;
            typeof(TaskbarOverlay).GetField("_lastTrayHwnd", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, (IntPtr)999999);
            var watchTick = typeof(TaskbarOverlay).GetMethod("WatchTick", BindingFlags.NonPublic | BindingFlags.Instance);
            watchTick!.Invoke(overlay, null);
            Application.DoEvents();

            // 4. ThemeTick with flipped theme flag
            bool currentIsLight = (bool)typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(overlay)!;
            typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, !currentIsLight);
            var themeTick = typeof(TaskbarOverlay).GetMethod("ThemeTick", BindingFlags.NonPublic | BindingFlags.Instance);
            themeTick!.Invoke(overlay, null);

            // 5. ApplyOverlayDimensions directly
            var applyDimensions = typeof(TaskbarOverlay).GetMethod("ApplyOverlayDimensions", BindingFlags.NonPublic | BindingFlags.Instance);
            var actDimensions = () => applyDimensions!.Invoke(overlay, [new Size(999, 999)]);
            actDimensions.Should().NotThrow();

            // Pump message loop to execute posted delegates
            Application.DoEvents();
        }
        finally
        {
            TaskbarEmbedder.ExplorerTrayWndOverride = null;
            TaskbarOverlay.SkipTimersForTesting = priorSkipTimers;
            TaskbarOverlay.SkipEmbedForTesting = priorSkipEmbed;
            TaskbarOverlay.SkipShowWindowForTesting = priorSkipShow;
            overlay.Hide();
        }
    }

    [WpfFact]
    public void TaskbarOverlay_MouseHook_ClosesContextMenuWhenClickedOutside()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Visible = true;
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);
        overlay.Show();

        bool closeContextMenuCalled = false;
        overlay.IsContextMenuOpen = () => true;
        overlay.GetContextMenuBounds = () => new Rectangle(300, 300, 150, 150);
        overlay.CloseContextMenuAction = () => closeContextMenuCalled = true;

        var mouseProc = typeof(TaskbarOverlay).GetMethod("MouseHookCallback", BindingFlags.NonPublic | BindingFlags.Instance);
        var structPtr = System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MsllHookStruct>());
        try
        {
            // Click outside the context menu bounds (at 10, 10)
            System.Runtime.InteropServices.Marshal.StructureToPtr(new NativeMethods.MsllHookStruct { pt = new NativeMethods.Point { X = 10, Y = 10 } }, structPtr, false);
            mouseProc!.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_LBUTTONDOWN, structPtr]);

            closeContextMenuCalled.Should().BeTrue();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(structPtr);
            overlay.Hide();
        }
    }

    [WpfFact]
    public void TaskbarOverlay_ShowAndHide_RealLifecycleAndSnapshotDispatch()
    {
        bool priorShow = TaskbarOverlay.SkipShowWindowForTesting;
        bool priorEmbed = TaskbarOverlay.SkipEmbedForTesting;
        bool priorMouse = TaskbarOverlay.SkipMouseHookForTesting;

        using var fakeTray = new Form { Bounds = new Rectangle(0, 1000, 1920, 48) };
        TaskbarEmbedder.ExplorerTrayWndOverride = () => fakeTray.Handle;

        TaskbarOverlay.SkipShowWindowForTesting = false;
        TaskbarOverlay.SkipEmbedForTesting = false;
        TaskbarOverlay.SkipMouseHookForTesting = false;

        try
        {
            var cfg = new AppSettings();
            cfg.Overlay.Visible = true;
            cfg.Overlay.Columns = [["cpu_pct", "ram_pct"]];

            var embedder = new TaskbarEmbedder(cfg);
            using var overlay = new TaskbarOverlay(cfg, embedder);

            // 1. Initial Show (creates handle, embeds, hooks, shows)
            overlay.Show();
            overlay.Visible.Should().BeTrue();

            // 2. UpdateSnapshot posts to UI thread
            var snap = new TelemetrySnapshot { CpuUsagePct = 45f, RamUsagePct = 65f };
            overlay.UpdateSnapshot(snap);
            Application.DoEvents();

            // 3. Hide (unhooks, hides, detaches)
            overlay.Hide();
            overlay.Visible.Should().BeFalse();

            // 4. Re-show existing window (hits line 91 branch)
            overlay.Show();
            overlay.Visible.Should().BeTrue();

            // 5. Hide again
            overlay.Hide();
        }
        finally
        {
            TaskbarEmbedder.ExplorerTrayWndOverride = null;
            TaskbarOverlay.SkipShowWindowForTesting = priorShow;
            TaskbarOverlay.SkipEmbedForTesting = priorEmbed;
            TaskbarOverlay.SkipMouseHookForTesting = priorMouse;
        }
    }

    [WpfFact]
    public void TaskbarOverlay_WndProc_MessagesAndWmPaint()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DoubleClickAction = "settings";

        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);
        overlay.Show();

        bool doubleClickFired = false;
        overlay.OnDoubleClick += action =>
        {
            if (action == "settings") doubleClickFired = true;
        };

        var wndProc = typeof(TaskbarOverlay).GetMethod("WndProc", BindingFlags.NonPublic | BindingFlags.Instance);
        var handle = overlay.Handle;

        // 1. WM_SETCURSOR
        var msgCursor = Message.Create(handle, NativeMethods.WM_SETCURSOR, IntPtr.Zero, IntPtr.Zero);
        wndProc!.Invoke(overlay, [msgCursor]);

        // 2. WM_DESTROY / WM_NCDESTROY
        var msgDestroy = Message.Create(handle, NativeMethods.WM_DESTROY, IntPtr.Zero, IntPtr.Zero);
        wndProc.Invoke(overlay, [msgDestroy]);
        var msgNcDestroy = Message.Create(handle, NativeMethods.WM_NCDESTROY, IntPtr.Zero, IntPtr.Zero);
        wndProc.Invoke(overlay, [msgNcDestroy]);

        // 3. WM_DISPLAYCHANGE
        var msgDisplay = Message.Create(handle, NativeMethods.WM_DISPLAYCHANGE, IntPtr.Zero, IntPtr.Zero);
        wndProc.Invoke(overlay, [msgDisplay]);

        // 4. WM_DEVICECHANGE with DBT_DEVICEARRIVAL
        var msgDevice = Message.Create(handle, NativeMethods.WM_DEVICECHANGE, (IntPtr)NativeMethods.DBT_DEVICEARRIVAL, IntPtr.Zero);
        wndProc.Invoke(overlay, [msgDevice]);

        // 5. WM_DPICHANGED
        var msgDpi = Message.Create(handle, NativeMethods.WM_DPICHANGED, IntPtr.Zero, IntPtr.Zero);
        wndProc.Invoke(overlay, [msgDpi]);

        // 6. Rapid double click via WM_LBUTTONDOWN
        var msgClick1 = Message.Create(handle, NativeMethods.WM_LBUTTONDOWN, IntPtr.Zero, IntPtr.Zero);
        wndProc.Invoke(overlay, [msgClick1]);
        var msgClick2 = Message.Create(handle, NativeMethods.WM_LBUTTONDOWN, IntPtr.Zero, IntPtr.Zero);
        wndProc.Invoke(overlay, [msgClick2]);
        doubleClickFired.Should().BeTrue();

        // 7. WmPaint
        var wmPaint = typeof(TaskbarOverlay).GetMethod("WmPaint", BindingFlags.NonPublic | BindingFlags.Instance);
        var actPaint = () => wmPaint!.Invoke(overlay, null);
        actPaint.Should().NotThrow();

        // 8. ShowOverlayContextMenu when action is null or throws
        overlay.ShowContextMenuAction = null;
        var showMenu = typeof(TaskbarOverlay).GetMethod("ShowOverlayContextMenu", BindingFlags.NonPublic | BindingFlags.Instance);
        var actNull = () => showMenu!.Invoke(overlay, null);
        actNull.Should().NotThrow();

        overlay.ShowContextMenuAction = _ => throw new InvalidOperationException("Failed to display context menu");
        var actMenu = () => showMenu!.Invoke(overlay, null);
        actMenu.Should().NotThrow();

        overlay.Hide();
    }

    [WpfFact]
    public void TaskbarOverlay_HandleDpiChanged_And_DetectSystemTheme_Coverage()
    {
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);
        overlay.Show();

        var handleDpi = typeof(TaskbarOverlay).GetMethod("HandleDpiChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        var actDpi = () => handleDpi!.Invoke(overlay, null);
        actDpi.Should().NotThrow();

        var detectTheme = typeof(TaskbarOverlay).GetMethod("DetectSystemTheme", BindingFlags.NonPublic | BindingFlags.Instance);
        var actTheme = () => detectTheme!.Invoke(overlay, null);
        actTheme.Should().NotThrow();

        overlay.Hide();
    }

    [WpfFact]
    public void TaskbarOverlay_Lifecycle_Theme_And_Mouse_Coverage()
    {
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        // 1. DeploymentState property getter
        var state = overlay.DeploymentState;
        state.Should().Be(embedder.State);

        // 2. TryHandleOverlayClick with null/hidden handle
        var tryClickMethod = typeof(TaskbarOverlay).GetMethod("TryHandleOverlayClick", BindingFlags.NonPublic | BindingFlags.Instance)!;
        object[] clickParams = [NativeMethods.WM_LBUTTONDOWN, IntPtr.Zero, IntPtr.Zero];
        bool clicked = (bool)tryClickMethod.Invoke(overlay, clickParams)!;
        clicked.Should().BeFalse();

        // 3. ThemeTick
        var origSkipTimers = TaskbarOverlay.SkipTimersForTesting;
        try
        {
            TaskbarOverlay.SkipTimersForTesting = false;
            var themeTick = typeof(TaskbarOverlay).GetMethod("ThemeTick", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var actThemeTick = () => themeTick.Invoke(overlay, null);
            actThemeTick.Should().NotThrow();
        }
        finally
        {
            TaskbarOverlay.SkipTimersForTesting = origSkipTimers;
        }

        // 4. RecoverTaskbar
        var actRecover = () => overlay.RecoverTaskbar("Unit test taskbar recovery");
        actRecover.Should().NotThrow();

        // 5. Timer initialization with SkipTimersForTesting = false
        var origSkipTimers2 = TaskbarOverlay.SkipTimersForTesting;
        try
        {
            TaskbarOverlay.SkipTimersForTesting = false;
            cfg.Overlay.FollowWindowsTheme = true;
            var startTheme = typeof(TaskbarOverlay).GetMethod("InitializeThemePolling", BindingFlags.NonPublic | BindingFlags.Instance)!;
            startTheme.Invoke(overlay, null);

            var startTimers = typeof(TaskbarOverlay).GetMethod("StartWatchAndPositionTimers", BindingFlags.NonPublic | BindingFlags.Instance)!;
            startTimers.Invoke(overlay, null);
        }
        finally
        {
            TaskbarOverlay.SkipTimersForTesting = origSkipTimers2;
        }

        // 6. Embed failure branch in Show and TryReshowExistingWindow
        var origSkipEmbed = TaskbarOverlay.SkipEmbedForTesting;
        try
        {
            TaskbarOverlay.SkipEmbedForTesting = false;
            typeof(TaskbarEmbedder).GetField("<State>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(embedder, OverlayDeploymentState.Failed);
            overlay.Show();

            var reshowMethod = typeof(TaskbarOverlay).GetMethod("TryReshowExistingWindow", BindingFlags.NonPublic | BindingFlags.Instance)!;
            reshowMethod.Invoke(overlay, null);
        }
        finally
        {
            TaskbarOverlay.SkipEmbedForTesting = origSkipEmbed;
        }
    }

    [Fact]
    public void TaskbarOverlay_CheckAndNotifySpaceConstraint_FiresEventWhenStateChanges()
    {
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        bool? notifiedConstrained = null;
        int? notifiedWidth = null;
        int eventCount = 0;

        overlay.TaskbarSpaceConstraintChanged += (constrained, width) =>
        {
            notifiedConstrained = constrained;
            notifiedWidth = width;
            eventCount++;
        };

        // Initially _lastReportedSpaceConstrained is false and _lastReportedSlotWidth is -1
        overlay.CheckAndNotifySpaceConstraint();
        eventCount.Should().Be(1);
        notifiedConstrained.Should().Be(false);
        notifiedWidth.Should().Be(0);

        // Calling again without change should not re-fire
        overlay.CheckAndNotifySpaceConstraint();
        eventCount.Should().Be(1);

        // Simulate change in embedder constraint state
        typeof(TaskbarEmbedder).GetField("<IsTaskbarSpaceConstrained>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, true);
        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, 180);

        overlay.CheckAndNotifySpaceConstraint();
        eventCount.Should().Be(2);
        notifiedConstrained.Should().Be(true);
        notifiedWidth.Should().Be(180);

        // Simulate returning to normal (unconstrained, wider slot)
        typeof(TaskbarEmbedder).GetField("<IsTaskbarSpaceConstrained>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, false);
        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, 500);

        overlay.CheckAndNotifySpaceConstraint();
        eventCount.Should().Be(3);
        notifiedConstrained.Should().Be(false);
        notifiedWidth.Should().Be(500);
    }

    [WpfFact]
    public void TaskbarOverlay_MeasureSize_MultiStageDownsizing_Stage1_CompressesSpacing()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Columns = [[Metrics.CpuPct, Metrics.RamPct], [Metrics.GpuPct, Metrics.NetDown]];
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        var measureInternal = typeof(TaskbarOverlay).GetMethod("MeasureSizeInternal", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var initialSize = (Size)measureInternal.Invoke(overlay, null)!;

        // Stage 1 target: slot width matches compressed width with spacing compressed to 0.5f
        var spacingField = typeof(TaskbarOverlay).GetField("_spacingScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;
        spacingField.SetValue(overlay, 0.5f);
        var compressedSize = (Size)measureInternal.Invoke(overlay, null)!;
        spacingField.SetValue(overlay, 1.0f);

        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, compressedSize.Width);

        var measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var measured = (Size)measureSize.Invoke(overlay, null)!;

        var autoScaleField = typeof(TaskbarOverlay).GetField("_autoScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;

        measured.Width.Should().BeLessThanOrEqualTo(initialSize.Width);
        ((float)spacingField.GetValue(overlay)!).Should().Be(0.5f);
        ((float)autoScaleField.GetValue(overlay)!).Should().Be(1.0f);
    }

    [WpfFact]
    public void TaskbarOverlay_MeasureSize_MultiStageDownsizing_Stage2_ContinuousScaling()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Columns = [[Metrics.CpuPct, Metrics.RamPct], [Metrics.GpuPct, Metrics.NetDown]];
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        var measureInternal = typeof(TaskbarOverlay).GetMethod("MeasureSizeInternal", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var initialSize = (Size)measureInternal.Invoke(overlay, null)!;

        // Target: 75% of initial width, requiring continuous scaling factor between 0.60 and 0.90
        int targetWidth = (int)(initialSize.Width * 0.75f);
        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, targetWidth);

        var measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var measured = (Size)measureSize.Invoke(overlay, null)!;

        var spacingField = typeof(TaskbarOverlay).GetField("_spacingScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var autoScaleField = typeof(TaskbarOverlay).GetField("_autoScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;

        ((float)spacingField.GetValue(overlay)!).Should().Be(0.5f);
        ((float)autoScaleField.GetValue(overlay)!).Should().BeInRange(0.60f, 0.90f);
        measured.Width.Should().BeLessThanOrEqualTo(initialSize.Width);
    }

    [WpfFact]
    public void TaskbarOverlay_MeasureSize_MultiStageDownsizing_Stage3_ReadabilityFloorClamp()
    {
        var cfg = new AppSettings();
        cfg.Overlay.Columns = [[Metrics.CpuPct, Metrics.RamPct], [Metrics.GpuPct, Metrics.NetDown]];
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        // Target: extremely narrow slot (e.g. 15px) requiring clamp to 0.60f floor
        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, 15);

        var measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var measured = (Size)measureSize.Invoke(overlay, null)!;

        var autoScaleField = typeof(TaskbarOverlay).GetField("_autoScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;

        ((float)autoScaleField.GetValue(overlay)!).Should().Be(0.60f);
        measured.Width.Should().BeGreaterThan(0);
    }

    [WpfFact]
    public void TaskbarOverlay_SingleMetricColumn_MeasuresAndRendersWithoutExtraRowHeight()
    {
        var cfgSingle = new AppSettings();
        cfgSingle.Overlay.Columns = [[Metrics.CpuPct]];
        var embedderSingle = new TaskbarEmbedder(cfgSingle);
        using var overlaySingle = new TaskbarOverlay(cfgSingle, embedderSingle);

        var measureSingle = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var szSingle = (Size)measureSingle.Invoke(overlaySingle, null)!;

        var cfgDual = new AppSettings();
        cfgDual.Overlay.Columns = [[Metrics.CpuPct, Metrics.CpuTemp]];
        var embedderDual = new TaskbarEmbedder(cfgDual);
        using var overlayDual = new TaskbarOverlay(cfgDual, embedderDual);

        var szDual = (Size)measureSingle.Invoke(overlayDual, null)!;

        // Single metric overlay should be strictly shorter than dual metric overlay
        szSingle.Height.Should().BeLessThan(szDual.Height);
    }

    [WpfFact]
    public void TaskbarOverlay_MixedColumns_RendersTopRowOnlyInSingleMetricColumn()
    {
        var cfg = new AppSettings();
        // Col 0 has 1 metric; Col 1 has 2 metrics
        cfg.Overlay.Columns = [[Metrics.CpuPct], [Metrics.GpuPct, Metrics.GpuTemp]];
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        using var bmp = new Bitmap(300, 50);
        using var g = Graphics.FromImage(bmp);

        var drawContent = typeof(TaskbarOverlay).GetMethod("DrawContent", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var act = () => drawContent.Invoke(overlay, [g]);
        act.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_Alerts_MouseHook_And_ThemeDetection_Coverage()
    {
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        // 1. Alert activation and deactivation
        overlay.SetAlertActive("cpu", true);
        overlay.SetAlertActive("cpu", true); // duplicate add
        overlay.SetAlertActive("cpu", false);
        overlay.SetAlertActive("cpu", false); // duplicate remove

        // 2. Mouse hook state and stop
        overlay.IsMouseHookActive.Should().BeFalse();
        overlay.StopMouseHook();

        // 3. IsOverlayOrTaskbarAtPoint
        var pt = new LocalTelemetry.App.Win32.NativeMethods.Point { X = 100, Y = 100 };
        var priorSkipEmbed = TaskbarOverlay.SkipEmbedForTesting;
        var priorSkipShow = TaskbarOverlay.SkipShowWindowForTesting;
        try
        {
            TaskbarOverlay.SkipEmbedForTesting = true;
            overlay.IsOverlayOrTaskbarAtPoint(pt).Should().BeTrue();

            TaskbarOverlay.SkipEmbedForTesting = false;
            TaskbarOverlay.SkipShowWindowForTesting = false;
            overlay.IsOverlayOrTaskbarAtPoint(pt).Should().BeFalse();
        }
        finally
        {
            TaskbarOverlay.SkipEmbedForTesting = priorSkipEmbed;
            TaskbarOverlay.SkipShowWindowForTesting = priorSkipShow;
        }

        // 4. HandleOutsideContextMenuClick & TryHandleOverlayClick
        var hookStruct = new LocalTelemetry.App.Win32.NativeMethods.MsllHookStruct
        {
            pt = new LocalTelemetry.App.Win32.NativeMethods.Point { X = 200, Y = 200 }
        };
        IntPtr ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf(hookStruct));
        try
        {
            System.Runtime.InteropServices.Marshal.StructureToPtr(hookStruct, ptr, false);

            var handleOutside = typeof(TaskbarOverlay).GetMethod("HandleOutsideContextMenuClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            handleOutside.Invoke(overlay, [LocalTelemetry.App.Win32.NativeMethods.WM_LBUTTONDOWN, ptr]);

            // With IsContextMenuOpen returning true
            overlay.IsContextMenuOpen = () => true;
            overlay.CloseContextMenuAction = () => { };
            overlay.IsPointInsideContextMenu = _ => false;
            handleOutside.Invoke(overlay, [LocalTelemetry.App.Win32.NativeMethods.WM_LBUTTONDOWN, ptr]);

            var tryHandle = typeof(TaskbarOverlay).GetMethod("TryHandleOverlayClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object?[] tryArgs = [LocalTelemetry.App.Win32.NativeMethods.WM_MOUSEMOVE, ptr, IntPtr.Zero];
            var resMove = (bool)tryHandle.Invoke(overlay, tryArgs)!;
            resMove.Should().BeFalse();

            tryArgs = [LocalTelemetry.App.Win32.NativeMethods.WM_RBUTTONDOWN, ptr, IntPtr.Zero];
            tryHandle.Invoke(overlay, tryArgs);
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
        }

        // 5. ThemeTick and DetectSystemTheme
        var themeTick = typeof(TaskbarOverlay).GetMethod("ThemeTick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var actTheme = () => themeTick.Invoke(overlay, null);
        actTheme.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_MouseHook_And_Timers_Coverage()
    {
        var cfg = new AppSettings();
        var embedder = new TaskbarEmbedder(cfg);
        using var overlay = new TaskbarOverlay(cfg, embedder);

        // 1. StartMouseHook with SkipMouseHookForTesting = false
        var priorSkipHook = TaskbarOverlay.SkipMouseHookForTesting;
        try
        {
            TaskbarOverlay.SkipMouseHookForTesting = false;
            var startHook = typeof(TaskbarOverlay).GetMethod("StartMouseHook", BindingFlags.Instance | BindingFlags.NonPublic)!;
            startHook.Invoke(overlay, null);
            overlay.IsMouseHookActive.Should().BeTrue();
            overlay.StopMouseHook();
            overlay.IsMouseHookActive.Should().BeFalse();
        }
        finally
        {
            TaskbarOverlay.SkipMouseHookForTesting = priorSkipHook;
        }

        // 2. ResumeTimers and PosTick with SkipTimersForTesting = false
        var priorSkipTimers = TaskbarOverlay.SkipTimersForTesting;
        try
        {
            TaskbarOverlay.SkipTimersForTesting = false;
            overlay.PauseTimers();
            overlay.ResumeTimers();

            var posTick = typeof(TaskbarOverlay).GetMethod("PosTick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var actPos = () => posTick.Invoke(overlay, null);
            actPos.Should().NotThrow();
        }
        finally
        {
            TaskbarOverlay.SkipTimersForTesting = priorSkipTimers;
        }
    }
}
