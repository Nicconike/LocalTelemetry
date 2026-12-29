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

    [Fact]
    public void GetActiveGpuProcesses_WithMockNvmlDelegates_CoversResizeDedupAndExceptions()
    {
        try
        {
            GpuProcessMonitor.GetHandleByIndexFunc = (int _, out IntPtr dev) =>
            {
                dev = (IntPtr)0x1234;
                return 0;
            };
            GpuProcessMonitor.ResolveProcessNameFunc = pid => pid == 100 ? "Cyberpunk2077" : null;

            bool firstComputeCall = true;
            GpuProcessMonitor.GetComputeProcessesFunc = (IntPtr _, ref uint count, GpuProcessMonitor.NvmlProcessInfo[] infos) =>
            {
                if (firstComputeCall)
                {
                    firstComputeCall = false;
                    count = 2;
                    return 7; // NvmlErrorInsufficientSize
                }
                count = 2;
                infos[0] = new GpuProcessMonitor.NvmlProcessInfo { Pid = 4, UsedGpuMemory = 1024 };
                infos[1] = new GpuProcessMonitor.NvmlProcessInfo { Pid = 100, UsedGpuMemory = 512UL * 1024 * 1024 };
                return 0;
            };

            GpuProcessMonitor.GetGraphicsProcessesFunc = (IntPtr _, ref uint count, GpuProcessMonitor.NvmlProcessInfo[] infos) =>
            {
                count = 2;
                infos[0] = new GpuProcessMonitor.NvmlProcessInfo { Pid = 100, UsedGpuMemory = 1024UL * 1024 * 1024 }; // larger VRAM -> updates
                infos[1] = new GpuProcessMonitor.NvmlProcessInfo { Pid = 200, UsedGpuMemory = ulong.MaxValue };
                return 0;
            };

            List<GpuProcessInfo> procs = GpuProcessMonitor.GetActiveGpuProcesses(nvmlAvailable: true);
            Assert.Equal(2, procs.Count);
            Assert.Equal("Cyberpunk2077", procs[0].Name);
            Assert.Equal(1024, procs[0].UsedVramMb);
            Assert.Equal("pid:200", procs[1].Name);

            // Exception catch paths
            GpuProcessMonitor.GetHandleByIndexFunc = (int _, out IntPtr _) => throw new DllNotFoundException("no nvml");
            _ = GpuProcessMonitor.GetActiveGpuProcesses(nvmlAvailable: true);

            GpuProcessMonitor.GetHandleByIndexFunc = (int _, out IntPtr _) => throw new EntryPointNotFoundException("no ep");
            _ = GpuProcessMonitor.GetActiveGpuProcesses(nvmlAvailable: true);

            GpuProcessMonitor.GetHandleByIndexFunc = (int _, out IntPtr _) => throw new InvalidOperationException("err");
            _ = GpuProcessMonitor.GetActiveGpuProcesses(nvmlAvailable: true);
        }
        finally
        {
            GpuProcessMonitor.ResetHooks();
        }
    }
}