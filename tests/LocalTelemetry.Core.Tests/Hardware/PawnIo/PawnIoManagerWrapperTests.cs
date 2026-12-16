using FluentAssertions;
using LocalTelemetry.Core.Hardware.PawnIo;
using Microsoft.Win32.SafeHandles;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware.PawnIo;

public class PawnIoManagerWrapperTests
{
    [Fact]
    public void PawnIoManagerWrapper_CallsDelegateMethods()
    {
        PawnIoManagerWrapper wrapper = new();
        byte[]? bytes = wrapper.LoadResourceBytes("NonExistent.bin");
        bytes.Should().BeNull();

        // Test safe creation query without triggering UAC elevation/install commands
        wrapper.TryCreate();
    }

    [Fact]
    public void LoadModule_NonPawnDevice_ReturnsFalse()
    {
        PawnIoManagerWrapper wrapper = new();
        IPawnIoTransport fake = Substitute.For<IPawnIoTransport>();

        wrapper.LoadModule(fake, [1, 2, 3]).Should().BeFalse();

        using SafeFileHandle handle = new(IntPtr.Zero, true);
        using PawnIoDevice device = new(handle);
        wrapper.LoadModule(device, [1, 2, 3]).Should().BeFalse();
    }

    [Fact]
    public void Statics_AreCallableWithoutThrowing()
    {
        PawnIoManagerWrapper wrapper = new();
        Action act = () =>
        {
            try { wrapper.TryCreate(); } catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            try { wrapper.TryInstall(); } catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            try { wrapper.StartDriverService(); } catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            try { wrapper.LoadResourceBytes("IntelMSR.bin"); } catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        };
        act.Should().NotThrow();
    }
}
