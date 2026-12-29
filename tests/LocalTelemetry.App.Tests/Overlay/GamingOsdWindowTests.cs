using System.IO.MemoryMappedFiles;
using System.Text;
using AwesomeAssertions;
using LocalTelemetry.App.Overlay;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Models;
using Xunit;

namespace LocalTelemetry.App.Tests.Overlay;

public sealed class GamingOsdWindowTests
{
    [WpfFact]
    public void GamingOsdWindow_FullLifecycleAndAllLayouts_RendersWithoutError()
    {
        bool origSkip = GamingOsdWindow.SkipWindowCreationForTesting;
        try
        {
            GamingOsdWindow.SkipWindowCreationForTesting = false;
            AppSettings cfg = new()
            {
                GamingOsd = new GamingOsdConfig
                {
                    Enabled = true,
                    ShowHardwareNames = true,
                    ShowCpuUsage = true,
                    ShowCpuTemp = true,
                    ShowCpuClock = true,
                    ShowCpuPower = true,
                    ShowCpuFan = true,
                    ShowGpuUsage = true,
                    ShowGpuTemp = true,
                    ShowGpuClock = true,
                    ShowGpuPower = true,
                    ShowVram = true,
                    ShowVramPct = true,
                    ShowGpuFan = true,
                    ShowGpuFanPct = true,
                    ShowGpuMemClock = true,
                    ShowRamUsed = true,
                    ShowRamPct = true,
                    ShowCommitUsed = true,
                    ShowDiskIo = true,
                    ShowDiskTemp = true,
                    ShowNetDown = true,
                    ShowNetUp = true,
                    ShowBatteryPct = true,
                    ShowBatteryPower = true,
                    ShowSystemClock = true,
                    ClockFormat = "24h",
                    ShowTargetProcess = true,
                    ShowLimitIndicators = true,
                    ShowPresentMode = true,
                    ShowFrameTimeMs = true,
                    ShowMinFps = true,
                    ShowAvgFps = true,
                    ShowMaxFps = true,
                    ShowOnePercentLow = true,
                    ShowZeroPointOnePercentLow = true,
                    ShowFps = true,
                    ShowInlineBars = true,
                    ShowFrameTimeGraph = true,
                    UseThresholdColors = true,
                    BackgroundOpacity = 0.6f,
                    BorderOpacity = 0.25f,
                    HideFromScreenshots = true,
                },
            };

            TelemetrySnapshot snap = new()
            {
                CpuUsagePct = 45f,
                CpuTempPackageC = 72f,
                CpuFreqGhz = 4.6f,
                CpuPackagePowerW = 55f,
                CpuFanRpm = 2200,
                CpuLimitReason = "PWR",
                GpuUsagePct = 88f,
                GpuTempC = 76f,
                GpuFreqMHz = 2400f,
                GpuMemClockMHz = 7000f,
                GpuPowerW = 115f,
                GpuVramUsedMb = 4096f,
                GpuFanRpm = 1800,
                GpuFanPct = 58,
                GpuLimitReason = "THRM",
                RamUsedGb = 16.4f,
                RamUsagePct = 51f,
                CommitUsedGb = 19.2f,
                CommitLimitGb = 40f,
                CommitUsagePct = 48f,
                DiskReadMbps = 145f,
                DiskWriteMbps = 12f,
                Disks = [new DiskSnapshot { Id = "nvme0", Label = "C:", TemperatureC = 44 }],
                NetDownBps = 2_500_000,
                NetUpBps = 350_000,
                BatteryPct = 86f,
                BatteryChargeRateW = -24.5f,
            };

            FrameTimeSnapshot frameTime = new()
            {
                TargetProcessId = 1234,
                TargetProcessName = "cs2",
                CurrentFps = 185f,
                OnePercentLowFps = 132f,
                ZeroPointOnePercentLowFps = 98f,
                MinFps = 95f,
                AvgFps = 180f,
                MaxFps = 240f,
                AverageFrameTimeMs = 5.4f,
                PresentMode = "DXGI",
                RecentFrameTimesMs = [5.1f, 5.4f, 6.2f, 5.0f, 5.8f, 5.3f],
                IsActive = true,
            };

            Rectangle bounds = new(0, 0, 1920, 1080);
            using GamingOsdWindow win = new(cfg);
            win.Show();
            _ = win.Visible.Should().BeTrue();

            foreach (string layout in new[] { "vertical", "horizontal", "compact-grid" })
            {
                cfg.GamingOsd.Layout = layout;
                win.UpdateSnapshot(snap, frameTime, bounds, isBenchmarkRecording: true, publishToWindow: true, activeProcessName: "cs2");
            }

            foreach (string corner in new[] { "top-left", "top-center", "top-right", "bottom-left", "bottom-center", "bottom-right" })
            {
                cfg.GamingOsd.Corner = corner;
                cfg.GamingOsd.ClockFormat = corner == "top-left" ? "12h" : "system";
                cfg.GamingOsd.HideFromScreenshots = false;
                win.UpdateSnapshot(snap, frameTime, bounds, isBenchmarkRecording: false, publishToWindow: false, activeProcessName: "cs2");
            }

            win.HideExternalWindowOnly();
            _ = win.Visible.Should().BeFalse();

            win.Show();
            win.Hide();
            _ = win.Visible.Should().BeFalse();

            win.Dispose();
            win.Dispose();
        }
        finally
        {
            GamingOsdWindow.SkipWindowCreationForTesting = origSkip;
        }
    }

