using System.Diagnostics;
using LocalTelemetry.Core.Hardware;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public sealed class GpuProcessMonitorTests
{
    [Fact]
    public void ParsePdhInstanceNames_ExtractsValidPidsAndDeduplicates()
    {
        string[] instances =
        [
            "pid_0_luid_0x00000000_0x00010000_phys_0_eng_0_engtype_3D",
            "pid_4_luid_0x00000000_0x00010000_phys_0_eng_0_engtype_3D",
            "pid_1234_luid_0x00000000_0x00010000_phys_0_eng_0_engtype_3D",
            "pid_1234_luid_0x00000000_0x00010000_phys_0_eng_1_engtype_Copy",
            "pid_5678_luid_0x00000000_0x00010000_phys_0_eng_0_engtype_3D",
            "pid_9999_luid_0x00000000_0x00010000_phys_0_eng_0_engtype_3D",
            "invalid_instance_name",
        ];

        List<GpuProcessInfo> result = GpuProcessMonitor.ParsePdhInstanceNames(
            instances,
            pid => pid switch
            {
                1234 => "Cyberpunk2077",
                5678 => "obs64",
                _ => null,
            });

        Assert.Equal(2, result.Count);
        Assert.Equal("Cyberpunk2077", result[0].Name);
        Assert.Equal("obs64", result[1].Name);
    }

    [Fact]
    public void ParsePdhInstanceNames_WithDefaultResolver_ResolvesCurrentProcess()
    {
        int currentPid = Environment.ProcessId;
        string expectedName = Process.GetCurrentProcess().ProcessName;
        string[] instances = [$"pid_{currentPid}_luid_0x00000000_0x00010000_phys_0_eng_0_engtype_3D"];

        List<GpuProcessInfo> result = GpuProcessMonitor.ParsePdhInstanceNames(instances);

        Assert.Single(result);
        Assert.Equal(currentPid, result[0].Pid);
        Assert.Equal(expectedName, result[0].Name);
    }

    [Fact]
    public void GetActiveGpuProcesses_DoesNotThrow_WithOrWithoutNvml()
    {
        List<GpuProcessInfo> withoutNvml = GpuProcessMonitor.GetActiveGpuProcesses(nvmlAvailable: false);
        List<GpuProcessInfo> withNvml = GpuProcessMonitor.GetActiveGpuProcesses(nvmlAvailable: true);

        Assert.NotNull(withoutNvml);
        Assert.NotNull(withNvml);
    }
}