using System.IO.MemoryMappedFiles;
using System.Text;
using AwesomeAssertions;
using LocalTelemetry.App.Services;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Models;
using Xunit;

namespace LocalTelemetry.App.Tests.Services;

public sealed class LiveTelemetryIpcTests
{
    [Fact]
    public void LiveTelemetryIpc_PublishAndTryRead_RoundTripsSnapshotAndProbes()
    {
        LiveTelemetryIpc.DisposeShared();

        TelemetrySnapshot expectedSnap = new()
        {
            CpuUsagePct = 42.5f,
            GpuUsagePct = 77.0f,
            RamUsedGb = 16.0f,
        };
        TelemetryProbeSnapshot expectedProbes = new(
            IsElevated: true,
            PawnIoInstalled: true,
            PawnIoConnected: true,
            NvmlActive: true,
            AdlActive: false,
            IgclActive: false,
            WddmActive: true,
            IntelPowerGadgetActive: false,
            SrumAvailable: true);

        try
        {
            LiveTelemetryIpc.Publish(
                expectedSnap,
                expectedProbes,
                cpuTdpWatts: 65,
                cpuPl2Watts: 115,
                gpuTdpWatts: 220f,
                gpuMaxTdpWatts: 250f,
                taskbarSpaceConstrained: true,
                availableSlotWidth: 180);

            bool ok = LiveTelemetryIpc.TryRead(out TelemetrySnapshot? readSnap, out TelemetryProbeSnapshot? readProbes);
            _ = ok.Should().BeTrue();
            _ = readSnap.Should().NotBeNull();
            _ = readSnap.CpuUsagePct.Should().Be(42.5f);
            _ = readSnap.GpuUsagePct.Should().Be(77.0f);
            _ = readProbes.Should().NotBeNull();
            _ = readProbes.NvmlActive.Should().BeTrue();
            _ = readProbes.AdlActive.Should().BeFalse();

            bool okTdp = LiveTelemetryIpc.TryRead(
                out _,
                out _,
                out int? cpuTdp,
                out int? cpuPl2,
                out float? gpuTdp,
                out float? gpuMaxTdp);
            _ = okTdp.Should().BeTrue();
            _ = cpuTdp.Should().Be(65);
            _ = cpuPl2.Should().Be(115);
            _ = gpuTdp.Should().Be(220f);
            _ = gpuMaxTdp.Should().Be(250f);

            bool okSlot = LiveTelemetryIpc.TryReadSlotStatus(out bool constrained, out int slotWidth);
            _ = okSlot.Should().BeTrue();
            _ = constrained.Should().BeTrue();
            _ = slotWidth.Should().Be(180);
        }
        finally
        {
            LiveTelemetryIpc.DisposeShared();
        }
    }

    [Fact]
    public void LiveTelemetryIpc_EdgeCases_HandlesMissingMapInvalidLengthAndCorruptJson()
    {
        string suffix = Guid.NewGuid().ToString("N");
        string mapName = $"Local\\LT_TestMap_{suffix}";
        string mutexName = $"Local\\LT_TestMutex_{suffix}";
        LiveTelemetryIpc.DisposeShared();
        LiveTelemetryIpc.MapNameOverride = mapName;
        LiveTelemetryIpc.MutexNameOverride = mutexName;

        try
        {
            // Missing map -> FileNotFoundException -> false
            _ = LiveTelemetryIpc.TryRead(out _, out _).Should().BeFalse();

            using MemoryMappedFile mmf = MemoryMappedFile.CreateOrOpen(mapName, 128 * 1024);
            using Mutex mutex = new(false, mutexName);
            using MemoryMappedViewAccessor accessor = mmf.CreateViewAccessor(0, 128 * 1024);

            // Invalid length <= 0 -> false
            accessor.Write(0, -1);
            _ = LiveTelemetryIpc.TryRead(out _, out _).Should().BeFalse();

            // JSON "null" -> env is null -> false
            byte[] nullJson = Encoding.UTF8.GetBytes("null");
            accessor.Write(0, nullJson.Length);
            accessor.WriteArray(4, nullJson, 0, nullJson.Length);
            _ = LiveTelemetryIpc.TryRead(out _, out _).Should().BeFalse();

            // Corrupt JSON -> JsonException caught -> false
            byte[] badJson = Encoding.UTF8.GetBytes("{corrupt");
            accessor.Write(0, badJson.Length);
            accessor.WriteArray(4, badJson, 0, badJson.Length);
            _ = LiveTelemetryIpc.TryRead(out _, out _).Should().BeFalse();
        }
        finally
        {
            LiveTelemetryIpc.DisposeShared();
            LiveTelemetryIpc.MapNameOverride = @"Local\LocalTelemetry_LiveTelemetry";
            LiveTelemetryIpc.MutexNameOverride = @"Local\LocalTelemetry_LiveTelemetry_Mutex";
        }
    }
}