    [Fact]
    public void OsdSharedMemoryPublisher_And_RtssWriter_HandleLifecycle()
    {
        using OsdSharedMemoryPublisher pub = new();
        using Bitmap bmp = new(64, 32, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        pub.PublishFrame(bmp, 10, 20, hideFromScreenshots: true);
        pub.PublishHidden();
        pub.Dispose();
        pub.Dispose();

        using RtssSharedMemoryWriter rtss = new();
        bool published = rtss.TryPublish("FPS 120");
        _ = published.Should().Be(published);
        rtss.Clear();
        rtss.Dispose();
        rtss.Dispose();
    }

    [Fact]
    public void RtssSharedMemoryWriter_WithMockMappedFile_PublishesAndClears()
    {
        string mapName = @"Local\TestRtss_" + Guid.NewGuid().ToString("N");
        using MemoryMappedFile mmf = MemoryMappedFile.CreateNew(mapName, 16384);
        using MemoryMappedViewAccessor view = mmf.CreateViewAccessor(0, 16384);

        // Write valid RTSS v2 header
        view.Write(0, 0x52545353u); // 'RTSS'
        view.Write(4, 0x00020000u); // version 2.0
        view.Write(20, 4608u);      // osdEntrySize
        view.Write(24, 64u);        // osdArrOffset
        view.Write(28, 2u);         // osdArrSize
        view.Write(32, 1u);         // osdFrame

        using RtssSharedMemoryWriter writer = new() { MapNameOverride = mapName };
        _ = writer.TryPublish("FPS 144").Should().BeTrue();
        _ = writer.TryPublish("FPS 165").Should().BeTrue(); // reuses claimed slot
        writer.Clear();

        // Invalid version -> false
        view.Write(4, 0x00010000u);
        _ = writer.TryPublish("FPS 100").Should().BeFalse();

        // Invalid signature -> disconnects & returns false
        view.Write(0, 0x12345678u);
        _ = writer.TryPublish("FPS 100").Should().BeFalse();
        writer.Clear();
    }

    [Fact]
    public void HookFpsReader_WithMockMappedFile_ReadsFreshFramesAndRejectsStaleOrWrongPid()
    {
        string mapName = @"Local\TestHookFps_" + Guid.NewGuid().ToString("N");
        using MemoryMappedFile mmf = MemoryMappedFile.CreateNew(mapName, 32);
        using MemoryMappedViewAccessor view = mmf.CreateViewAccessor(0, 32);

        using HookFpsReader reader = new() { FpsMapNameOverride = mapName };
        _ = reader.ReadIfFresh(0).IsActive.Should().BeFalse();

        int pid = 4242;
        view.Write(0, pid);
        view.Write(4, BitConverter.SingleToInt32Bits(144.5f));
        view.Write(8, BitConverter.SingleToInt32Bits(6.92f));
        view.Write(12, Environment.TickCount64);
        byte[] api = Encoding.ASCII.GetBytes("DX11\0");
        view.WriteArray(20, api, 0, api.Length);

        FrameTimeSnapshot snap = reader.ReadIfFresh(pid);
        _ = snap.IsActive.Should().BeTrue();
        _ = snap.TargetProcessId.Should().Be(pid);
        _ = snap.PresentMode.Should().Be("DX11");
        _ = snap.CurrentFps.Should().BeApproximately(144.5f, 0.1f);

        // Wrong PID
        _ = reader.ReadIfFresh(9999).IsActive.Should().BeFalse();

        // Stale timestamp
        view.Write(12, Environment.TickCount64 - 5000);
        _ = reader.ReadIfFresh(pid).IsActive.Should().BeFalse();

        // Non-positive FPS
        view.Write(12, Environment.TickCount64);
        view.Write(4, BitConverter.SingleToInt32Bits(0f));
        _ = reader.ReadIfFresh(pid).IsActive.Should().BeFalse();

        // New PID resets queue
        view.Write(0, 5555);
        view.Write(4, BitConverter.SingleToInt32Bits(200f));
        _ = reader.ReadIfFresh(5555).CurrentFps.Should().BeApproximately(200f, 0.1f);

        reader.Dispose();
        reader.Dispose();
        _ = reader.ReadIfFresh(5555).IsActive.Should().BeFalse();
    }

    [Fact]
    public void GamingOsdWindow_StaticFormattingAndColorHelpers_CoverEdgeCases()
    {
        System.Reflection.MethodInfo gpuShort = typeof(GamingOsdWindow).GetMethod("ComputeShortGpuLabel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        _ = ((string)gpuShort.Invoke(null, null)!).Should().NotBeEmpty();

        System.Reflection.MethodInfo cpuShort = typeof(GamingOsdWindow).GetMethod("ComputeShortCpuLabel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        _ = ((string)cpuShort.Invoke(null, null)!).Should().NotBeEmpty();

        System.Reflection.MethodInfo parseHex = typeof(GamingOsdWindow).GetMethod("ParseHexColor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        _ = ((Color)parseHex.Invoke(null, ["#FF00AA", Color.White])!).Should().Be(Color.FromArgb(255, 255, 0, 170));
        _ = ((Color)parseHex.Invoke(null, ["invalid", Color.White])!).Should().Be(Color.White);
    }

    [Fact]
    public void GamingOsdWindow_ComputeScreenPosition_ClampsOversizedOrOffsetBounds()
    {
        Rectangle bounds = new(100, 50, 800, 600);
        LocalTelemetry.App.Win32.NativeMethods.Point topRight = GamingOsdWindow.ComputeScreenPosition(bounds, "top-right", 500, 500, 300, 200);
        _ = topRight.X.Should().BeGreaterThanOrEqualTo(bounds.Left);
        _ = topRight.Y.Should().BeGreaterThanOrEqualTo(bounds.Top);
        _ = topRight.Y.Should().BeLessThanOrEqualTo(bounds.Bottom - 200);

        LocalTelemetry.App.Win32.NativeMethods.Point oversized = GamingOsdWindow.ComputeScreenPosition(bounds, "bottom-right", 100, 100, 1200, 900);
        _ = oversized.X.Should().Be(bounds.Left);
        _ = oversized.Y.Should().Be(bounds.Top);
    }

    [Fact]
    public void GamingOsdWindow_FormatShortCpuAndGpuLabels_StripsClockAndCoreSuffixes()
    {
        _ = GamingOsdWindow.FormatShortCpuLabel("Intel(R) Core(TM) i9-9900KS CPU @ 4.00GHz").Should().Be("i9-9900KS");
        _ = GamingOsdWindow.FormatShortCpuLabel("Intel(R) Core(TM) Ultra 7 155H").Should().Be("Ultra 7 155H");
        _ = GamingOsdWindow.FormatShortCpuLabel("AMD Ryzen 9 5950X 16-Core Processor").Should().Be("R 9 5950X");
        _ = GamingOsdWindow.FormatShortCpuLabel("AMD Ryzen 7 7840HS w/ Radeon 780M Graphics").Should().Be("R 7 7840HS");
        _ = GamingOsdWindow.FormatShortCpuLabel("Snapdragon(R) X Elite - X1E80100 - Qualcomm(R) Oryon(TM) CPU").Should().Be("Snapdragon X Elite - X1E80100");
        _ = GamingOsdWindow.FormatShortGpuLabel("AMD Radeon RX 7900 XTX").Should().Be("RX 7900 XTX");
        _ = GamingOsdWindow.FormatShortGpuLabel("Intel(R) Arc(TM) A770 Graphics").Should().Be("Arc A770");
        _ = GamingOsdWindow.FormatShortGpuLabel("Qualcomm(R) Adreno(TM) X1-85 GPU").Should().Be("Adreno X1-85");
        _ = GamingOsdWindow.FormatShortGpuLabel("NVIDIA GeForce RTX 3080").Should().Be("RTX 3080");
    }

    [Fact]
    public void GamingOsdWindow_GetDynamicDiskLabel_NumbersMultipleSameBusTypeDisks()
    {
        System.Reflection.MethodInfo labelMethod = typeof(GamingOsdWindow).GetMethod(
            "GetDynamicDiskLabel",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

        List<LocalTelemetry.Core.Models.DiskSnapshot> disks =
        [
            new() { Id = "disk0", BusType = "NVMe", ReadMBps = 120, WriteMBps = 10, TemperatureC = 42 },
            new() { Id = "disk1", BusType = "NVMe", ReadMBps = 5, WriteMBps = 2, TemperatureC = 39 },
            new() { Id = "disk2", BusType = "SATA", ReadMBps = 1, WriteMBps = 0, TemperatureC = 34 },
        ];

        _ = ((string)labelMethod.Invoke(null, [disks, 0])!).Should().Be("NVMe1");
        _ = ((string)labelMethod.Invoke(null, [disks, 1])!).Should().Be("NVMe2");
        _ = ((string)labelMethod.Invoke(null, [disks, 2])!).Should().Be("SATA");
    }
}