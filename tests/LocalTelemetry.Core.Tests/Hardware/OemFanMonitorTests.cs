using LocalTelemetry.Core.Hardware;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public sealed class OemFanMonitorTests
{
    [Fact]
    public void OemFanMonitor_ConstructsQueriesAndDisposesSafely()
    {
        using OemFanMonitor monitor = new();

        (int cpuFan, int gpuFan) = monitor.GetFanSpeeds();

        Assert.True(cpuFan >= 0);
        Assert.True(gpuFan >= 0);

        monitor.Dispose();
        monitor.Dispose();

        (int cpuAfter, int gpuAfter) = monitor.GetFanSpeeds();
        Assert.Equal((0, 0), (cpuAfter, gpuAfter));
    }
}