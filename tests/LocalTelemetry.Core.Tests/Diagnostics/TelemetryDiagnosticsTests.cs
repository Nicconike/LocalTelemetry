using System.Runtime.Versioning;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Models;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.Core.Tests.Diagnostics;

[SupportedOSPlatform("windows")]
public sealed class TelemetryDiagnosticsTests
{
    [Fact]
    public void CompatibilityEvaluator_MarksActiveFallbackAndUnavailableCorrectly()
    {
        ISystemInfo sysInfo = DemoTelemetryProvider.SystemInfo;
        TelemetryProbeSnapshot probes = new(
            IsElevated: true,
            PawnIoInstalled: false,
            PawnIoConnected: false,
            NvmlActive: true,
            AdlActive: false,
            IgclActive: false,
            WddmActive: true,
            IntelPowerGadgetActive: true,
            SrumAvailable: true);

        CompatibilityReport report = TelemetryCompatibilityEvaluator.Evaluate(sysInfo, probes);

        Assert.True(report.IsElevated);
        Assert.Contains(report.Capabilities, c => c.Name == "CPU Temperature & MSR Power" && c.State == TelemetryProbeState.Fallback);
        Assert.Contains(report.Capabilities, c => c.Name == "NVIDIA GPU Telemetry" && c.State == TelemetryProbeState.Active);
        Assert.DoesNotContain(report.Capabilities, c => c.Name == "AMD GPU Telemetry");
        Assert.DoesNotContain(report.Capabilities, c => c.Name == "Intel GPU Telemetry");
        Assert.Contains(report.Capabilities, c => c.Name == "Battery Telemetry" && c.State == TelemetryProbeState.Active);
    }

