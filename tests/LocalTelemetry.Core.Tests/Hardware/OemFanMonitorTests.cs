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

    [Theory]
    [InlineData(0x0001001Eu, 3000)] // 30 * 100
    [InlineData(0x00010BB8u, 3000)] // 3000
    [InlineData(0x00000BB8u, 0)]    // missing valid bit 0x00010000
    [InlineData(0x0001FFFFu, 0)]    // > 20000
    public void ParseAsusDeviceStatus_DecodesRpmAndValidBit(uint status, int expected)
    {
        Assert.Equal(expected, OemFanMonitor.ParseAsusDeviceStatus(status));
    }

    [Fact]
    public void ParseLenovoFeatureValue_HandlesUintIntAndInvalidValues()
    {
        Assert.Equal(2400, OemFanMonitor.ParseLenovoFeatureValue(2400u));
        Assert.Equal(1800, OemFanMonitor.ParseLenovoFeatureValue(1800));
        Assert.Equal(0, OemFanMonitor.ParseLenovoFeatureValue(0u));
        Assert.Equal(0, OemFanMonitor.ParseLenovoFeatureValue(25000));
        Assert.Equal(0, OemFanMonitor.ParseLenovoFeatureValue(null));
    }
}