using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using System.Text.Json;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.App.Services;

/// <summary>
/// Cross-process shared-memory IPC channel that shares the latest <see cref="TelemetrySnapshot"/>
/// and <see cref="TelemetryProbeSnapshot"/> between the main telemetry process and out-of-process Settings UI.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class LiveTelemetryIpc
{
    private const string MapName = @"Local\LocalTelemetry_LiveTelemetry";
    private const string MutexName = @"Local\LocalTelemetry_LiveTelemetry_Mutex";
    private const int CapacityBytes = 128 * 1024;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static MemoryMappedFile? _publisherMap;
    private static Mutex? _publisherMutex;
    private static bool _loggedPublishError;
    private static bool _loggedReadError;

    internal static string MapNameOverride { get; set; } = MapName;
    internal static string MutexNameOverride { get; set; } = MutexName;

    private sealed record LiveEnvelope(
        TelemetrySnapshot Snapshot,
        TelemetryProbeSnapshot? Probes,
        int? CpuTdpWatts = null,
        int? CpuPl2Watts = null,
        float? GpuTdpWatts = null,
        float? GpuMaxTdpWatts = null,
        bool TaskbarSpaceConstrained = false,
        int AvailableSlotWidth = 0);

    /// <summary>Publishes the latest snapshot, probe state, and TDP/TGP limits into shared memory.</summary>
    public static void Publish(
        TelemetrySnapshot snapshot,
        TelemetryProbeSnapshot? probes,
        int? cpuTdpWatts = null,
        int? cpuPl2Watts = null,
        float? gpuTdpWatts = null,
        float? gpuMaxTdpWatts = null,
        bool taskbarSpaceConstrained = false,
        int availableSlotWidth = 0)
    {
        try
        {
            _publisherMutex ??= new Mutex(false, MutexNameOverride);
            _publisherMap ??= MemoryMappedFile.CreateOrOpen(MapNameOverride, CapacityBytes);

            byte[] utf8 = JsonSerializer.SerializeToUtf8Bytes(
                new LiveEnvelope(
                    snapshot,
                    probes,
                    cpuTdpWatts,
                    cpuPl2Watts,
                    gpuTdpWatts,
                    gpuMaxTdpWatts,
                    taskbarSpaceConstrained,
                    availableSlotWidth),
                JsonOpts);
            if (utf8.Length + 4 > CapacityBytes)
            {
                return;
            }

            if (!_publisherMutex.WaitOne(50))
            {
                return;
            }

            try
            {
                using MemoryMappedViewAccessor accessor = _publisherMap.CreateViewAccessor(0, CapacityBytes);
                accessor.Write(0, utf8.Length);
                accessor.WriteArray(4, utf8, 0, utf8.Length);
            }
            finally
            {
                _publisherMutex.ReleaseMutex();
            }
        }
        catch (Exception ex)
        {
            if (!_loggedPublishError)
            {
                _loggedPublishError = true;
                Log.Debug(ex, "Failed publishing live telemetry to shared memory");
            }
        }
    }

    /// <summary>Reads the latest snapshot and probe state published by the main telemetry process.</summary>
    public static bool TryRead(out TelemetrySnapshot? snapshot, out TelemetryProbeSnapshot? probes)
    {
        return TryRead(out snapshot, out probes, out _, out _, out _, out _, out _, out _);
    }

    /// <summary>Reads the latest snapshot, probe state, and TDP/TGP limits published by the main telemetry process.</summary>
    public static bool TryRead(
        out TelemetrySnapshot? snapshot,
        out TelemetryProbeSnapshot? probes,
        out int? cpuTdpWatts,
        out int? cpuPl2Watts,
        out float? gpuTdpWatts,
        out float? gpuMaxTdpWatts)
    {
        return TryRead(out snapshot, out probes, out cpuTdpWatts, out cpuPl2Watts, out gpuTdpWatts, out gpuMaxTdpWatts, out _, out _);
    }

    /// <summary>Reads all fields published by the main telemetry process.</summary>
    public static bool TryRead(
        out TelemetrySnapshot? snapshot,
        out TelemetryProbeSnapshot? probes,
        out int? cpuTdpWatts,
        out int? cpuPl2Watts,
        out float? gpuTdpWatts,
        out float? gpuMaxTdpWatts,
        out bool taskbarSpaceConstrained,
        out int availableSlotWidth)
    {
        snapshot = null;
        probes = null;
        cpuTdpWatts = null;
        cpuPl2Watts = null;
        gpuTdpWatts = null;
        gpuMaxTdpWatts = null;
        taskbarSpaceConstrained = false;
        availableSlotWidth = 0;
        try
        {
            using MemoryMappedFile map = MemoryMappedFile.OpenExisting(MapNameOverride);
            using Mutex mutex = Mutex.OpenExisting(MutexNameOverride);
            if (!mutex.WaitOne(50))
            {
                return false;
            }

            byte[] buffer;
            try
            {
                using MemoryMappedViewAccessor accessor = map.CreateViewAccessor(0, CapacityBytes);
                int length = accessor.ReadInt32(0);
                if (length <= 0 || length + 4 > CapacityBytes)
                {
                    return false;
                }

                buffer = new byte[length];
                accessor.ReadArray(4, buffer, 0, length);
            }
            finally
            {
                mutex.ReleaseMutex();
            }

            LiveEnvelope? env = JsonSerializer.Deserialize<LiveEnvelope>(buffer, JsonOpts);
            if (env is null)
            {
                return false;
            }

            snapshot = env.Snapshot;
            probes = env.Probes;
            cpuTdpWatts = env.CpuTdpWatts;
            cpuPl2Watts = env.CpuPl2Watts;
            gpuTdpWatts = env.GpuTdpWatts;
            gpuMaxTdpWatts = env.GpuMaxTdpWatts;
            taskbarSpaceConstrained = env.TaskbarSpaceConstrained;
            availableSlotWidth = env.AvailableSlotWidth;
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch (Exception ex)
        {
            if (!_loggedReadError)
            {
                _loggedReadError = true;
                Log.Debug(ex, "Failed reading live telemetry from shared memory");
            }
            return false;
        }
    }

    /// <summary>Reads the latest taskbar slot status published by the main telemetry process.</summary>
    public static bool TryReadSlotStatus(out bool taskbarSpaceConstrained, out int availableSlotWidth)
    {
        return TryRead(out _, out _, out _, out _, out _, out _, out taskbarSpaceConstrained, out availableSlotWidth);
    }

    /// <summary>Releases publisher shared-memory resources on application shutdown.</summary>
    public static void DisposeShared()
    {
        _publisherMap?.Dispose();
        _publisherMap = null;
        _publisherMutex?.Dispose();
        _publisherMutex = null;
    }
}