    [Fact]
    public void CompatibilityEvaluator_HandlesDesktopWithoutBatteryOrElevation()
    {
        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        sysInfo.GetGpus().Returns([]);
        sysInfo.GetAllDisks().Returns([new DiskInfo { Model = "NVMe" }]);
        sysInfo.HasBattery().Returns(false);

        TelemetryProbeSnapshot probes = new(
            IsElevated: false,
            PawnIoInstalled: false,
            PawnIoConnected: false,
            NvmlActive: false,
            AdlActive: false,
            IgclActive: false,
            WddmActive: false,
            IntelPowerGadgetActive: false,
            SrumAvailable: false);

        CompatibilityReport report = TelemetryCompatibilityEvaluator.Evaluate(sysInfo, probes);

        Assert.Contains(report.Capabilities, c => c.Name == "Storage SMART Temperature" && c.State == TelemetryProbeState.Unavailable && c.Reason.Contains("administrator", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(report.Capabilities, c => c.Name == "Battery Telemetry");
        Assert.DoesNotContain(report.Capabilities, c => c.Category == "GPU");
    }

    [Fact]
    public void CompatibilityEvaluator_HandlesIntelGpuFallbackAndElevatedMissingSrum()
    {
        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        sysInfo.GetCpuVendor().Returns("Intel");
        sysInfo.GetGpus().Returns([(Name: "Intel UHD", Vendor: "Intel", IsDedicated: false, VramBytes: 512L, DriverVersion: "31.0")]);
        sysInfo.GetAllDisks().Returns([new DiskInfo { Model = "NVMe" }]);
        sysInfo.HasBattery().Returns(false);

        TelemetryProbeSnapshot fallbackProbes = new(
            IsElevated: true,
            PawnIoInstalled: true,
            PawnIoConnected: false,
            NvmlActive: false,
            AdlActive: false,
            IgclActive: false,
            WddmActive: true,
            IntelPowerGadgetActive: false,
            SrumAvailable: false);

        CompatibilityReport fallbackReport = TelemetryCompatibilityEvaluator.Evaluate(sysInfo, fallbackProbes);
        Assert.Contains(fallbackReport.Capabilities, c => c.Name == "Intel GPU Telemetry" && c.State == TelemetryProbeState.Fallback);
        Assert.Contains(fallbackReport.Capabilities, c => c.Name == "Windows Network History" && c.Reason.Contains("not found or locked"));
        Assert.Contains(fallbackReport.Capabilities, c => c.Name == "Storage SMART Temperature" && c.State == TelemetryProbeState.Active);

        TelemetryProbeSnapshot igclProbes = fallbackProbes with { IgclActive = true };
        CompatibilityReport igclReport = TelemetryCompatibilityEvaluator.Evaluate(sysInfo, igclProbes);
        Assert.Contains(igclReport.Capabilities, c => c.Name == "Intel GPU Telemetry" && c.State == TelemetryProbeState.Active);
    }

    [Fact]
    public void CompatibilityEvaluator_HidesIntegratedGpuWhenDedicatedGpuPresent()
    {
        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        sysInfo.GetCpuVendor().Returns("Intel");
        sysInfo.GetGpus().Returns([
            (Name: "Intel UHD Graphics", Vendor: "Intel", IsDedicated: false, VramBytes: 512L, DriverVersion: "32.0"),
            (Name: "NVIDIA GeForce RTX 5060 Laptop GPU", Vendor: "NVIDIA", IsDedicated: true, VramBytes: 8L * 1024 * 1024 * 1024, DriverVersion: "32.0"),
        ]);
        sysInfo.GetAllDisks().Returns([]);
        sysInfo.HasBattery().Returns(false);

        TelemetryProbeSnapshot probes = new(
            IsElevated: true,
            PawnIoInstalled: true,
            PawnIoConnected: true,
            NvmlActive: true,
            AdlActive: false,
            IgclActive: false,
            WddmActive: true,
            IntelPowerGadgetActive: false,
            SrumAvailable: true);

        CompatibilityReport report = TelemetryCompatibilityEvaluator.Evaluate(sysInfo, probes);

        Assert.Contains(report.Capabilities, c => c.Name == "NVIDIA GPU Telemetry" && c.State == TelemetryProbeState.Active);
        Assert.DoesNotContain(report.Capabilities, c => c.Name == "Intel GPU Telemetry");
    }

    [Fact]
    public void SanitizedReportExporter_RedactsSensitiveIdentifiers()
    {
        ISystemInfo sysInfo = DemoTelemetryProvider.SystemInfo;
        CompatibilityReport compat = TelemetryCompatibilityEvaluator.Evaluate(
            sysInfo,
            DemoTelemetryProvider.CreateSampleProbeSnapshot());
        AppSettings settings = new();

        string markdown = SanitizedReportExporter.ExportMarkdown(sysInfo, compat, settings, "1.3.0-rc.1");

        Assert.Contains("## LocalTelemetry Diagnostic Report", markdown, StringComparison.Ordinal);
        Assert.Contains("### Telemetry Compatibility", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("DEMO-SERIAL-0000", markdown, StringComparison.Ordinal);

        string sanitized = SanitizedReportExporter.SanitizeText(@"C:\Users\Alice\AppData\Local\test aa:bb:cc:dd:ee:ff");
        Assert.Equal(@"C:\Users\<redacted>\AppData\Local\test <mac-redacted>", sanitized);
    }

    [Fact]
    public void DemoTelemetryProvider_ProducesDeterministicSnapshots()
    {
        TelemetrySnapshot snap0 = DemoTelemetryProvider.CreateSampleSnapshot(0);
        TelemetrySnapshot snap1 = DemoTelemetryProvider.CreateSampleSnapshot(1);

        Assert.True(snap0.CpuUsagePct > 0);
        Assert.NotEmpty(snap0.GpuProcesses);
        Assert.Single(snap0.Disks);
        Assert.True(snap1.NetTotalBytes > snap0.NetTotalBytes);
    }

    [Fact]
    public void GpuProcessMonitor_ParsePdhInstanceNames_DeduplicatesAndFiltersSystemPids()
    {
        string[] instances =
        [
            "pid_0_luid_0x00000000_0x0001_phys_0_eng_0_engtype_3D",
            "pid_4_luid_0x00000000_0x0001_phys_0_eng_0_engtype_3D",
            "pid_1234_luid_0x00000000_0x0001_phys_0_eng_0_engtype_3D",
            "pid_1234_luid_0x00000000_0x0001_phys_0_eng_1_engtype_Copy",
            "pid_5678_luid_0x00000000_0x0001_phys_0_eng_0_engtype_VideoDecode",
        ];

        List<GpuProcessInfo> result = GpuProcessMonitor.ParsePdhInstanceNames(
            instances,
            pid => pid switch
            {
                1234 => "game",
                5678 => "browser",
                _ => null,
            });

        Assert.Equal(2, result.Count);
        Assert.Equal(["browser", "game"], [.. result.Select(p => p.Name)]);
    }

    [Fact]
    public void SanitizedReportExporter_IncludesFullDiagnosticContextAndHandlesEmptyHardware()
    {
        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        sysInfo.GetOsDisplayVersion().Returns("Windows 11");
        sysInfo.GetSystemTypeLabel().Returns("Desktop");
        sysInfo.GetSystemModel().Returns("Custom PC");
        sysInfo.GetCpuName().Returns("AMD Ryzen 9 7950X");
        sysInfo.GetCpuCoreCount().Returns(16);
        sysInfo.GetCpuThreadCount().Returns(32);
        sysInfo.GetInstalledRamGb().Returns(64.0);
        sysInfo.GetRamType().Returns("DDR5");
        sysInfo.GetRamSpeed().Returns("6000 MT/s");
        sysInfo.GetBiosVersion().Returns("1.0");
        sysInfo.GetBiosIsUefi().Returns(false);
        sysInfo.GetGpus().Returns([]);
        sysInfo.GetAllDisks().Returns([]);
        sysInfo.HasBattery().Returns(false);

        CompatibilityReport compat = new(DateTime.UtcNow, false, []);
        AppSettings cfg = new();
        cfg.Overlay.Visible = false;
        cfg.GamingOsd.Enabled = true;

        DiagnosticReportContext ctx = new(
            TargetRuntime: "net11.0-windows",
            DeploymentMode: "self-contained",
            CpuTdpWatts: 170,
            CpuPl2Watts: 230,
            PrimaryGpuTdp: "320 W",
            TaskbarSpaceConstrained: true,
            AvailableSlotWidth: 140,
            RecentLogErrors: ["[WARN] Sample warning", "[ERR] Sample error"]);

        string md = SanitizedReportExporter.ExportMarkdown(sysInfo, compat, cfg, appVersion: null, context: ctx);

        Assert.Contains("**App Version**: unknown", md);
        Assert.Contains("**Deployment**: self-contained", md);
        Assert.Contains("**Runtime**: net11.0-windows", md);
        Assert.Contains("170 W TDP (230 W Max)", md);
        Assert.Contains("Legacy", md);
        Assert.Contains("140 px slot", md);
        Assert.Contains("Recent Warnings & Errors (2)", md);
        Assert.Contains("Enabled (", md);
        Assert.Equal(string.Empty, SanitizedReportExporter.SanitizeText(null));

        // Cover complementary branches: CpuPl2Watts <= CpuTdpWatts, null GPU VRAM/driver/TGP, null disk temp, unconstrained slot
        sysInfo.GetGpus().Returns([("Intel Arc", "Intel", true, null, null)]);
        sysInfo.GetAllDisks().Returns([new DiskInfo { DiskIndex = 1, Model = "NVMe", BusType = "NVMe", HealthStatus = "Good", TemperatureC = null }]);
        DiagnosticReportContext ctx2 = new(
            TargetRuntime: "net11.0-windows",
            DeploymentMode: "framework-dependent",
            CpuTdpWatts: 65,
            CpuPl2Watts: 50,
            PrimaryGpuTdp: null,
            TaskbarSpaceConstrained: false,
            AvailableSlotWidth: 0,
            RecentLogErrors: []);

        string md2 = SanitizedReportExporter.ExportMarkdown(sysInfo, compat, cfg, appVersion: "1.0.0", context: ctx2);
        Assert.Contains("65 W TDP)", md2);
        Assert.Contains("**Taskbar Space Constrained**: No", md2);
    }
}