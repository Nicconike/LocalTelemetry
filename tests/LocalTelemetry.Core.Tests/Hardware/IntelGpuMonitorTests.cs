using AwesomeAssertions;
using LocalTelemetry.Core.Hardware;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public class IntelGpuMonitorTests
{
    [Fact]
    public void IntelGpuNativePInvoke_Instance_ExecutesSafely()
    {
        IntelGpuNativePInvoke native = IntelGpuNativePInvoke.Instance;
        try
        {
            // 1. Success hooks
            native.InitFunc = (ref desc, out handle) => { handle = (IntPtr)0x2000; return 0; };
            native.CloseFunc = h => 0;
            native.EnumerateDevicesFunc = (h, ref c, d) =>
            {
                c = 1;
                if (d != null && d.Length > 0)
                {
                    d[0] = (IntPtr)0x3000;
                }

                return 0;
            };
            native.GetDevicePropertiesFunc = (h, ref props) =>
            {
                props.name = "Intel Arc A770";
                return 0;
            };
            native.EnumTemperatureSensorsFunc = (h, ref c, t) =>
            {
                c = 1;
                if (t != null && t.Length > 0)
                {
                    t[0] = (IntPtr)0x4000;
                }

                return 0;
            };
            native.TemperatureGetStateFunc = (h, ref temp) => { temp = 58.5; return 0; };
            native.EnumFrequencyDomainsFunc = (h, ref c, f) =>
            {
                c = 1;
                if (f != null && f.Length > 0)
                {
                    f[0] = (IntPtr)0x5000;
                }

                return 0;
            };
            native.FrequencyGetStateFunc = (h, ref s) => { s.actual = 2100.0; return 0; };
            native.EnumMemoryModulesFunc = (h, ref c, m) =>
            {
                c = 1;
                if (m != null && m.Length > 0)
                {
                    m[0] = (IntPtr)0x6000;
                }

                return 0;
            };
            native.MemoryGetStateFunc = (h, ref s) => { s.size = 16000000; s.free = 8000000; return 0; };

            native.Init(out nint apiHandle).Should().Be(0);
            apiHandle.Should().Be((IntPtr)0x2000);
            native.EnumerateDevices(apiHandle, out nint[]? devs).Should().Be(0);
            devs.Should().ContainSingle();
            native.GetDeviceName(devs[0], out string? name).Should().Be(0);
            name.Should().Be("Intel Arc A770");
            native.GetTempSensor(devs[0], out nint tSensor).Should().Be(0);
            native.GetTempC(tSensor, out double tempC).Should().Be(0);
            tempC.Should().Be(58.5);
            native.GetFreqDomain(devs[0], out nint fDomain).Should().Be(0);
            native.GetClockMHz(fDomain, out double clk).Should().Be(0);
            clk.Should().Be(2100.0);
            native.GetMemModule(devs[0], out nint mMod).Should().Be(0);
            native.GetVram(mMod, out ulong total, out ulong free).Should().Be(0);
            total.Should().Be(16000000UL);
            free.Should().Be(8000000UL);
            native.Close(apiHandle).Should().Be(0);

            // Empty count paths
            native.EnumerateDevicesFunc = (h, ref c, d) => { c = 0; return 0; };
            native.EnumerateDevices(apiHandle, out _).Should().Be(-1);
            native.EnumTemperatureSensorsFunc = (h, ref c, t) => { c = 0; return 0; };
            native.GetTempSensor(devs[0], out _).Should().Be(-1);
            native.EnumFrequencyDomainsFunc = (h, ref c, f) => { c = 0; return 0; };
            native.GetFreqDomain(devs[0], out _).Should().Be(-1);
            native.EnumMemoryModulesFunc = (h, ref c, m) => { c = 0; return 0; };
            native.GetMemModule(devs[0], out _).Should().Be(-1);

            // 2. Exception/Failure hooks
            native.InitFunc = (ref desc, out handle) => throw new InvalidOperationException("init fail");
            native.CloseFunc = h => throw new InvalidOperationException("close fail");
            native.EnumerateDevicesFunc = (h, ref c, d) => throw new InvalidOperationException("enum fail");
            native.GetDevicePropertiesFunc = (h, ref props) => throw new InvalidOperationException("props fail");
            native.EnumTemperatureSensorsFunc = (h, ref c, t) => throw new InvalidOperationException("temp fail");
            native.TemperatureGetStateFunc = (h, ref temp) => throw new InvalidOperationException("temp state fail");
            native.EnumFrequencyDomainsFunc = (h, ref c, f) => throw new InvalidOperationException("freq fail");
            native.FrequencyGetStateFunc = (h, ref s) => throw new InvalidOperationException("freq state fail");
            native.EnumMemoryModulesFunc = (h, ref c, m) => throw new InvalidOperationException("mem fail");
            native.MemoryGetStateFunc = (h, ref s) => throw new InvalidOperationException("mem state fail");

            native.Init(out _).Should().Be(-1);
            native.Close(apiHandle).Should().Be(-1);
            native.EnumerateDevices(apiHandle, out _).Should().Be(-1);
            native.GetDeviceName(apiHandle, out _).Should().Be(-1);
            native.GetTempSensor(apiHandle, out _).Should().Be(-1);
            native.GetTempC(apiHandle, out _).Should().Be(-1);
            native.GetFreqDomain(apiHandle, out _).Should().Be(-1);
            native.GetClockMHz(apiHandle, out _).Should().Be(-1);
            native.GetMemModule(apiHandle, out _).Should().Be(-1);
            native.GetVram(apiHandle, out _, out _).Should().Be(-1);
        }
        finally
        {
            native.ResetHooks();
        }
    }

    [Fact]
    public void IntelGpuMonitor_FallbackWhenInitFails()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = IntPtr.Zero; return -1; });

        using IntelGpuMonitor monitor = new(nativeMock);

        monitor.IsAvailable.Should().BeFalse();
        monitor.GpuName.Should().BeEmpty();
        monitor.GetTempC().Should().Be(0);
        monitor.GetClockMHz().Should().Be(0);
        monitor.GetVram().Should().Be((0, 0));
    }

    [Fact]
    public void IntelGpuMonitor_FallbackWhenEnumerateDevicesFails()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x => { x[1] = Array.Empty<IntPtr>(); return -1; });

        using IntelGpuMonitor monitor = new(nativeMock);

        monitor.IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void IntelGpuMonitor_WithMockNative_ReturnsTelemetryMetrics()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();

        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });

        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });

        nativeMock.GetDeviceName((IntPtr)0x2000, out Arg.Any<string>()).Returns(x => { x[1] = "Intel Arc A770 Graphics"; return 0; });
        nativeMock.GetTempSensor((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x => { x[1] = (IntPtr)0x3000; return 0; });
        nativeMock.GetFreqDomain((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x => { x[1] = (IntPtr)0x4000; return 0; });
        nativeMock.GetMemModule((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x => { x[1] = (IntPtr)0x5000; return 0; });

        nativeMock.GetTempC((IntPtr)0x3000, out Arg.Any<double>()).Returns(x => { x[1] = 58.5; return 0; });
        nativeMock.GetClockMHz((IntPtr)0x4000, out Arg.Any<double>()).Returns(x => { x[1] = 2400.0; return 0; });

        nativeMock.GetVram((IntPtr)0x5000, out Arg.Any<ulong>(), out Arg.Any<ulong>()).Returns(x =>
        {
            x[1] = (ulong)(16L * 1024 * 1024 * 1024);
            x[2] = (ulong)(4L * 1024 * 1024 * 1024);
            return 0;
        });

        IntelGpuMonitor monitor = new(nativeMock);

        monitor.IsAvailable.Should().BeTrue();
        monitor.GpuName.Should().Be("Intel Arc A770 Graphics");
        monitor.GetTempC().Should().Be(58.5f);
        monitor.GetClockMHz().Should().Be(2400.0f);

        (float usedMb, float totalMb) = monitor.GetVram();
        totalMb.Should().Be(16384.0f);
        usedMb.Should().Be(12288.0f);

        monitor.Dispose();
        nativeMock.Received(1).Close((IntPtr)0x1000);
    }

    [Fact]
    public void IntelGpuNativePInvoke_Structs_CanBeInstantiated()
    {
        IEnumerable<Type> types = typeof(IntelGpuMonitor).Assembly.GetTypes()
            .Where(t => t.FullName!.Contains("Ctl") && t.IsValueType);

        foreach (Type? t in types)
        {
            object? inst = Activator.CreateInstance(t);
            inst.Should().NotBeNull();
        }
    }

    [Fact]
    public void IntelGpuMonitor_Reset_Reinitializes()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.IsAvailable.Should().BeTrue();

        monitor.Reset();

        monitor.IsAvailable.Should().BeTrue();
        nativeMock.Received(2).Init(out Arg.Any<IntPtr>());
    }

    [Fact]
    public void IntelGpuMonitor_IndividualSensorFailures_ReturnZeroMetrics()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });

        // Fail individual sensor queries during Init
        nativeMock.GetDeviceName((IntPtr)0x2000, out Arg.Any<string>()).Returns(-1);
        nativeMock.GetTempSensor((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(-1);
        nativeMock.GetFreqDomain((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(-1);
        nativeMock.GetMemModule((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(-1);

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.IsAvailable.Should().BeTrue();
        monitor.GpuName.Should().BeEmpty();
        monitor.GetTempC().Should().Be(0f);
        monitor.GetClockMHz().Should().Be(0f);
        monitor.GetVram().Should().Be((0f, 0f));
    }

    [Fact]
    public void IntelGpuMonitor_SensorReadsReturningError_ReturnZeroMetrics()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });

        nativeMock.GetTempSensor((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x => { x[1] = (IntPtr)0x3000; return 0; });
        nativeMock.GetFreqDomain((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x => { x[1] = (IntPtr)0x4000; return 0; });
        nativeMock.GetMemModule((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x => { x[1] = (IntPtr)0x5000; return 0; });

        // Sensor handles exist, but calls return error code
        nativeMock.GetTempC((IntPtr)0x3000, out Arg.Any<double>()).Returns(-1);
        nativeMock.GetClockMHz((IntPtr)0x4000, out Arg.Any<double>()).Returns(-1);
        nativeMock.GetVram((IntPtr)0x5000, out Arg.Any<ulong>(), out Arg.Any<ulong>()).Returns(-1);

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.GetTempC().Should().Be(0f);
        monitor.GetClockMHz().Should().Be(0f);
        monitor.GetVram().Should().Be((0f, 0f));
    }

    [Fact]
    public void IntelGpuMonitor_WhenUnavailable_MethodsReturnZero()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(-1);

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.IsAvailable.Should().BeFalse();

        monitor.GetTempC().Should().Be(0f);
        monitor.GetClockMHz().Should().Be(0f);
        monitor.GetVram().Should().Be((0f, 0f));
    }

    [Fact]
    public void IntelGpuMonitor_Reset_WhenNativeThrows_HandlesGracefully()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.IsAvailable.Should().BeTrue();

        // Close throws
        nativeMock.Close(Arg.Any<IntPtr>()).Returns(_ => throw new InvalidOperationException("Close failed"));
        Action actReset1 = monitor.Reset;
        actReset1.Should().NotThrow();

        // Init throws
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(_ => throw new InvalidOperationException("Init crashed"));
        Action actReset2 = monitor.Reset;
        actReset2.Should().NotThrow();
        monitor.IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void IntelGpuMonitor_Constructor_WhenInitThrows_HandlesGracefully()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(_ => throw new InvalidOperationException("Init crashed"));

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void IntelGpuMonitor_Dispose_MultipleCalls_AreIdempotent()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });

        IntelGpuMonitor monitor = new(nativeMock);
        Action disposeAction = monitor.Dispose;
        disposeAction();
        disposeAction.Should().NotThrow();

        nativeMock.Received(1).Close((IntPtr)0x1000);
    }

    [Theory]
    [InlineData(0u, "")]
    [InlineData(0x00000008u, "THRM")]
    [InlineData(0x00000001u, "PWR")]
    [InlineData(0x0000000Au, "THRM PWR")]
    public void IntelGpuMonitor_FormatThrottleReason_MapsFlags(uint reasons, string expected)
    {
        IntelGpuMonitor.FormatThrottleReason(reasons).Should().Be(expected);
    }

    [Fact]
    public void IntelGpuMonitor_GetLimitReason_ReadsFreqThrottleReasons()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });
        nativeMock.GetFreqDomain((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x =>
        {
            x[1] = (IntPtr)0x4000;
            return 0;
        });
        nativeMock.GetThrottleReasons((IntPtr)0x4000, out Arg.Any<uint>()).Returns(x =>
        {
            x[1] = 0x00000009u;
            return 0;
        });

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.GetLimitReason().Should().Be("THRM PWR");
    }

    [Fact]
    public void IntelGpuMonitor_GetPowerLimitsW_ReadsSustainedAndBurst()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });
        nativeMock.GetPowerDomain((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x =>
        {
            x[1] = (IntPtr)0x5000;
            return 0;
        });
        nativeMock.GetPowerLimits((IntPtr)0x5000, out Arg.Any<float>(), out Arg.Any<float>()).Returns(x =>
        {
            x[1] = 175.0f;
            x[2] = 225.0f;
            return 0;
        });

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.GetPowerLimitsW().Should().Be((175.0f, 225.0f));
    }

    [Fact]
    public void IntelGpuMonitor_GetMemoryClockMHz_ReadsMemoryDomainClock()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });
        nativeMock.GetMemoryFreqDomain((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x =>
        {
            x[1] = (IntPtr)0x6000;
            return 0;
        });
        nativeMock.GetClockMHz((IntPtr)0x6000, out Arg.Any<double>()).Returns(x =>
        {
            x[1] = 2000.0;
            return 0;
        });

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.GetMemoryClockMHz().Should().Be(2000f);
    }

    [Fact]
    public void IntelGpuMonitor_GetThermalLimitC_ReadsMaxTemperature()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });
        nativeMock.GetTempSensor((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x =>
        {
            x[1] = (IntPtr)0x3000;
            return 0;
        });
        nativeMock.GetThermalLimitC((IntPtr)0x3000, out Arg.Any<double>()).Returns(x =>
        {
            x[1] = 100.0;
            return 0;
        });

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.GetThermalLimitC().Should().Be(100f);
    }

    [Fact]
    public void IntelGpuMonitor_GetPowerDrawW_ComputesDeltaWatts()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });
        nativeMock.GetPowerDomain((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x =>
        {
            x[1] = (IntPtr)0x5000;
            return 0;
        });
        int call = 0;
        nativeMock.GetEnergyCounter((IntPtr)0x5000, out Arg.Any<ulong>(), out Arg.Any<ulong>()).Returns(x =>
        {
            call++;
            x[1] = call == 1 ? 100_000_000UL : 150_000_000UL; // +50J
            x[2] = call == 1 ? 1_000_000UL : 2_000_000UL;     // +1s -> 50W
            return 0;
        });

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.GetPowerDrawW().Should().Be(0f);
        monitor.GetPowerDrawW().Should().Be(50f);
    }

    [Fact]
    public void IntelGpuMonitor_GetFanSpeed_ReadsRpmOrPct()
    {
        IIntelGpuNative nativeMock = Substitute.For<IIntelGpuNative>();
        nativeMock.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1000; return 0; });
        nativeMock.EnumerateDevices((IntPtr)0x1000, out Arg.Any<IntPtr[]>()).Returns(x =>
        {
            x[1] = new IntPtr[] { (IntPtr)0x2000 };
            return 0;
        });
        nativeMock.GetFanDomain((IntPtr)0x2000, out Arg.Any<IntPtr>()).Returns(x =>
        {
            x[1] = (IntPtr)0x7000;
            return 0;
        });
        nativeMock.GetFanSpeed((IntPtr)0x7000, out Arg.Any<int>(), out Arg.Any<int>()).Returns(x =>
        {
            x[1] = 1850;
            x[2] = 0;
            return 0;
        });

        using IntelGpuMonitor monitor = new(nativeMock);
        monitor.GetFanSpeed().Should().Be((1850, 0));
    }

    [Fact]
    public void IntelGpuNativePInvoke_DelegateHooks_CoverSuccessFallbackAndErrorPaths()
    {
        IntelGpuNativePInvoke native = new()
        {
            InitFunc = (ref IntelGpuNativePInvoke.CtlInitArgs args, out IntPtr handle) =>
            {
                handle = args.flags == 0 ? (IntPtr)0x1234 : IntPtr.Zero;
                return args.flags == 0 ? 0 : -1;
            },
            CloseFunc = _ => 0,
            EnumerateDevicesFunc = (IntPtr _, ref uint count, IntPtr[]? devs) =>
            {
                if (devs is null) { count = 1; return 0; }
                devs[0] = (IntPtr)0x2000;
                return 0;
            },
            GetDevicePropertiesFunc = (IntPtr _, ref IntelGpuNativePInvoke.CtlDeviceAdapterProperties props) =>
            {
                props.name = "Intel Arc A770";
                return 0;
            },
            EnumTemperatureSensorsFunc = (IntPtr _, ref uint count, IntPtr[]? arr) =>
            {
                if (arr is null) { count = 1; return 0; }
                arr[0] = (IntPtr)0x3000;
                return 0;
            },
            TemperatureGetStateFunc = (IntPtr _, ref double t) => { t = 58.5; return 0; },
            EnumFrequencyDomainsFunc = (IntPtr _, ref uint count, IntPtr[]? arr) =>
            {
                if (arr is null) { count = 1; return 0; }
                arr[0] = (IntPtr)0x4000;
                return 0;
            },
            FrequencyGetStateFunc = (IntPtr _, ref IntelGpuNativePInvoke.CtlFreqState state) =>
            {
                state.actual = 2100.0;
                state.throttleReasons = 2;
                return 0;
            },
            EnumMemoryModulesFunc = (IntPtr _, ref uint count, IntPtr[]? arr) =>
            {
                if (arr is null) { count = 1; return 0; }
                arr[0] = (IntPtr)0x5000;
                return 0;
            },
            MemoryGetStateFunc = (IntPtr _, ref IntelGpuNativePInvoke.CtlMemState state) =>
            {
                state.size = 8UL * 1024 * 1024 * 1024;
                state.free = 6UL * 1024 * 1024 * 1024;
                return 0;
            },
            EnumPowerDomainsFunc = (IntPtr _, ref uint count, IntPtr[]? arr) =>
            {
                if (arr is null) { count = 1; return 0; }
                arr[0] = (IntPtr)0x6000;
                return 0;
            },
            PowerGetLimitsFunc = (IntPtr _, ref IntelGpuNativePInvoke.CtlPowerLimits limits) =>
            {
                limits.sustainedPowerLimit.enabled = true;
                limits.sustainedPowerLimit.power = 150000;
                limits.burstPowerLimit.enabled = true;
                limits.burstPowerLimit.power = 190000;
                return 0;
            },
        };

        native.Init(out IntPtr api).Should().Be(0);
        api.Should().Be((IntPtr)0x1234);
        native.EnumerateDevices(api, out IntPtr[] devices).Should().Be(0);
        devices.Should().ContainSingle();
        native.GetDeviceName(devices[0], out string gpuName).Should().Be(0);
        gpuName.Should().Be("Intel Arc A770");
        native.GetTempSensor(devices[0], out IntPtr tempH).Should().Be(0);
        native.GetTempC(tempH, out double tempC).Should().Be(0);
        tempC.Should().Be(58.5);
        native.GetFreqDomain(devices[0], out IntPtr freqH).Should().Be(0);
        native.GetClockMHz(freqH, out double clock).Should().Be(0);
        clock.Should().Be(2100.0);
        native.GetThrottleReasons(freqH, out uint reasons).Should().Be(0);
        reasons.Should().Be(2u);
        native.GetMemModule(devices[0], out IntPtr memH).Should().Be(0);
        native.GetVram(memH, out ulong used, out ulong total).Should().Be(0);
        used.Should().BeGreaterThan(0UL);
        total.Should().BeGreaterThan(0UL);
        native.GetPowerDomain(devices[0], out IntPtr pwrH).Should().Be(0);
        native.GetPowerLimits(pwrH, out float sust, out float burst).Should().Be(0);
        sust.Should().Be(150f);
        burst.Should().Be(190f);
        native.Close(api).Should().Be(0);

        // Exception paths
        native.InitFunc = (ref IntelGpuNativePInvoke.CtlInitArgs _, out IntPtr _) => throw new InvalidOperationException("boom");
        native.CloseFunc = _ => throw new InvalidOperationException("boom");
        native.EnumerateDevicesFunc = (IntPtr _, ref uint _, IntPtr[]? _) => throw new InvalidOperationException("boom");
        native.GetDevicePropertiesFunc = (IntPtr _, ref IntelGpuNativePInvoke.CtlDeviceAdapterProperties _) => throw new InvalidOperationException("boom");
        native.EnumTemperatureSensorsFunc = (IntPtr _, ref uint _, IntPtr[]? _) => throw new InvalidOperationException("boom");
        native.TemperatureGetStateFunc = (IntPtr _, ref double _) => throw new InvalidOperationException("boom");
        native.EnumFrequencyDomainsFunc = (IntPtr _, ref uint _, IntPtr[]? _) => throw new InvalidOperationException("boom");
        native.FrequencyGetStateFunc = (IntPtr _, ref IntelGpuNativePInvoke.CtlFreqState _) => throw new InvalidOperationException("boom");
        native.EnumMemoryModulesFunc = (IntPtr _, ref uint _, IntPtr[]? _) => throw new InvalidOperationException("boom");
        native.MemoryGetStateFunc = (IntPtr _, ref IntelGpuNativePInvoke.CtlMemState _) => throw new InvalidOperationException("boom");
        native.EnumPowerDomainsFunc = (IntPtr _, ref uint _, IntPtr[]? _) => throw new InvalidOperationException("boom");
        native.PowerGetLimitsFunc = (IntPtr _, ref IntelGpuNativePInvoke.CtlPowerLimits _) => throw new InvalidOperationException("boom");

        native.Init(out _).Should().Be(-1);
        native.Close(api).Should().Be(-1);
        native.EnumerateDevices(api, out _).Should().Be(-1);
        native.GetDeviceName(devices[0], out _).Should().Be(-1);
        native.GetTempSensor(devices[0], out _).Should().Be(-1);
        native.GetTempC(tempH, out _).Should().Be(-1);
        native.GetFreqDomain(devices[0], out _).Should().Be(-1);
        native.GetClockMHz(freqH, out _).Should().Be(-1);
        native.GetThrottleReasons(freqH, out _).Should().Be(-1);
        native.GetMemModule(devices[0], out _).Should().Be(-1);
        native.GetVram(memH, out _, out _).Should().Be(-1);
        native.GetPowerDomain(devices[0], out _).Should().Be(-1);
        native.GetPowerLimits(pwrH, out _, out _).Should().Be(-1);

        native.ResetHooks();
    }
}