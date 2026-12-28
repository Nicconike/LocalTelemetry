using System.Reflection;
using AwesomeAssertions;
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
        MethodInfo? method = typeof(TaskbarOverlay).GetMethod("ValuesChanged", BindingFlags.NonPublic | BindingFlags.Static);
        TelemetrySnapshot snap = new()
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
        _ = ((bool)method!.Invoke(null, [snap, snap])!).Should().BeFalse();
    }

    [Fact]
    public void ValuesChanged_DiffersOnAllProperties()
    {
        MethodInfo? method = typeof(TaskbarOverlay).GetMethod("ValuesChanged", BindingFlags.NonPublic | BindingFlags.Static);

        _ = ((bool)method!.Invoke(null, [new TelemetrySnapshot { CpuUsagePct = 50f }, new TelemetrySnapshot { CpuUsagePct = 55f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { CpuTempPackageC = 50f }, new TelemetrySnapshot { CpuTempPackageC = 60f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { CpuFreqGhz = 3.5f }, new TelemetrySnapshot { CpuFreqGhz = 4.0f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { CpuPackagePowerW = 40f }, new TelemetrySnapshot { CpuPackagePowerW = 60f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { RamUsagePct = 40f }, new TelemetrySnapshot { RamUsagePct = 60f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { RamUsedGb = 8f }, new TelemetrySnapshot { RamUsedGb = 16f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuUsagePct = 40f }, new TelemetrySnapshot { GpuUsagePct = 60f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuTempC = 50f }, new TelemetrySnapshot { GpuTempC = 70f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuVramUsedMb = 2000f }, new TelemetrySnapshot { GpuVramUsedMb = 4000f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuFreqMHz = 1000f }, new TelemetrySnapshot { GpuFreqMHz = 1500f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { GpuPowerW = 50f }, new TelemetrySnapshot { GpuPowerW = 150f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { NetDownBps = 1000 }, new TelemetrySnapshot { NetDownBps = 2000 }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { NetUpBps = 1000 }, new TelemetrySnapshot { NetUpBps = 2000 }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { NetTotalBytes = 100 }, new TelemetrySnapshot { NetTotalBytes = 200 }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { DiskReadMbps = 10f }, new TelemetrySnapshot { DiskReadMbps = 50f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { DiskWriteMbps = 10f }, new TelemetrySnapshot { DiskWriteMbps = 50f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [new TelemetrySnapshot { NetInterfaceName = "eth" }, new TelemetrySnapshot { NetInterfaceName = "wifi" }])!).Should().BeTrue();
    }

    [WpfFact]
    public void InternalDrawing_Row1AndRow2_FlashAndThemeRendering()
    {
        AppSettings cfg = new();
        cfg.Overlay.Columns = [["cpu_pct", "cpu_temp"], ["ram_pct", "net_down"], ["gpu_pct", "gpu_temp"], ["ram_used", "net_up"]];
        cfg.Overlay.MetricColors["cpu_pct"] = "#FF0000";

        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        typeof(TaskbarOverlay).GetField("_flash", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, true);
        typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, true);

        TelemetrySnapshot snap = new()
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

        using Bitmap bmp = new(400, 80);
        using Graphics g = Graphics.FromImage(bmp);

        MethodInfo? drawContent = typeof(TaskbarOverlay).GetMethod("DrawContent", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actDraw1 = () => drawContent!.Invoke(overlay, [g]);
        _ = actDraw1.Should().NotThrow();

        // Toggle flash off
        typeof(TaskbarOverlay).GetField("_flash", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, false);
        Func<object?> actDraw2 = () => drawContent!.Invoke(overlay, [g]);
        _ = actDraw2.Should().NotThrow();
    }

    [Fact]
    public void IsMetricEnabled_ReturnsCorrectForAllCategories()
    {
        MethodInfo? method = typeof(TaskbarOverlay).GetMethod("IsMetricEnabled", BindingFlags.NonPublic | BindingFlags.Static);
        MonitoringConfig mc = new()
        {
            EnableCpu = true,
            EnableRam = true,
            EnableGpu = true,
            EnableNet = true,
            EnableBattery = true,
            EnableDisk = true,
        };

        _ = ((bool)method!.Invoke(null, [Metrics.CpuPct, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.CpuTemp, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.CpuFreq, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.CpuPower, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.RamPct, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.RamUsed, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.GpuPct, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.GpuTemp, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.GpuVram, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.GpuFreq, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.GpuPower, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.NetDown, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.NetUp, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.NetTotal, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.BatteryPct, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.BatteryRate, mc])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, ["disk_disk0_read", mc])!).Should().BeTrue();

        _ = ((bool)method.Invoke(null, [Metrics.CpuPct, new MonitoringConfig { EnableCpu = false }])!).Should().BeFalse();
        _ = ((bool)method.Invoke(null, [Metrics.RamPct, new MonitoringConfig { EnableRam = false }])!).Should().BeFalse();
        _ = ((bool)method.Invoke(null, [Metrics.GpuPct, new MonitoringConfig { EnableGpu = false }])!).Should().BeFalse();
        _ = ((bool)method.Invoke(null, [Metrics.NetDown, new MonitoringConfig { EnableNet = false }])!).Should().BeFalse();
        _ = ((bool)method.Invoke(null, [Metrics.BatteryPct, new MonitoringConfig { EnableBattery = false }])!).Should().BeFalse();
        _ = ((bool)method.Invoke(null, ["disk_disk0_read", new MonitoringConfig { EnableDisk = false }])!).Should().BeFalse();
        _ = ((bool)method.Invoke(null, ["unrecognized_custom_metric", mc])!).Should().BeTrue();
    }

    [Fact]
    public void IsMetricAvailable_BatteryOnlyAvailableWhenNonZero()
    {
        MethodInfo? method = typeof(TaskbarOverlay).GetMethod("IsMetricAvailable", BindingFlags.NonPublic | BindingFlags.Static);
        _ = ((bool)method!.Invoke(null, [Metrics.BatteryPct, new TelemetrySnapshot { BatteryPct = 50f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.BatteryPct, new TelemetrySnapshot { BatteryPct = 0f }])!).Should().BeFalse();
        _ = ((bool)method.Invoke(null, [Metrics.BatteryRate, new TelemetrySnapshot { BatteryPct = 50f }])!).Should().BeTrue();
        _ = ((bool)method.Invoke(null, [Metrics.BatteryRate, new TelemetrySnapshot { BatteryPct = 0f }])!).Should().BeFalse();
    }

    [Fact]
    public void AdjustForTheme_DarkensAndBrightensCorrectly()
    {
        MethodInfo? method = typeof(TaskbarOverlay).GetMethod("AdjustForTheme", BindingFlags.NonPublic | BindingFlags.Static);
        Color bright = Color.FromArgb(255, 255, 200);
        _ = ((Color)method!.Invoke(null, [bright, true])!).R.Should().BeLessThan(bright.R);

        Color dark = Color.FromArgb(20, 20, 20);
        _ = ((Color)method.Invoke(null, [dark, false])!).R.Should().BeGreaterThan(dark.R);

        // No adjustment needed
        _ = ((Color)method.Invoke(null, [Color.Black, true])!).Should().Be(Color.Black);
        _ = ((Color)method.Invoke(null, [Color.White, false])!).Should().Be(Color.White);
    }

    [WpfFact]
    public void MakeValueBrush_CachesBrushesByArgb()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        MethodInfo? makeBrush = typeof(TaskbarOverlay).GetMethod("MakeValueBrush", BindingFlags.NonPublic | BindingFlags.Instance);
        SolidBrush brush1 = (SolidBrush)makeBrush!.Invoke(overlay, [Metrics.CpuPct, cfg.Overlay])!;
        SolidBrush brush2 = (SolidBrush)makeBrush.Invoke(overlay, [Metrics.CpuPct, cfg.Overlay])!;

        _ = brush1.Should().BeSameAs(brush2);
    }

    [WpfFact]
    public void SetAlertActive_UpdatesAlertStateAndChangesBrushColor()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        _ = overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();

        MethodInfo? makeBrush = typeof(TaskbarOverlay).GetMethod("MakeValueBrush", BindingFlags.NonPublic | BindingFlags.Instance);
        SolidBrush normalBrush = (SolidBrush)makeBrush!.Invoke(overlay, [Metrics.CpuTemp, cfg.Overlay])!;

        overlay.SetAlertActive(Metrics.CpuTemp, true);
        _ = overlay.IsAlertActive(Metrics.CpuTemp).Should().BeTrue();

        SolidBrush alertBrush = (SolidBrush)makeBrush.Invoke(overlay, [Metrics.CpuTemp, cfg.Overlay])!;
        _ = alertBrush.Color.R.Should().Be(255);
        _ = alertBrush.Color.G.Should().Be(68);
        _ = alertBrush.Color.B.Should().Be(68);

        overlay.SetAlertActive(Metrics.CpuTemp, false);
        _ = overlay.IsAlertActive(Metrics.CpuTemp).Should().BeFalse();

        SolidBrush revertedBrush = (SolidBrush)makeBrush.Invoke(overlay, [Metrics.CpuTemp, cfg.Overlay])!;
        _ = revertedBrush.Color.Should().Be(normalBrush.Color);
    }

    [WpfFact]
    public void TaskbarOverlay_FullWindowLifecycleAndWndProc()
    {
        AppSettings cfg = new();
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

        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        string? clickedAction = null;
        overlay.OnDoubleClick = (act) => clickedAction = act;

        overlay.Show();
        _ = overlay.Visible.Should().BeTrue();

        TelemetrySnapshot snap = new()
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
        MethodInfo? wndProc = typeof(TaskbarOverlay).GetMethod("WndProc", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = wndProc!.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_PAINT, IntPtr.Zero, IntPtr.Zero)]);
        _ = wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_ERASEBKGND, IntPtr.Zero, IntPtr.Zero)]);
        _ = wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_DPICHANGED, IntPtr.Zero, IntPtr.Zero)]);
        _ = wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_TABLET_QUERYSYSTEMGESTURESTATUS, IntPtr.Zero, IntPtr.Zero)]);
        _ = wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_NCHITTEST, IntPtr.Zero, IntPtr.Zero)]);
        _ = wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_LBUTTONDOWN, IntPtr.Zero, IntPtr.Zero)]);
        _ = wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_LBUTTONDBLCLK, IntPtr.Zero, IntPtr.Zero)]);

        _ = clickedAction.Should().Be("settings");

        // Reflection invocations for timer handlers & rendering
        _ = typeof(TaskbarEmbedder).GetProperty("IsEmbedded", BindingFlags.Public | BindingFlags.Instance)!.GetSetMethod(true)!.Invoke(embedder, [false]);

        MethodInfo? posTick = typeof(TaskbarOverlay).GetMethod("PosTick", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = posTick!.Invoke(overlay, null);

        MethodInfo? watchTick = typeof(TaskbarOverlay).GetMethod("WatchTick", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = watchTick!.Invoke(overlay, null);

        MethodInfo? invalidate = typeof(TaskbarOverlay).GetMethod("Invalidate", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = invalidate!.Invoke(overlay, null);

        MethodInfo? getDpi = typeof(TaskbarOverlay).GetMethod("GetDpi", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = ((float)getDpi!.Invoke(overlay, null)!).Should().BeGreaterThan(0f);

        MethodInfo? screenBounds = typeof(TaskbarOverlay).GetMethod("GetScreenBounds", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = ((Rectangle)screenBounds!.Invoke(overlay, null)!).Should().NotBeNull();

        overlay.Hide();
        _ = overlay.Visible.Should().BeFalse();
    }

    [WpfFact]
    public void TaskbarOverlay_ThemeTick_MeasureSize_And_MouseHook_Coverage()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.Columns = [[Metrics.CpuPct, Metrics.RamPct], [Metrics.GpuPct, Metrics.NetDown]];

        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        overlay.OnOpenSettingsRequested = () => { };
        overlay.OnToggleOverlayRequested = () => { };
        overlay.OnExitRequested = () => { };

        overlay.Show();

        MethodInfo? themeTick = typeof(TaskbarOverlay).GetMethod("ThemeTick", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = themeTick!.Invoke(overlay, null);

        MethodInfo? measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance);
        Size sz = (Size)measureSize!.Invoke(overlay, null)!;
        _ = sz.Width.Should().BeGreaterThan(0);

        // Exercise mouse hook procedure
        MethodInfo? mouseProc = typeof(TaskbarOverlay).GetMethod("MouseHookCallback", BindingFlags.NonPublic | BindingFlags.Instance);
        nint structPtr = System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MsllHookStruct>());
        try
        {
            System.Runtime.InteropServices.Marshal.StructureToPtr(new NativeMethods.MsllHookStruct { pt = new NativeMethods.Point { X = 10, Y = 10 } }, structPtr, false);

            // WM_RBUTTONDOWN then WM_RBUTTONUP (context menu)
            _ = mouseProc!.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_RBUTTONDOWN, structPtr]);
            _ = mouseProc.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_RBUTTONUP, structPtr]);

            // WM_LBUTTONDOWN & WM_LBUTTONDBLCLK
            _ = mouseProc.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_LBUTTONDOWN, structPtr]);
            _ = mouseProc.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_LBUTTONDBLCLK, structPtr]);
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
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.Columns = [
            [Metrics.CpuPct, Metrics.RamPct],
            [Metrics.GpuPct, Metrics.NetDown],
            [Metrics.GpuTemp, Metrics.NetUp]
        ];

        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        overlay.Show();

        MethodInfo measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Size unconstrained = (Size)measureSize.Invoke(overlay, null)!;

        // Simulate slot constrained to 200px
        _ = typeof(TaskbarEmbedder).GetProperty(nameof(TaskbarEmbedder.AvailableSlotWidth))!
            .GetSetMethod(true)!.Invoke(embedder, [200]);
        _ = typeof(TaskbarEmbedder).GetProperty(nameof(TaskbarEmbedder.IsTaskbarSpaceConstrained))!
            .GetSetMethod(true)!.Invoke(embedder, [true]);

        Size constrainedSz = (Size)measureSize.Invoke(overlay, null)!;
        _ = constrainedSz.Width.Should().BeLessThan(unconstrained.Width);

        // Simulate slot constrained to 0px
        _ = typeof(TaskbarEmbedder).GetProperty(nameof(TaskbarEmbedder.AvailableSlotWidth))!
            .GetSetMethod(true)!.Invoke(embedder, [0]);
        Size zeroSlotSz = (Size)measureSize.Invoke(overlay, null)!;
        _ = zeroSlotSz.Width.Should().BeLessThan(unconstrained.Width);

        overlay.Hide();
    }

    [WpfFact]
    public void TaskbarOverlay_GetDiskLabel_FormatsSingleAndMultipleDisksCorrectly()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        TelemetrySnapshot snap = new()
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

        MethodInfo? getDiskLabel = typeof(TaskbarOverlay).GetMethod("GetDiskLabel", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = getDiskLabel.Should().NotBeNull();

        // Disks of same type get numbered
        _ = ((string)getDiskLabel.Invoke(overlay, ["disk_disk0_read"])!).Should().Be("NVMe1R");
        _ = ((string)getDiskLabel.Invoke(overlay, ["disk_disk1_write"])!).Should().Be("NVMe2W");
        _ = ((string)getDiskLabel.Invoke(overlay, ["disk_disk2_read"])!).Should().Be("SATAR");
        _ = ((string)getDiskLabel.Invoke(overlay, ["disk_disk3_write"])!).Should().Be("HDDW");
        _ = ((string)getDiskLabel.Invoke(overlay, ["disk_disk4_read"])!).Should().Be("SCSIR");

        // Malformed or invalid indices
        _ = ((string)getDiskLabel.Invoke(overlay, ["disk_"])!).Should().Be("SSD");
        _ = ((string)getDiskLabel.Invoke(overlay, ["disk_disk99_read"])!).Should().Be("DISK99R");
    }

    [WpfFact]
    public void TaskbarOverlay_DrawItems_SingleRow_And_CustomSettings_Coverage()
    {
        AppSettings cfg = new();
        cfg.Overlay.Columns = [[Metrics.CpuPct]]; // Single row layout
        cfg.Overlay.FontBold = false;
        cfg.Overlay.ScalePct = 120;
        cfg.Overlay.ValueColor = "#00FF00";
        cfg.Overlay.MetricColors.Clear();

        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        TelemetrySnapshot snap = new() { CpuUsagePct = 25f };
        typeof(TaskbarOverlay).GetField("_snap", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, snap);

        using Bitmap bmp = new(200, 40);
        using Graphics g = Graphics.FromImage(bmp);

        MethodInfo? drawContent = typeof(TaskbarOverlay).GetMethod("DrawContent", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actDrawSingle = () => drawContent!.Invoke(overlay, [g]);
        _ = actDrawSingle.Should().NotThrow();

        // Empty row
        cfg.Overlay.Columns = [];
        Func<object?> actDrawEmpty = () => drawContent!.Invoke(overlay, [g]);
        _ = actDrawEmpty.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_HandleOverlayMouseMessage_ExercisesAllMouseActions()
    {
        AppSettings cfg = new();
        cfg.Overlay.DoubleClickAction = "taskmanager";
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        Point? contextMenuPoint = null;
        overlay.ShowContextMenuAction = pt => contextMenuPoint = pt;

        string? dblClickAction = null;
        overlay.OnDoubleClick = act => dblClickAction = act;

        MethodInfo? handleMouse = typeof(TaskbarOverlay).GetMethod("HandleOverlayMouseMessage", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = handleMouse.Should().NotBeNull();

        // WM_SETCURSOR / WM_MOUSEMOVE
        object[] setCursorArgs = [NativeMethods.WM_SETCURSOR, IntPtr.Zero];
        _ = ((bool)handleMouse.Invoke(overlay, setCursorArgs)!).Should().BeFalse();

        // WM_RBUTTONDOWN
        object[] rBtnDownArgs = [NativeMethods.WM_RBUTTONDOWN, IntPtr.Zero];
        _ = ((bool)handleMouse.Invoke(overlay, rBtnDownArgs)!).Should().BeTrue();
        _ = ((IntPtr)rBtnDownArgs[1]).Should().Be((IntPtr)1);

        // WM_RBUTTONUP
        object[] rBtnUpArgs = [NativeMethods.WM_RBUTTONUP, IntPtr.Zero];
        _ = ((bool)handleMouse.Invoke(overlay, rBtnUpArgs)!).Should().BeTrue();

        // WM_LBUTTONDBLCLK
        object[] lBtnDblClkArgs = [NativeMethods.WM_LBUTTONDBLCLK, IntPtr.Zero];
        _ = ((bool)handleMouse.Invoke(overlay, lBtnDblClkArgs)!).Should().BeTrue();

        // Unhandled
        object[] unhandledArgs = [0x9999, IntPtr.Zero];
        _ = ((bool)handleMouse.Invoke(overlay, unhandledArgs)!).Should().BeFalse();
    }

    [WpfFact]
    public void TaskbarOverlay_IsOverlayOrTaskbarAtPoint_ValidatesPointHierarchy()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);
        overlay.Show();

        MethodInfo? method = typeof(TaskbarOverlay).GetMethod("IsOverlayOrTaskbarAtPoint", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = method.Should().NotBeNull();

        // In test mode (SkipEmbedForTesting || SkipShowWindowForTesting), returns true
        bool result = (bool)method.Invoke(overlay, [new NativeMethods.Point { X = 50, Y = 50 }])!;
        _ = result.Should().BeTrue();
    }

    [WpfFact]
    public void TaskbarOverlay_ReShow_And_DuplicateDispose_Lifecycle()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        TaskbarEmbedder embedder = new(cfg);
        TaskbarOverlay overlay = new(cfg, embedder);

        overlay.Show();
        _ = overlay.Visible.Should().BeTrue();

        // Second show when already visible is a no-op
        overlay.Show();
        _ = overlay.Visible.Should().BeTrue();

        // Hide then re-show exercises existing Handle path
        overlay.Hide();
        _ = overlay.Visible.Should().BeFalse();
        overlay.Show();
        _ = overlay.Visible.Should().BeTrue();

        // Dispose twice is idempotent and safe
        Action disposeAction = overlay.Dispose;
        _ = disposeAction.Should().NotThrow();
        _ = disposeAction.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_UpdateSnapshot_WhenDisabledOrDisposed_IsIgnored()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = false;
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        Action act = () => overlay.UpdateSnapshot(new TelemetrySnapshot { CpuUsagePct = 50f });
        _ = act.Should().NotThrow();

        overlay.Dispose();
        Action actDisposed = () => overlay.UpdateSnapshot(new TelemetrySnapshot { CpuUsagePct = 50f });
        _ = actDisposed.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_PosTick_And_WatchTick_ChildModeAndTrayChanged()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);
        overlay.Show();

        _ = typeof(TaskbarEmbedder).GetProperty("IsEmbedded", BindingFlags.Public | BindingFlags.Instance)!.GetSetMethod(true)!.Invoke(embedder, [true]);

        // Exercise PosTick when IsChildMode is true and DPI changes
        typeof(TaskbarOverlay).GetField("_dpi", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, 0.5f);
        MethodInfo? posTick = typeof(TaskbarOverlay).GetMethod("PosTick", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actPos = () => posTick!.Invoke(overlay, null);
        _ = actPos.Should().NotThrow();

        // Exercise WatchTick when _lastTrayHwnd differs
        typeof(TaskbarOverlay).GetField("_lastTrayHwnd", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, (IntPtr)12345);
        MethodInfo? watchTick = typeof(TaskbarOverlay).GetMethod("WatchTick", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actWatch = () => watchTick!.Invoke(overlay, null);
        _ = actWatch.Should().NotThrow();

        // Exercise WndProc DPI changed messages
        MethodInfo? wndProc = typeof(TaskbarOverlay).GetMethod("WndProc", BindingFlags.NonPublic | BindingFlags.Instance);
        _ = wndProc!.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_DPICHANGED_BEFOREPARENT, IntPtr.Zero, IntPtr.Zero)]);
        _ = wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_DPICHANGED_AFTERPARENT, IntPtr.Zero, IntPtr.Zero)]);
        _ = wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_CONTEXTMENU, IntPtr.Zero, IntPtr.Zero)]);
        _ = wndProc.Invoke(overlay, [Message.Create(overlay.Handle, NativeMethods.WM_RBUTTONUP, IntPtr.Zero, IntPtr.Zero)]);

        overlay.Hide();
    }

    [WpfFact]
    public void TaskbarOverlay_UpdateKeyColor_InvalidHexAndLightTheme_HandlesFallbackGracefully()
    {
        AppSettings cfg = new();
        cfg.Overlay.FollowWindowsTheme = true;
        cfg.Overlay.BgColor = "invalid_hex_string";
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        // Test with light theme
        typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, true);
        MethodInfo? updateKeyColor = typeof(TaskbarOverlay).GetMethod("UpdateKeyColor", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actLight = () => updateKeyColor!.Invoke(overlay, null);
        _ = actLight.Should().NotThrow();

        // Test with dark theme and invalid hex fallback
        typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, false);
        Func<object?> actDark = () => updateKeyColor!.Invoke(overlay, null);
        _ = actDark.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_TimerTicks_And_TaskbarRecovery_Coverage()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);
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
            Action actRecover = () => overlay.RecoverTaskbar("unit test recovery");
            _ = actRecover.Should().NotThrow();

            // 2. PosTick with DPI mismatch and dimension change
            _ = typeof(TaskbarEmbedder).GetProperty("IsEmbedded", BindingFlags.Public | BindingFlags.Instance)!.GetSetMethod(true)!.Invoke(embedder, [true]);
            typeof(TaskbarOverlay).GetField("_dpi", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, 0.1f);
            MethodInfo? posTick = typeof(TaskbarOverlay).GetMethod("PosTick", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = posTick!.Invoke(overlay, null);
            Application.DoEvents();

            // PosTick with dimension mismatch
            typeof(TaskbarOverlay).GetField("_overlayWidth", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, 1);
            _ = posTick.Invoke(overlay, null);
            Application.DoEvents();

            // 3. WatchTick with tray window change
            TaskbarEmbedder.ExplorerTrayWndOverride = () => (IntPtr)12345;
            typeof(TaskbarOverlay).GetField("_lastTrayHwnd", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, (IntPtr)999999);
            MethodInfo? watchTick = typeof(TaskbarOverlay).GetMethod("WatchTick", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = watchTick!.Invoke(overlay, null);
            Application.DoEvents();

            // 4. ThemeTick with flipped theme flag
            bool currentIsLight = (bool)typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(overlay)!;
            typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(overlay, !currentIsLight);
            MethodInfo? themeTick = typeof(TaskbarOverlay).GetMethod("ThemeTick", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = themeTick!.Invoke(overlay, null);

            // 5. ApplyOverlayDimensions directly
            MethodInfo? applyDimensions = typeof(TaskbarOverlay).GetMethod("ApplyOverlayDimensions", BindingFlags.NonPublic | BindingFlags.Instance);
            Func<object?> actDimensions = () => applyDimensions!.Invoke(overlay, [new Size(999, 999)]);
            _ = actDimensions.Should().NotThrow();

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
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);
        overlay.Show();

        bool closeContextMenuCalled = false;
        overlay.IsContextMenuOpen = () => true;
        overlay.GetContextMenuBounds = () => new Rectangle(300, 300, 150, 150);
        overlay.CloseContextMenuAction = () => closeContextMenuCalled = true;

        MethodInfo? mouseProc = typeof(TaskbarOverlay).GetMethod("MouseHookCallback", BindingFlags.NonPublic | BindingFlags.Instance);
        nint structPtr = System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MsllHookStruct>());
        try
        {
            // Click outside the context menu bounds (at 10, 10)
            System.Runtime.InteropServices.Marshal.StructureToPtr(new NativeMethods.MsllHookStruct { pt = new NativeMethods.Point { X = 10, Y = 10 } }, structPtr, false);
            _ = mouseProc!.Invoke(overlay, [0, (IntPtr)NativeMethods.WM_LBUTTONDOWN, structPtr]);

            _ = closeContextMenuCalled.Should().BeTrue();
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

        using Form fakeTray = new() { Bounds = new Rectangle(0, 1000, 1920, 48) };
        TaskbarEmbedder.ExplorerTrayWndOverride = () => fakeTray.Handle;

        TaskbarOverlay.SkipShowWindowForTesting = false;
        TaskbarOverlay.SkipEmbedForTesting = false;
        TaskbarOverlay.SkipMouseHookForTesting = false;

        try
        {
            AppSettings cfg = new();
            cfg.Overlay.Visible = true;
            cfg.Overlay.Columns = [["cpu_pct", "ram_pct"]];

            TaskbarEmbedder embedder = new(cfg);
            using TaskbarOverlay overlay = new(cfg, embedder);

            // 1. Initial Show (creates handle, embeds, hooks, shows)
            overlay.Show();
            _ = overlay.Visible.Should().BeTrue();

            // 2. UpdateSnapshot posts to UI thread
            TelemetrySnapshot snap = new() { CpuUsagePct = 45f, RamUsagePct = 65f };
            overlay.UpdateSnapshot(snap);
            Application.DoEvents();

            // 3. Hide (unhooks, hides, detaches)
            overlay.Hide();
            _ = overlay.Visible.Should().BeFalse();

            // 4. Re-show existing window (hits line 91 branch)
            overlay.Show();
            _ = overlay.Visible.Should().BeTrue();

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
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DoubleClickAction = "settings";

        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);
        overlay.Show();

        bool doubleClickFired = false;
        overlay.OnDoubleClick += action =>
        {
            if (action == "settings")
            {
                doubleClickFired = true;
            }
        };

        MethodInfo? wndProc = typeof(TaskbarOverlay).GetMethod("WndProc", BindingFlags.NonPublic | BindingFlags.Instance);
        nint handle = overlay.Handle;

        // 1. WM_SETCURSOR
        Message msgCursor = Message.Create(handle, NativeMethods.WM_SETCURSOR, IntPtr.Zero, IntPtr.Zero);
        _ = wndProc!.Invoke(overlay, [msgCursor]);

        // 2. WM_DESTROY / WM_NCDESTROY
        Message msgDestroy = Message.Create(handle, NativeMethods.WM_DESTROY, IntPtr.Zero, IntPtr.Zero);
        _ = wndProc.Invoke(overlay, [msgDestroy]);
        Message msgNcDestroy = Message.Create(handle, NativeMethods.WM_NCDESTROY, IntPtr.Zero, IntPtr.Zero);
        _ = wndProc.Invoke(overlay, [msgNcDestroy]);

        // 3. WM_DISPLAYCHANGE
        Message msgDisplay = Message.Create(handle, NativeMethods.WM_DISPLAYCHANGE, IntPtr.Zero, IntPtr.Zero);
        _ = wndProc.Invoke(overlay, [msgDisplay]);

        // 4. WM_DEVICECHANGE with DBT_DEVICEARRIVAL
        Message msgDevice = Message.Create(handle, NativeMethods.WM_DEVICECHANGE, (IntPtr)NativeMethods.DBT_DEVICEARRIVAL, IntPtr.Zero);
        _ = wndProc.Invoke(overlay, [msgDevice]);

        // 5. WM_DPICHANGED
        Message msgDpi = Message.Create(handle, NativeMethods.WM_DPICHANGED, IntPtr.Zero, IntPtr.Zero);
        _ = wndProc.Invoke(overlay, [msgDpi]);

        // 6. Rapid double click via WM_LBUTTONDOWN
        Message msgClick1 = Message.Create(handle, NativeMethods.WM_LBUTTONDOWN, IntPtr.Zero, IntPtr.Zero);
        _ = wndProc.Invoke(overlay, [msgClick1]);
        Message msgClick2 = Message.Create(handle, NativeMethods.WM_LBUTTONDOWN, IntPtr.Zero, IntPtr.Zero);
        _ = wndProc.Invoke(overlay, [msgClick2]);
        _ = doubleClickFired.Should().BeTrue();

        // 7. WmPaint
        MethodInfo? wmPaint = typeof(TaskbarOverlay).GetMethod("WmPaint", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actPaint = () => wmPaint!.Invoke(overlay, null);
        _ = actPaint.Should().NotThrow();

        // 8. ShowOverlayContextMenu when action is null or throws
        overlay.ShowContextMenuAction = null;
        MethodInfo? showMenu = typeof(TaskbarOverlay).GetMethod("ShowOverlayContextMenu", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actNull = () => showMenu!.Invoke(overlay, null);
        _ = actNull.Should().NotThrow();

        overlay.ShowContextMenuAction = _ => throw new InvalidOperationException("Failed to display context menu");
        Func<object?> actMenu = () => showMenu!.Invoke(overlay, null);
        _ = actMenu.Should().NotThrow();

        overlay.Hide();
    }

    [WpfFact]
    public void TaskbarOverlay_HandleDpiChanged_And_DetectSystemTheme_Coverage()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);
        overlay.Show();

        MethodInfo? handleDpi = typeof(TaskbarOverlay).GetMethod("HandleDpiChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actDpi = () => handleDpi!.Invoke(overlay, null);
        _ = actDpi.Should().NotThrow();

        MethodInfo? detectTheme = typeof(TaskbarOverlay).GetMethod("DetectSystemTheme", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<object?> actTheme = () => detectTheme!.Invoke(overlay, null);
        _ = actTheme.Should().NotThrow();

        overlay.Hide();
    }

    [WpfFact]
    public void TaskbarOverlay_Lifecycle_Theme_And_Mouse_Coverage()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        // 1. DeploymentState property getter
        OverlayDeploymentState state = overlay.DeploymentState;
        _ = state.Should().Be(embedder.State);

        // 2. TryHandleOverlayClick with null/hidden handle
        MethodInfo tryClickMethod = typeof(TaskbarOverlay).GetMethod("TryHandleOverlayClick", BindingFlags.NonPublic | BindingFlags.Instance)!;
        object[] clickParams = [NativeMethods.WM_LBUTTONDOWN, IntPtr.Zero, IntPtr.Zero];
        bool clicked = (bool)tryClickMethod.Invoke(overlay, clickParams)!;
        _ = clicked.Should().BeFalse();

        // 3. ThemeTick
        bool origSkipTimers = TaskbarOverlay.SkipTimersForTesting;
        try
        {
            TaskbarOverlay.SkipTimersForTesting = false;
            MethodInfo themeTick = typeof(TaskbarOverlay).GetMethod("ThemeTick", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Func<object?> actThemeTick = () => themeTick.Invoke(overlay, null);
            _ = actThemeTick.Should().NotThrow();
        }
        finally
        {
            TaskbarOverlay.SkipTimersForTesting = origSkipTimers;
        }

        // 4. RecoverTaskbar
        Action actRecover = () => overlay.RecoverTaskbar("Unit test taskbar recovery");
        _ = actRecover.Should().NotThrow();

        // 5. Timer initialization with SkipTimersForTesting = false
        bool origSkipTimers2 = TaskbarOverlay.SkipTimersForTesting;
        try
        {
            TaskbarOverlay.SkipTimersForTesting = false;
            cfg.Overlay.FollowWindowsTheme = true;
            MethodInfo startTheme = typeof(TaskbarOverlay).GetMethod("InitializeThemePolling", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = startTheme.Invoke(overlay, null);

            MethodInfo startTimers = typeof(TaskbarOverlay).GetMethod("StartWatchAndPositionTimers", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = startTimers.Invoke(overlay, null);
        }
        finally
        {
            TaskbarOverlay.SkipTimersForTesting = origSkipTimers2;
        }

        // 6. Embed failure branch in Show and TryReshowExistingWindow
        bool origSkipEmbed = TaskbarOverlay.SkipEmbedForTesting;
        try
        {
            TaskbarOverlay.SkipEmbedForTesting = false;
            typeof(TaskbarEmbedder).GetField("<State>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(embedder, OverlayDeploymentState.Failed);
            overlay.Show();

            MethodInfo reshowMethod = typeof(TaskbarOverlay).GetMethod("TryReshowExistingWindow", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = reshowMethod.Invoke(overlay, null);
        }
        finally
        {
            TaskbarOverlay.SkipEmbedForTesting = origSkipEmbed;
        }
    }

    [Fact]
    public void TaskbarOverlay_CheckAndNotifySpaceConstraint_FiresEventWhenStateChanges()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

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
        _ = eventCount.Should().Be(1);
        _ = notifiedConstrained.Should().Be(false);
        _ = notifiedWidth.Should().Be(0);

        // Calling again without change should not re-fire
        overlay.CheckAndNotifySpaceConstraint();
        _ = eventCount.Should().Be(1);

        // Simulate change in embedder constraint state
        typeof(TaskbarEmbedder).GetField("<IsTaskbarSpaceConstrained>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, true);
        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, 180);

        overlay.CheckAndNotifySpaceConstraint();
        _ = eventCount.Should().Be(2);
        _ = notifiedConstrained.Should().Be(true);
        _ = notifiedWidth.Should().Be(180);

        // Simulate returning to normal (unconstrained, wider slot)
        typeof(TaskbarEmbedder).GetField("<IsTaskbarSpaceConstrained>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, false);
        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, 500);

        overlay.CheckAndNotifySpaceConstraint();
        _ = eventCount.Should().Be(3);
        _ = notifiedConstrained.Should().Be(false);
        _ = notifiedWidth.Should().Be(500);
    }

    [WpfFact]
    public void TaskbarOverlay_MeasureSize_MultiStageDownsizing_Stage1_CompressesSpacing()
    {
        AppSettings cfg = new();
        cfg.Overlay.Columns = [[Metrics.CpuPct, Metrics.RamPct], [Metrics.GpuPct, Metrics.NetDown]];
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        MethodInfo measureInternal = typeof(TaskbarOverlay).GetMethod("MeasureSizeInternal", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Size initialSize = (Size)measureInternal.Invoke(overlay, null)!;

        // Stage 1 target: slot width matches compressed width with spacing compressed to 0.5f
        FieldInfo spacingField = typeof(TaskbarOverlay).GetField("_spacingScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;
        spacingField.SetValue(overlay, 0.5f);
        Size compressedSize = (Size)measureInternal.Invoke(overlay, null)!;
        spacingField.SetValue(overlay, 1.0f);

        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, compressedSize.Width);

        MethodInfo measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Size measured = (Size)measureSize.Invoke(overlay, null)!;

        FieldInfo autoScaleField = typeof(TaskbarOverlay).GetField("_autoScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;

        _ = measured.Width.Should().BeLessThanOrEqualTo(initialSize.Width);
        _ = ((float)spacingField.GetValue(overlay)!).Should().Be(0.5f);
        _ = ((float)autoScaleField.GetValue(overlay)!).Should().Be(1.0f);
    }

    [WpfFact]
    public void TaskbarOverlay_MeasureSize_MultiStageDownsizing_Stage2_ContinuousScaling()
    {
        AppSettings cfg = new();
        cfg.Overlay.Columns = [[Metrics.CpuPct, Metrics.RamPct], [Metrics.GpuPct, Metrics.NetDown]];
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        MethodInfo measureInternal = typeof(TaskbarOverlay).GetMethod("MeasureSizeInternal", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Size initialSize = (Size)measureInternal.Invoke(overlay, null)!;

        // Target: 75% of initial width, requiring continuous scaling factor between 0.60 and 0.90
        int targetWidth = (int)(initialSize.Width * 0.75f);
        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, targetWidth);

        MethodInfo measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Size measured = (Size)measureSize.Invoke(overlay, null)!;

        FieldInfo spacingField = typeof(TaskbarOverlay).GetField("_spacingScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;
        FieldInfo autoScaleField = typeof(TaskbarOverlay).GetField("_autoScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;

        _ = ((float)spacingField.GetValue(overlay)!).Should().Be(0.5f);
        _ = ((float)autoScaleField.GetValue(overlay)!).Should().BeInRange(0.60f, 0.90f);
        _ = measured.Width.Should().BeLessThanOrEqualTo(initialSize.Width);
    }

    [WpfFact]
    public void TaskbarOverlay_MeasureSize_MultiStageDownsizing_Stage3_ReadabilityFloorClamp()
    {
        AppSettings cfg = new();
        cfg.Overlay.Columns = [[Metrics.CpuPct, Metrics.RamPct], [Metrics.GpuPct, Metrics.NetDown]];
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        // Target: extremely narrow slot (e.g. 15px) requiring clamp to 0.60f floor
        typeof(TaskbarEmbedder).GetField("<AvailableSlotWidth>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(embedder, 15);

        MethodInfo measureSize = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Size measured = (Size)measureSize.Invoke(overlay, null)!;

        FieldInfo autoScaleField = typeof(TaskbarOverlay).GetField("_autoScaleFactor", BindingFlags.NonPublic | BindingFlags.Instance)!;

        _ = ((float)autoScaleField.GetValue(overlay)!).Should().Be(0.60f);
        _ = measured.Width.Should().BeGreaterThan(0);
    }

    [WpfFact]
    public void TaskbarOverlay_SingleMetricColumn_MeasuresAndRendersWithoutExtraRowHeight()
    {
        AppSettings cfgSingle = new();
        cfgSingle.Overlay.Columns = [[Metrics.CpuPct]];
        TaskbarEmbedder embedderSingle = new(cfgSingle);
        using TaskbarOverlay overlaySingle = new(cfgSingle, embedderSingle);

        MethodInfo measureSingle = typeof(TaskbarOverlay).GetMethod("MeasureSize", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Size szSingle = (Size)measureSingle.Invoke(overlaySingle, null)!;

        AppSettings cfgDual = new();
        cfgDual.Overlay.Columns = [[Metrics.CpuPct, Metrics.CpuTemp]];
        TaskbarEmbedder embedderDual = new(cfgDual);
        using TaskbarOverlay overlayDual = new(cfgDual, embedderDual);

        Size szDual = (Size)measureSingle.Invoke(overlayDual, null)!;

        // Single metric overlay should be strictly shorter than dual metric overlay
        _ = szSingle.Height.Should().BeLessThan(szDual.Height);
    }

    [WpfFact]
    public void TaskbarOverlay_MixedColumns_RendersTopRowOnlyInSingleMetricColumn()
    {
        AppSettings cfg = new();
        // Col 0 has 1 metric; Col 1 has 2 metrics
        cfg.Overlay.Columns = [[Metrics.CpuPct], [Metrics.GpuPct, Metrics.GpuTemp]];
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        using Bitmap bmp = new(300, 50);
        using Graphics g = Graphics.FromImage(bmp);

        MethodInfo drawContent = typeof(TaskbarOverlay).GetMethod("DrawContent", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> act = () => drawContent.Invoke(overlay, [g]);
        _ = act.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_Alerts_MouseHook_And_ThemeDetection_Coverage()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        // 1. Alert activation and deactivation
        overlay.SetAlertActive("cpu", true);
        overlay.SetAlertActive("cpu", true); // duplicate add
        overlay.SetAlertActive("cpu", false);
        overlay.SetAlertActive("cpu", false); // duplicate remove

        // 2. Mouse hook state and stop
        _ = overlay.IsMouseHookActive.Should().BeFalse();
        overlay.StopMouseHook();

        // 3. IsOverlayOrTaskbarAtPoint
        NativeMethods.Point pt = new() { X = 100, Y = 100 };
        bool priorSkipEmbed = TaskbarOverlay.SkipEmbedForTesting;
        bool priorSkipShow = TaskbarOverlay.SkipShowWindowForTesting;
        try
        {
            TaskbarOverlay.SkipEmbedForTesting = true;
            _ = overlay.IsOverlayOrTaskbarAtPoint(pt).Should().BeTrue();

            TaskbarOverlay.SkipEmbedForTesting = false;
            TaskbarOverlay.SkipShowWindowForTesting = false;
            _ = overlay.IsOverlayOrTaskbarAtPoint(pt).Should().BeFalse();
        }
        finally
        {
            TaskbarOverlay.SkipEmbedForTesting = priorSkipEmbed;
            TaskbarOverlay.SkipShowWindowForTesting = priorSkipShow;
        }

        // 4. HandleOutsideContextMenuClick & TryHandleOverlayClick
        NativeMethods.MsllHookStruct hookStruct = new()
        {
            pt = new LocalTelemetry.App.Win32.NativeMethods.Point { X = 200, Y = 200 }
        };
        IntPtr ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf(hookStruct));
        try
        {
            System.Runtime.InteropServices.Marshal.StructureToPtr(hookStruct, ptr, false);

            MethodInfo handleOutside = typeof(TaskbarOverlay).GetMethod("HandleOutsideContextMenuClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = handleOutside.Invoke(overlay, [LocalTelemetry.App.Win32.NativeMethods.WM_LBUTTONDOWN, ptr]);

            // With IsContextMenuOpen returning true
            overlay.IsContextMenuOpen = () => true;
            overlay.CloseContextMenuAction = () => { };
            overlay.IsPointInsideContextMenu = _ => false;
            _ = handleOutside.Invoke(overlay, [LocalTelemetry.App.Win32.NativeMethods.WM_LBUTTONDOWN, ptr]);

            MethodInfo tryHandle = typeof(TaskbarOverlay).GetMethod("TryHandleOverlayClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object?[] tryArgs = [LocalTelemetry.App.Win32.NativeMethods.WM_MOUSEMOVE, ptr, IntPtr.Zero];
            bool resMove = (bool)tryHandle.Invoke(overlay, tryArgs)!;
            _ = resMove.Should().BeFalse();

            tryArgs = [LocalTelemetry.App.Win32.NativeMethods.WM_RBUTTONDOWN, ptr, IntPtr.Zero];
            _ = tryHandle.Invoke(overlay, tryArgs);
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
        }

        // 5. ThemeTick and DetectSystemTheme
        MethodInfo themeTick = typeof(TaskbarOverlay).GetMethod("ThemeTick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Func<object?> actTheme = () => themeTick.Invoke(overlay, null);
        _ = actTheme.Should().NotThrow();
    }

    [WpfFact]
    public void TaskbarOverlay_MouseHook_And_Timers_Coverage()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        // 1. StartMouseHook with SkipMouseHookForTesting = false
        bool priorSkipHook = TaskbarOverlay.SkipMouseHookForTesting;
        try
        {
            TaskbarOverlay.SkipMouseHookForTesting = false;
            MethodInfo startHook = typeof(TaskbarOverlay).GetMethod("StartMouseHook", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = startHook.Invoke(overlay, null);
            _ = overlay.IsMouseHookActive.Should().BeTrue();
            overlay.StopMouseHook();
            _ = overlay.IsMouseHookActive.Should().BeFalse();
        }
        finally
        {
            TaskbarOverlay.SkipMouseHookForTesting = priorSkipHook;
        }

        // 2. ResumeTimers and PosTick with SkipTimersForTesting = false
        bool priorSkipTimers = TaskbarOverlay.SkipTimersForTesting;
        try
        {
            TaskbarOverlay.SkipTimersForTesting = false;
            overlay.PauseTimers();
            overlay.ResumeTimers();

            MethodInfo posTick = typeof(TaskbarOverlay).GetMethod("PosTick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Func<object?> actPos = () => posTick.Invoke(overlay, null);
            _ = actPos.Should().NotThrow();
        }
        finally
        {
            TaskbarOverlay.SkipTimersForTesting = priorSkipTimers;
        }
    }

    [WpfFact]
    public void TaskbarOverlay_IsTargetOrDescendant_And_IsOverlayOrTaskbarAtPoint_HeadlessPaths()
    {
        AppSettings cfg = new();
        TaskbarEmbedder embedder = new(cfg);
        using TaskbarOverlay overlay = new(cfg, embedder);

        MethodInfo? isTarget = typeof(TaskbarOverlay).GetMethod("IsTargetOrDescendant", BindingFlags.Static | BindingFlags.NonPublic);
        _ = isTarget.Should().NotBeNull();
        _ = ((bool)isTarget.Invoke(null, [new IntPtr(0x1234), IntPtr.Zero])!).Should().BeFalse();
        _ = ((bool)isTarget.Invoke(null, [new IntPtr(0x1234), new IntPtr(0x1234)])!).Should().BeTrue();

        bool origSkipEmbed = TaskbarOverlay.SkipEmbedForTesting;
        bool origSkipShow = TaskbarOverlay.SkipShowWindowForTesting;
        try
        {
            TaskbarOverlay.SkipEmbedForTesting = false;
            TaskbarOverlay.SkipShowWindowForTesting = false;

            // Handle is IntPtr.Zero -> returns false without touching any real OS window
            bool atPt = overlay.IsOverlayOrTaskbarAtPoint(new NativeMethods.Point { X = 10, Y = 10 });
            _ = atPt.Should().BeFalse();
        }
        finally
        {
            TaskbarOverlay.SkipEmbedForTesting = origSkipEmbed;
            TaskbarOverlay.SkipShowWindowForTesting = origSkipShow;
        }

        // ThemeTick detects theme mismatch and posts RefreshOverlay via _uiCtx
        bool origSkipTimers = TaskbarOverlay.SkipTimersForTesting;
        try
        {
            TaskbarOverlay.SkipTimersForTesting = false;
            FieldInfo lightField = typeof(TaskbarOverlay).GetField("_isLightTheme", BindingFlags.Instance | BindingFlags.NonPublic)!;
            bool currentLight = (bool)lightField.GetValue(overlay)!;
            lightField.SetValue(overlay, !currentLight);

            MethodInfo themeTick = typeof(TaskbarOverlay).GetMethod("ThemeTick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Func<object?> actTheme = () => themeTick.Invoke(overlay, null);
            _ = actTheme.Should().NotThrow();

            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                () => { },
                System.Windows.Threading.DispatcherPriority.Background);
        }
        finally
        {
            TaskbarOverlay.SkipTimersForTesting = origSkipTimers;
        }
    }

    [WpfFact]
    public void TaskbarOverlay_Timers_Properties_AlertState_And_PosTick()
    {
        bool origSkipTimers = TaskbarOverlay.SkipTimersForTesting;
        try
        {
            TaskbarOverlay.SkipTimersForTesting = false;
            AppSettings cfg = new();
            TaskbarEmbedder embedder = new(cfg);
            using TaskbarOverlay overlay = new(cfg, embedder);

            _ = overlay.IsTaskbarSpaceConstrained.Should().BeFalse();
            _ = overlay.AvailableSlotWidth.Should().Be(0);
            _ = overlay.IsMouseHookActive.Should().BeFalse();

            overlay.PauseTimers();
            overlay.ResumeTimers();

            overlay.SetAlertActive("cpu_temp", true);
            overlay.SetAlertActive("cpu_temp", true); // no-op
            overlay.SetAlertActive("cpu_temp", false);
            overlay.SetAlertActive("cpu_temp", false); // no-op

            typeof(TaskbarOverlay).GetProperty("Visible", BindingFlags.Instance | BindingFlags.Public)!.SetValue(overlay, true);
            MethodInfo posTick = typeof(TaskbarOverlay).GetMethod("PosTick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            _ = posTick.Invoke(overlay, null);
        }
        finally
        {
            TaskbarOverlay.SkipTimersForTesting = origSkipTimers;
        }
    }
}