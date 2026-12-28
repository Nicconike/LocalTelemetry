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
            LiveTelemetryIpc.Publish(expectedSnap, expectedProbes);
            bool ok = LiveTelemetryIpc.TryRead(out TelemetrySnapshot? readSnap, out TelemetryProbeSnapshot? readProbes);

            _ = ok.Should().BeTrue();
            _ = readSnap.Should().NotBeNull();
            _ = readSnap.CpuUsagePct.Should().Be(42.5f);
            _ = readSnap.GpuUsagePct.Should().Be(77.0f);
            _ = readProbes.Should().NotBeNull();
            _ = readProbes.NvmlActive.Should().BeTrue();
            _ = readProbes.AdlActive.Should().BeFalse();
        }
        finally
        {
            LiveTelemetryIpc.DisposeShared();
        }
    }
}