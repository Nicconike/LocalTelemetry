using AwesomeAssertions;
using LocalTelemetry.Core.Hardware.PawnIo;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware.PawnIo;

public class IntelMsrReaderTests
{
    [Fact]
    public void IntelMsrReader_ReadTemperature_WithNullDevice_ReturnsZero()
    {
        using IntelMsrReader reader = new(null!);
        reader.IsAvailable.Should().BeFalse();
        reader.ReadTemperature().Should().Be(0f);
    }

    [Fact]
    public void IntelMsrReader_ReadTemperature_WithMockTransport_CalculatesTjMaxMinusReadout()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();

        // MSR_IA32_TEMPERATURE_TARGET (0x1A2): tjMax = 100 in bits 16..23 (100 << 16 = 0x640000)
        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a.Length == 1 && a[0] == 0x1A2), 1)
                 .Returns([100UL << 16]);

        // MSR_IA32_PACKAGE_THERM_STATUS (0x1B1): digitalReadout = 40 in bits 16..23 (40 << 16 = 0x280000)
        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a.Length == 1 && a[0] == 0x1B1), 1)
                 .Returns([40UL << 16]);

        using IntelMsrReader reader = new(transport);
        reader.IsAvailable.Should().BeTrue();

        float temp = reader.ReadTemperature();
        temp.Should().Be(60.0f); // 100 - 40 = 60°C
    }

    [Fact]
    public void IntelMsrReader_ReadTemperature_HandlesEmptyAndZeroTjMax()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        transport.Execute("ioctl_read_msr", Arg.Any<ulong[]>(), 1).Returns([]);

        using IntelMsrReader reader = new(transport);
        reader.ReadTemperature().Should().Be(0f);

        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == 0x1A2), 1).Returns([0UL]);
        reader.ReadTemperature().Should().Be(0f);

        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == 0x1A2), 1).Returns([100UL << 16]);
        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == 0x1B1), 1).Returns([]);
        reader.ReadTemperature().Should().Be(0f);
    }

    [Fact]
    public void IntelMsrReader_ReadTjMaxC_CachesValidValue_AndHandlesNullOrEmpty()
    {
        using IntelMsrReader nullReader = new(null!);
        nullReader.ReadTjMaxC().Should().Be(0f);

        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == 0x1A2), 1).Returns([105UL << 16]);

        using IntelMsrReader reader = new(transport);
        reader.ReadTjMaxC().Should().Be(105f);
        reader.ReadTjMaxC().Should().Be(105f); // cached

        transport.Received(1).Execute("ioctl_read_msr", Arg.Any<ulong[]>(), 1);
    }

    [Theory]
    [InlineData(0UL, "")]
    [InlineData(0x1UL, "THRM")]
    [InlineData(1UL << 10, "PWR")]
    [InlineData((1UL << 10) | 0x1UL, "THRM PWR")]
    public void IntelMsrReader_ReadPackageLimitReason_ReturnsExpectedFlags(ulong statusValue, string expected)
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == 0x1B1), 1).Returns([statusValue]);

        using IntelMsrReader reader = new(transport);
        reader.ReadPackageLimitReason().Should().Be(expected);
    }

    [Fact]
    public void IntelMsrReader_Dispose_IsIdempotent_AndClearsAvailability()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        IntelMsrReader reader = new(transport);

        reader.ReadPackageLimitReason().Should().BeEmpty();
        reader.Dispose();
        reader.Dispose();

        reader.IsAvailable.Should().BeFalse();
        reader.ReadPackageLimitReason().Should().BeEmpty();
    }
}