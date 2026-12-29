using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using LocalTelemetry.Core.Diagnostics;

namespace LocalTelemetry.Core.Hardware;

/// <summary>Describes an active process using a discrete GPU.</summary>
/// <param name="Pid">Operating system process identifier.</param>
/// <param name="Name">Resolved executable/process name.</param>
/// <param name="UsedVramMb">Dedicated VRAM consumed in megabytes, or 0 if unavailable.</param>
public sealed record GpuProcessInfo(int Pid, string Name, long UsedVramMb);

/// <summary>
/// Queries active discrete GPU processes via NVML (compute + graphics running processes)
/// with a Windows PDH <c>GPU Engine</c> counter fallback.
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class GpuProcessMonitor
{
    private const int NvmlErrorInsufficientSize = 7;

    [GeneratedRegex(@"^pid_(\d+)_", RegexOptions.IgnoreCase)]
    private static partial Regex PdhPidRegex();

    [StructLayout(LayoutKind.Sequential)]
    internal struct NvmlProcessInfo
    {
        public uint Pid;
        public ulong UsedGpuMemory;
        public uint GpuInstanceId;
        public uint ComputeInstanceId;
    }

    internal delegate int GetHandleByIndexDelegate(int index, out IntPtr device);
    internal delegate int GetRunningProcessesDelegate(IntPtr device, ref uint infoCount, NvmlProcessInfo[] infos);

    internal static GetHandleByIndexDelegate GetHandleByIndexFunc { get; set; } = nvmlDeviceGetHandleByIndex;
    internal static GetRunningProcessesDelegate GetComputeProcessesFunc { get; set; } = nvmlDeviceGetComputeRunningProcesses_v2;
    internal static GetRunningProcessesDelegate GetGraphicsProcessesFunc { get; set; } = nvmlDeviceGetGraphicsRunningProcesses_v2;
    internal static Func<int, string?> ResolveProcessNameFunc { get; set; } = ResolveProcessName;

    internal static void ResetHooks()
    {
        GetHandleByIndexFunc = nvmlDeviceGetHandleByIndex;
        GetComputeProcessesFunc = nvmlDeviceGetComputeRunningProcesses_v2;
        GetGraphicsProcessesFunc = nvmlDeviceGetGraphicsRunningProcesses_v2;
        ResolveProcessNameFunc = ResolveProcessName;
    }

    /// <summary>Returns active processes using the discrete GPU, deduplicated by PID.</summary>
    public static List<GpuProcessInfo> GetActiveGpuProcesses(bool nvmlAvailable)
    {
        if (nvmlAvailable)
        {
            List<GpuProcessInfo> nvmlProcs = QueryNvmlProcesses();
            if (nvmlProcs.Count > 0)
            {
                return nvmlProcs;
            }
        }

        return QueryPdhGpuProcesses();
    }

    /// <summary>Extracts unique PIDs from PDH <c>GPU Engine</c> instance names and resolves their process names.</summary>
    internal static List<GpuProcessInfo> ParsePdhInstanceNames(
        IEnumerable<string> instanceNames,
        Func<int, string?>? nameResolver = null)
    {
        Func<int, string?> resolve = nameResolver ?? ResolveProcessName;
        Dictionary<int, GpuProcessInfo> byPid = [];

        foreach (string instance in instanceNames)
        {
            Match match = PdhPidRegex().Match(instance);
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out int pid) || pid <= 4 || byPid.ContainsKey(pid))
            {
                continue;
            }

            string? name = resolve(pid);
            if (!string.IsNullOrWhiteSpace(name))
            {
                byPid[pid] = new GpuProcessInfo(pid, name, 0);
            }
        }

        return [.. byPid.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Take(12)];
    }

    private static List<GpuProcessInfo> QueryNvmlProcesses()
    {
        Dictionary<int, GpuProcessInfo> byPid = [];
        try
        {
            if (GetHandleByIndexFunc(0, out IntPtr device) != 0 || device == IntPtr.Zero)
            {
                return [];
            }

            CollectNvmlProcessList(device, isCompute: true, byPid);
            CollectNvmlProcessList(device, isCompute: false, byPid);
        }
        catch (DllNotFoundException ex)
        {
            Log.Debug(ex, "nvml.dll unavailable for GPU process query");
        }
        catch (EntryPointNotFoundException ex)
        {
            Log.Debug(ex, "NVML process query entry point unavailable");
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed querying NVML running processes");
        }

        return [.. byPid.Values.OrderByDescending(p => p.UsedVramMb).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
    }

    private static void CollectNvmlProcessList(IntPtr device, bool isCompute, Dictionary<int, GpuProcessInfo> byPid)
    {
        uint count = 16;
        NvmlProcessInfo[] buffer = new NvmlProcessInfo[count];
        int status = isCompute
            ? GetComputeProcessesFunc(device, ref count, buffer)
            : GetGraphicsProcessesFunc(device, ref count, buffer);

        if (status == NvmlErrorInsufficientSize && count > 0)
        {
            buffer = new NvmlProcessInfo[count];
            status = isCompute
                ? GetComputeProcessesFunc(device, ref count, buffer)
                : GetGraphicsProcessesFunc(device, ref count, buffer);
        }

        if (status != 0 || count == 0)
        {
            return;
        }

        int limit = (int)Math.Min(count, (uint)buffer.Length);
        for (int i = 0; i < limit; i++)
        {
            int pid = unchecked((int)buffer[i].Pid);
            if (pid <= 4)
            {
                continue;
            }

            long vramMb = buffer[i].UsedGpuMemory is > 0 and < ulong.MaxValue
                ? (long)(buffer[i].UsedGpuMemory / (1024 * 1024))
                : 0;

            if (byPid.TryGetValue(pid, out GpuProcessInfo? existing))
            {
                if (vramMb > existing.UsedVramMb)
                {
                    byPid[pid] = existing with { UsedVramMb = vramMb };
                }
                continue;
            }

            string name = ResolveProcessNameFunc(pid) ?? $"pid:{pid}";
            byPid[pid] = new GpuProcessInfo(pid, name, vramMb);
        }
    }

    private static List<GpuProcessInfo> QueryPdhGpuProcesses()
    {
        try
        {
            PerformanceCounterCategory category = new("GPU Engine");
            string[] instances = category.GetInstanceNames();
            return ParsePdhInstanceNames(instances);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "PDH GPU Engine instance query unavailable");
            return [];
        }
    }

    private static string? ResolveProcessName(int pid)
    {
        try
        {
            using Process proc = Process.GetProcessById(pid);
            return proc.ProcessName;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, $"Failed resolving process name for PID {pid}");
            return null;
        }
    }

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetHandleByIndex(int index, out IntPtr device);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetComputeRunningProcesses_v2(
        IntPtr device,
        ref uint infoCount,
        [Out] NvmlProcessInfo[] infos);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetGraphicsRunningProcesses_v2(
        IntPtr device,
        ref uint infoCount,
        [Out] NvmlProcessInfo[] infos);
}