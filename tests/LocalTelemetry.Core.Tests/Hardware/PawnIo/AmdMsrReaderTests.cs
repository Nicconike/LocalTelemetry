using AwesomeAssertions;
using LocalTelemetry.Core.Hardware.PawnIo;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware.PawnIo;

public class AmdMsrReaderTests
{
    [Fact]
    public void AmdMsrReader_ReadTemperature_WithNullDevice_ReturnsZero()
    {
        using AmdMsrReader reader = new(null!);
        reader.IsAvailable.Should().BeFalse();
        reader.ReadTemperature().Should().Be(0f);
    }

    [Fact]
    public void AmdMsrReader_ReadTemperature_WithMockTransport_ParsesTemperature()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();

        // ioctl_resolve_pm_table -> returns version & base
        transport.Execute("ioctl_resolve_pm_table", null, 2).Returns([1, 0x1000]);

        // ioctl_update_pm_table -> returns 1
        transport.Execute("ioctl_update_pm_table", null, 0).Returns([1]);

        // ioctl_read_pm_table -> returns table entries with raw temp (e.g. 50000 -> 50.0°C)
        ulong[] table = new ulong[128];
        table[0] = 50000; // 50.0°C
        transport.Execute("ioctl_read_pm_table", null, 128).Returns(table);

        using AmdMsrReader reader = new(transport);
        reader.IsAvailable.Should().BeTrue();

        float temp = reader.ReadTemperature();
        temp.Should().Be(50.0f);
    }

    [Fact]
    public void AmdMsrReader_ReadTemperature_WithSmn_ParsesTemperature()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();

        // 56.0°C -> 56.0 / 0.125 = 448 (0x1C0)
        // Shift left by 21 bits: 448 << 21 = 0x38000000
        ulong rawSmn = 448UL << 21;
        transport.Execute("ioctl_read_smn", Arg.Any<ulong[]>(), 1).Returns([rawSmn]);

        using AmdMsrReader reader = new(transport);
        reader.IsAvailable.Should().BeTrue();

        float temp = reader.ReadTemperature();
        temp.Should().Be(56.0f);
    }

    [Fact]
    public void AmdMsrReader_ReadTemperature_CoversPmTableHiWordAndFailureFallbacks()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();

        // SMN returns out-of-range temperature (5 * 0.125 = 0.625°C < 10°C)
        transport.Execute("ioctl_read_smn", Arg.Any<ulong[]>(), 1).Returns([5UL << 21]);

        // PM table: resolve fails (length < 2)
        transport.Execute("ioctl_resolve_pm_table", null, 2).Returns([]);
        using AmdMsrReader reader = new(transport);
        reader.ReadTemperature().Should().Be(0f);

        // PM table: resolve succeeds, update fails
        transport.Execute("ioctl_resolve_pm_table", null, 2).Returns([1, 0x1000]);
        transport.Execute("ioctl_update_pm_table", null, 0).Returns([]);
        reader.ReadTemperature().Should().Be(0f);

        // PM table: update succeeds, read returns empty
        transport.Execute("ioctl_update_pm_table", null, 0).Returns([1]);
        transport.Execute("ioctl_read_pm_table", null, 128).Returns([]);
        reader.ReadTemperature().Should().Be(0f);

        // PM table: hi != lo where hi has higher temperature (55.0°C in hi, 40.0°C in lo)
        ulong[] table = [(55000UL << 32) | 40000UL];
        transport.Execute("ioctl_read_pm_table", null, 128).Returns(table);
        reader.ReadTemperature().Should().Be(55.0f);

        // Double dispose is safe
        reader.Dispose();
        reader.Dispose();
    }

    [Theory]
    [InlineData(0u, "")]
    [InlineData(0xFFFFFFFFu, "")]
    [InlineData(0x00000001u, "")]
    [InlineData(0x00000010u, "THRM")]
    public void AmdMsrReader_FormatHtcStatus_MapsBit4(uint raw, string expected)
    {
        AmdMsrReader.FormatHtcStatus(raw).Should().Be(expected);
    }

    [Fact]
    public void AmdMsrReader_ReadPackageLimitReason_ReadsSmnHtcRegister()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        transport.Execute("ioctl_read_smn", Arg.Is<ulong[]>(a => a.Length == 1 && a[0] == 0x00059804u), 1)
            .Returns([0x10UL]);

        using AmdMsrReader reader = new(transport);
        reader.ReadPackageLimitReason().Should().Be("THRM");
    }

    [Fact]
    public void AmdMsrReader_ReadPowerLimits_MobileApu_ReturnsStapmAndFastPpt()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        transport.Execute("ioctl_resolve_pm_table", null, 2).Returns([0x004C0008UL, 0x1000UL]);
        transport.Execute("ioctl_update_pm_table", null, 0).Returns([1UL]);

        uint stapmBits = unchecked((uint)BitConverter.SingleToInt32Bits(45.0f));
        uint fastPptBits = unchecked((uint)BitConverter.SingleToInt32Bits(65.0f));
        transport.Execute("ioctl_read_pm_table", null, 128).Returns([stapmBits, fastPptBits]);

        using AmdMsrReader reader = new(transport);
        reader.ReadPowerLimits().Should().Be((45, 65));
    }

    [Fact]
    public void AmdMsrReader_ReadPowerLimits_Desktop_ReturnsPptOnly()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        transport.Execute("ioctl_resolve_pm_table", null, 2).Returns([0x00540004UL, 0x1000UL]);
        transport.Execute("ioctl_update_pm_table", null, 0).Returns([1UL]);

        uint pptBits = unchecked((uint)BitConverter.SingleToInt32Bits(142.0f));
        uint tdcBits = unchecked((uint)BitConverter.SingleToInt32Bits(110.0f));
        transport.Execute("ioctl_read_pm_table", null, 128).Returns([pptBits, tdcBits]);

        using AmdMsrReader reader = new(transport);
        reader.ReadPowerLimits().Should().Be((142, null));
    }

    [Fact]
    public void AmdMsrReader_EdgeCases_NullDeviceAndOutOfRangeValues()
    {
        using AmdMsrReader nullReader = new(null!);
        nullReader.ReadPackageLimitReason().Should().BeEmpty();
        nullReader.ReadPowerLimits().Should().Be((null, null));

        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        transport.Execute("ioctl_read_smn", Arg.Any<ulong[]>(), 1).Returns([]);
        transport.Execute("ioctl_resolve_pm_table", null, 2).Returns([]);

        using AmdMsrReader reader = new(transport);
        reader.ReadPackageLimitReason().Should().BeEmpty();
        reader.ReadPowerLimits().Should().Be((null, null));

        transport.Execute("ioctl_resolve_pm_table", null, 2).Returns([0x004C0008UL, 0x1000UL]);
        transport.Execute("ioctl_update_pm_table", null, 0).Returns([]);
        reader.ReadPowerLimits().Should().Be((null, null));

        transport.Execute("ioctl_update_pm_table", null, 0).Returns([1UL]);
        transport.Execute("ioctl_read_pm_table", null, 128).Returns([1UL]); // length < 2
        reader.ReadPowerLimits().Should().Be((null, null));
    }
}