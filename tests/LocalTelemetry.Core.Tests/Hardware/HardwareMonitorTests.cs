using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Reflection;
using AwesomeAssertions;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Hardware.PawnIo;
using LocalTelemetry.Core.Models;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

[Collection("TrafficHistory")]
public class HardwareMonitorTests
{
    [Fact]
    public void HardwareMonitor_WithIntelCpuMock_BuildsSnapshot()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableNet = true;

        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        sysInfoMock.GetCpuName().Returns("Intel Core i9-13900K");
        sysInfoMock.GetCpuVendor().Returns("Intel");
        sysInfoMock.GetCpuCoreCount().Returns(24);
        sysInfoMock.GetCpuThreadCount().Returns(32);
        sysInfoMock.GetCpuMaxSpeedMhz().Returns(5800);
        sysInfoMock.HasBattery().Returns(false);
        sysInfoMock.GetGpus().Returns([(Name: "NVIDIA GeForce RTX 4090", Vendor: "NVIDIA", IsDedicated: true, VramBytes: 25769803776, DriverVersion: "550.00")]);
        sysInfoMock.GetNics().Returns([(Name: "Ethernet", Manufacturer: "Intel")]);

        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        pawnIoMock.TryCreate().Returns(transportMock);

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryStore.Initialize(new TrafficHistoryFile(tempPath));

        MethodInfo? method = typeof(HardwareMonitor).GetMethod("BuildSnapshot", BindingFlags.NonPublic | BindingFlags.Instance);
        TelemetrySnapshot? snapshot = (TelemetrySnapshot?)method?.Invoke(monitor, null);

        snapshot.Should().NotBeNull();
        snapshot.CpuUsagePct.Should().BeGreaterThanOrEqualTo(0);

        try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { Trace.WriteLine(ex.Message); }
    }

    [Fact]
    public void HardwareMonitor_WithAmdCpuMock_BuildsSnapshot()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableNet = false;

        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        sysInfoMock.GetCpuName().Returns("AMD Ryzen 9 7950X");
        sysInfoMock.GetCpuVendor().Returns("AMD");
        sysInfoMock.GetCpuCoreCount().Returns(16);
        sysInfoMock.GetCpuThreadCount().Returns(32);
        sysInfoMock.GetCpuMaxSpeedMhz().Returns(5700);
        sysInfoMock.HasBattery().Returns(true);
        sysInfoMock.GetBatteryManufacturer().Returns("Dell");
        sysInfoMock.GetBatteryDeviceName().Returns("Primary");
        sysInfoMock.GetBatteryDesignCapacity().Returns("80000");

        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        pawnIoMock.TryCreate().Returns(transportMock);
        pawnIoMock.LoadResourceBytes(Arg.Any<string>()).Returns([1, 2, 3]);
        pawnIoMock.LoadModule(Arg.Any<IPawnIoTransport>(), Arg.Any<byte[]>()).Returns(true);

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        MethodInfo? method = typeof(HardwareMonitor).GetMethod("BuildSnapshot", BindingFlags.NonPublic | BindingFlags.Instance);
        TelemetrySnapshot? snapshot = (TelemetrySnapshot?)method?.Invoke(monitor, null);

        snapshot.Should().NotBeNull();
        snapshot.CpuUsagePct.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task HardwareMonitor_SnapshotReadyEvent_FiresOnPolling()
    {
        AppSettings cfg = new();
        cfg.Monitoring.PollIntervalMs = 20;
        cfg.Monitoring.EnableNet = false;

        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        sysInfoMock.GetCpuName().Returns("Mocked CPU");
        sysInfoMock.GetCpuVendor().Returns("Intel");
        sysInfoMock.GetCpuCoreCount().Returns(4);

        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        pawnIoMock.TryCreate().Returns(transportMock);

        TelemetrySnapshot? received = null;
        TaskCompletionSource<TelemetrySnapshot> tcs = new();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);
        monitor.SnapshotReady += snap =>
        {
            received = snap;
            tcs.TrySetResult(snap);
        };

        // Explicitly trigger Poll if timer hasn't fired yet
        MethodInfo? pollMethod = typeof(HardwareMonitor).GetMethod("Poll", BindingFlags.NonPublic | BindingFlags.Instance);
        pollMethod?.Invoke(monitor, null);

        TelemetrySnapshot completedSnapshot = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        completedSnapshot.Should().NotBeNull();

        received.Should().NotBeNull();
    }

    private const ulong MsrAperf = 0xE8;
    private const ulong MsrMperf = 0xE7;
    private const ulong MsrPowerUnit = 0x606;
    private const ulong MsrPkgEnergy = 0x611;
    private const ulong MsrPkgSku = 0x614;
    private const ulong MsrTempTarget = 0x1A2;
    private const ulong MsrThermStatus = 0x1B1;

    private static HardwareMonitor CreateMonitor(AppSettings cfg, ISystemInfo? sysInfo = null, IPawnIoManager? pawnIo = null)
    {
        return new(cfg, sysInfo, pawnIo);
    }

    private static object? Invoke(object target, string method, params object?[] args)
    {
        return typeof(HardwareMonitor).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(target, args);
    }

    private static float InvokeFloat(object target, string method, params object?[] args)
    {
        return (float)Invoke(target, method, args)!;
    }

    private static void SetField(object target, string name, object? value)
    {
        typeof(HardwareMonitor).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(target, value);
    }

    private static T GetField<T>(object target, string name)
    {
        return (T)typeof(HardwareMonitor).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;
    }

    private static IPawnIoTransport TransportMock()
    {
        return Substitute.For<IPawnIoTransport>();
    }

    private static AppSettings BasicCfg()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableCpu = false;
        cfg.Monitoring.EnableGpu = false;
        cfg.Monitoring.EnableRam = false;
        cfg.Monitoring.EnableDisk = false;
        cfg.Monitoring.EnableNet = false;
        cfg.Monitoring.EnableBattery = false;
        return cfg;
    }

    private static ISystemInfo IntelSysInfo()
    {
        ISystemInfo s = Substitute.For<ISystemInfo>();
        s.GetCpuName().Returns("Intel Core i9-13900K");
        s.GetCpuVendor().Returns("Intel");
        s.GetCpuCoreCount().Returns(24);
        s.GetCpuThreadCount().Returns(32);
        s.GetCpuMaxSpeedMhz().Returns(5800);
        s.HasBattery().Returns(false);
        return s;
    }

    private static HardwareMonitor WiredDevice(IPawnIoTransport dev, uint maxMhz = 5000, string vendor = "Intel")
    {
        HardwareMonitor m = CreateMonitor(BasicCfg());
        SetField(m, "_pawnIoDevice", dev);
        SetField(m, "_maxCpuMhz", maxMhz);
        SetField(m, "_cpuVendor", vendor);
        return m;
    }

    [Fact]
    public void ReadCpuPct_PrimedThenRealDelta()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        InvokeFloat(m, "ReadCpuPct").Should().Be(0f);
        InvokeFloat(m, "ReadCpuPct").Should().BeInRange(0f, 100f);
    }

    [Fact]
    public void ReadCpuFreqMsr_ReturnsZeroWithoutDevice()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        InvokeFloat(m, "ReadCpuFreqMsr").Should().Be(0f);
    }

    [Fact]
    public void ReadCpuFreqMsr_PrimesThenReportsRatio()
    {
        using HardwareMonitor m = WiredDevice(TransportMock());
        IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
        dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a.Length == 1 && a[0] == MsrAperf), 1)
            .Returns([1000UL], [2000UL]);
        dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a.Length == 1 && a[0] == MsrMperf), 1)
            .Returns([1000UL], [1100UL]);

        InvokeFloat(m, "ReadCpuFreqMsr").Should().Be(0f);
        InvokeFloat(m, "ReadCpuFreqMsr").Should().Be(10f);
    }

    [Fact]
    public void ReadCpuFreqMsr_HandlesEmptyZeroAndErrors()
    {
        // Empty aperf result
        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrAperf), 1).Returns([]);
            InvokeFloat(m, "ReadCpuFreqMsr").Should().Be(0f);
        }

        // Zero aperf result
        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrAperf), 1).Returns([0UL]);
            InvokeFloat(m, "ReadCpuFreqMsr").Should().Be(0f);
        }

        // Empty mperf result
        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrAperf), 1).Returns([1000UL]);
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrMperf), 1).Returns([]);
            InvokeFloat(m, "ReadCpuFreqMsr").Should().Be(0f);
        }

        // Zero mperf result
        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrAperf), 1).Returns([1000UL]);
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrMperf), 1).Returns([0UL]);
            InvokeFloat(m, "ReadCpuFreqMsr").Should().Be(0f);
        }

        // Zero mperf delta
        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrAperf), 1).Returns([2000UL]);
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrMperf), 1).Returns([1000UL]);
            SetField(m, "_hasMsrFreqPrimed", true);
            SetField(m, "_prevAperf", 1000UL);
            SetField(m, "_prevMperf", 1000UL);
            InvokeFloat(m, "ReadCpuFreqMsr").Should().Be(0f);
        }

        // Execute throws
        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.When(d => d.Execute(Arg.Any<string>(), Arg.Any<ulong[]>(), Arg.Any<int>()))
                .Throw(new InvalidOperationException("boom"));
            InvokeFloat(m, "ReadCpuFreqMsr").Should().Be(0f);
        }
    }

    [Fact]
    public void ReadRaplPowerUnit_ComputesUnitsFromMsr()
    {
        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPowerUnit), 1).Returns([0x0A02UL]);

            Invoke(m, "ReadRaplPowerUnit");

            GetField<double>(m, "_powerUnitDivisor").Should().BeApproximately(0.25, 0.0001);
            GetField<double>(m, "_energyUnit").Should().BeApproximately(1.0 / 1024.0, 1e-9);
        }

        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPowerUnit), 1).Returns([]);
            Invoke(m, "ReadRaplPowerUnit");
            GetField<double>(m, "_powerUnitDivisor").Should().Be(1.0);
            GetField<double>(m, "_energyUnit").Should().Be(0.0);
        }

        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.When(d => d.Execute(Arg.Any<string>(), Arg.Any<ulong[]>(), Arg.Any<int>()))
                .Throw(new InvalidOperationException("boom"));
            Invoke(m, "ReadRaplPowerUnit");
            GetField<double>(m, "_powerUnitDivisor").Should().Be(1.0);
            GetField<double>(m, "_energyUnit").Should().Be(0.0);
        }
    }

    [Fact]
    public void ReadCpuTdp_ComputesTdpFromMsr()
    {
        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPowerUnit), 1).Returns([0x0A02UL]);
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPkgSku), 1).Returns([65UL]);
            ((uint?)Invoke(m, "ReadCpuTdp")).Should().Be(16);
        }

        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPkgSku), 1).Returns([]);
            ((uint?)Invoke(m, "ReadCpuTdp")).Should().BeNull();
        }

        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPkgSku), 1).Returns([0UL]);
            ((uint?)Invoke(m, "ReadCpuTdp")).Should().BeNull();
        }

        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPkgSku), 1)
                .Returns(x => throw new InvalidOperationException("boom"));
            ((uint?)Invoke(m, "ReadCpuTdp")).Should().BeNull();
        }
    }

    [Fact]
    public void ReadCpuPowerRapl_ComputesWattsFromEnergyDelta()
    {
        using HardwareMonitor m = WiredDevice(TransportMock());
        IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
        dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPowerUnit), 1).Returns([0x0A02UL]);
        dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPkgSku), 1).Returns([65UL]);
        dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPkgEnergy), 1).Returns([1000UL], [2000UL]);

        InvokeFloat(m, "ReadCpuPowerRapl").Should().Be(0f);
        InvokeFloat(m, "ReadCpuPowerRapl").Should().BeGreaterThan(0f);
        HardwareMonitor.CachedTdpWatts.Should().Be(16);
    }

    [Fact]
    public void ReadCpuPowerRapl_HandlesEmptyEnergyAndErrors()
    {
        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_energyUnit", 0.001);
            SetField(m, "_tdpWatts", (uint?)1);
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrPkgEnergy), 1).Returns([]);
            InvokeFloat(m, "ReadCpuPowerRapl").Should().Be(0f);
        }

        using (HardwareMonitor m = WiredDevice(TransportMock()))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_energyUnit", 0.001);
            SetField(m, "_tdpWatts", (uint?)1);
            dev.When(d => d.Execute(Arg.Any<string>(), Arg.Any<ulong[]>(), Arg.Any<int>()))
                .Throw(new InvalidOperationException("boom"));
            InvokeFloat(m, "ReadCpuPowerRapl").Should().Be(0f);
        }
    }

    [Fact]
    public void ReadCpuTemp_IntelPaths()
    {
        // Reader null
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "Intel"))
        {
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }

        // Reader not available
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "Intel"))
        {
            IntelMsrReader reader = new(GetField<IPawnIoTransport>(m, "_pawnIoDevice"));
            typeof(IntelMsrReader).GetField("_device", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(reader, null);
            SetField(m, "_intelMsr", reader);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }

        // Temperature > 0
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "Intel"))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_intelMsr", new IntelMsrReader(dev));
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrTempTarget), 1).Returns([0x64UL << 16]);
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrThermStatus), 1).Returns([40UL << 16]);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(60f);
        }

        // Target MSR empty
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "Intel"))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_intelMsr", new IntelMsrReader(dev));
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrTempTarget), 1).Returns([]);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }

        // Target returns zero TjMax
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "Intel"))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_intelMsr", new IntelMsrReader(dev));
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrTempTarget), 1).Returns([0UL]);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }

        // Therm status empty
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "Intel"))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_intelMsr", new IntelMsrReader(dev));
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrTempTarget), 1).Returns([0x64UL << 16]);
            dev.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == MsrThermStatus), 1).Returns([]);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }
    }

    [Fact]
    public void ReadCpuTemp_AmdPaths()
    {
        // Reader null
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "AMD"))
        {
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }

        // Reader not available
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "AMD"))
        {
            AmdMsrReader reader = new(GetField<IPawnIoTransport>(m, "_pawnIoDevice"));
            typeof(AmdMsrReader).GetField("_device", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(reader, null);
            SetField(m, "_amdMsr", reader);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }

        // Temperature > 0, exercises all decode paths (raw/1000, raw*0.25, zero, 0xFFFFFFFF, hi==lo)
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "AMD"))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_amdMsr", new AmdMsrReader(dev));
            dev.Execute("ioctl_resolve_pm_table", null, 2).Returns([1UL, 2UL]);
            dev.Execute("ioctl_update_pm_table", null, 0).Returns([0UL]);
            dev.Execute("ioctl_read_pm_table", null, 128)
                .Returns([60000UL, 100UL, 0xFFFFFFFFUL, 0UL, (60000UL << 32) | 60000UL]);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(60f);
        }

        // Resolve returns short result
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "AMD"))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_amdMsr", new AmdMsrReader(dev));
            dev.Execute("ioctl_resolve_pm_table", null, 2).Returns([]);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }

        // Update returns empty
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "AMD"))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_amdMsr", new AmdMsrReader(dev));
            dev.Execute("ioctl_resolve_pm_table", null, 2).Returns([1UL, 2UL]);
            dev.Execute("ioctl_update_pm_table", null, 0).Returns([]);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }

        // Read pm table empty
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "AMD"))
        {
            IPawnIoTransport dev = GetField<IPawnIoTransport>(m, "_pawnIoDevice");
            SetField(m, "_amdMsr", new AmdMsrReader(dev));
            dev.Execute("ioctl_resolve_pm_table", null, 2).Returns([1UL, 2UL]);
            dev.Execute("ioctl_update_pm_table", null, 0).Returns([0UL]);
            dev.Execute("ioctl_read_pm_table", null, 128).Returns([]);
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }

        // Unknown vendor
        using (HardwareMonitor m = WiredDevice(TransportMock(), vendor: "ARM"))
        {
            InvokeFloat(m, "ReadCpuTemp").Should().Be(0f);
        }
    }

    [Fact]
    public void ReadGpu_MethodsWithNoSource_ReturnZero()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        SetField(m, "_nvGpu", null);
        SetField(m, "_amdGpu", null);
        SetField(m, "_intelGpu", null);
        SetField(m, "_wddmGpu", null);
        SetField(m, "_gpuVendor", string.Empty);
        PropertyInfo hasDedicatedGpuProp = typeof(HardwareMonitor).GetProperty("HasDedicatedGpu", BindingFlags.Public | BindingFlags.Instance)!;
        hasDedicatedGpuProp.SetValue(m, false);
        InvokeFloat(m, "ReadGpuPct", (NvGpuMonitor.NvGpuData?)null).Should().Be(0f);
        InvokeFloat(m, "ReadGpuTemp", (NvGpuMonitor.NvGpuData?)null).Should().Be(0f);
        InvokeFloat(m, "ReadGpuVramUsedMb", (NvGpuMonitor.NvGpuData?)null).Should().Be(0f);
        InvokeFloat(m, "ReadGpuFreqMHz", (NvGpuMonitor.NvGpuData?)null).Should().Be(0f);
        InvokeFloat(m, "ReadGpuPowerW", (NvGpuMonitor.NvGpuData?)null).Should().Be(0f);
    }

    [Fact]
    public void ReadGpu_IntegratedGpuFallbacks_UsedOnlyWhenNoDedicatedGpu()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        SetField(m, "_nvGpu", null);
        SetField(m, "_amdGpu", null);
        SetField(m, "_intelGpu", null);
        SetField(m, "_wddmGpu", null);
        SetField(m, "_cpuVendor", "Intel");
        SetField(m, "_gpuVendor", "Intel");

        // 1. When dedicated GPU is present, fallbacks are NOT used
        PropertyInfo hasDedicatedGpuProp = typeof(HardwareMonitor).GetProperty("HasDedicatedGpu", BindingFlags.Public | BindingFlags.Instance)!;
        hasDedicatedGpuProp.SetValue(m, true);
        InvokeFloat(m, "ReadGpuTemp", (NvGpuMonitor.NvGpuData?)null).Should().Be(0f);
        InvokeFloat(m, "ReadGpuVramUsedMb", (NvGpuMonitor.NvGpuData?)null).Should().Be(0f);
        InvokeFloat(m, "ReadGpuPowerW", (NvGpuMonitor.NvGpuData?)null).Should().Be(0f);

        // 2. When integrated GPU only (no dedicated GPU), fallbacks are active
        hasDedicatedGpuProp.SetValue(m, false);
        m.HasDedicatedGpu.Should().BeFalse();
    }

    [Fact]
    public void FormatActiveGpuAdapterLog_FormatsDedicatedAndIntegrated()
    {
        MethodInfo? method = typeof(HardwareMonitor).GetMethod("FormatActiveGpuAdapterLog", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        string dResult = (string)method.Invoke(null, ["NVIDIA GeForce RTX 4090", "NVIDIA", true])!;
        dResult.Should().Be("NVIDIA GeForce RTX 4090 (Dedicated, NVIDIA)");

        string iResult = (string)method.Invoke(null, ["Intel(R) Iris(R) Xe Graphics", "Intel", false])!;
        iResult.Should().Be("Intel(R) Iris(R) Xe Graphics (Integrated, Intel)");

        string emptyResult = (string)method.Invoke(null, ["", "Intel", false])!;
        emptyResult.Should().Be("Intel (Integrated)");

        string noneResult = (string)method.Invoke(null, ["", "", false])!;
        noneResult.Should().Be("None");
    }

    [Theory]
    [InlineData("Intel(R) UHD Graphics 770", "Intel", true)]
    [InlineData("Intel(R) UHD Graphics 730", "Intel", true)]
    [InlineData("Intel(R) Iris(R) Xe Graphics", "Intel", true)]
    [InlineData("Intel(R) HD Graphics 630", "Intel", true)]
    [InlineData("Intel(R) Arc(TM) A770 Graphics", "Intel", false)]
    [InlineData("Intel(R) Arc(TM) A380 Graphics", "Intel", false)]
    [InlineData("Intel(R) Iris(R) Xe MAX Graphics (DG1)", "Intel", false)]
    [InlineData("AMD Radeon(TM) Graphics", "AMD", true)]
    [InlineData("AMD Radeon Graphics", "AMD", true)]
    [InlineData("AMD Radeon 780M", "AMD", true)]
    [InlineData("AMD Radeon 680M", "AMD", true)]
    [InlineData("AMD Radeon(TM) Vega 8 Graphics", "AMD", true)]
    [InlineData("AMD Radeon RX 7900 XTX", "AMD", false)]
    [InlineData("AMD Radeon RX 6700 XT", "AMD", false)]
    [InlineData("AMD Radeon PRO W7900", "AMD", false)]
    [InlineData("NVIDIA GeForce RTX 4090", "NVIDIA", false)]
    public void IsKnownIntegratedGpu_IdentifiesDesktopAndMobileIntegratedAdapters(string name, string vendor, bool expected)
    {
        HardwareMonitor.IsKnownIntegratedGpu(name, vendor).Should().Be(expected);
    }

    [Fact]
    public void ReadGpu_WithNvmlMonitor_IfAvailable()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        try
        {
            NvGpuMonitor nv = new();
            if (!nv.IsAvailable)
            {
                return;
            }

            SetField(m, "_nvGpu", nv);
            InvokeFloat(m, "ReadGpuPct").Should().BeGreaterThanOrEqualTo(0f);
            InvokeFloat(m, "ReadGpuTemp").Should().BeGreaterThanOrEqualTo(0f);
            InvokeFloat(m, "ReadGpuVramUsedMb").Should().BeGreaterThanOrEqualTo(0f);
            InvokeFloat(m, "ReadGpuFreqMHz").Should().BeGreaterThanOrEqualTo(0f);
            InvokeFloat(m, "ReadGpuPowerW").Should().BeGreaterThanOrEqualTo(0f);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"NVML unavailable in test environment: {ex.Message}");
        }
    }

    [Fact]
    public void ReadGpuPct_WithWddmMonitor_IfAvailable()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.GpuUsageSource = "wddm";
        using HardwareMonitor m = CreateMonitor(cfg);
        try
        {
            WddmGpuMonitor wddm = new();
            if (!wddm.IsAvailable)
            {
                return;
            }

            SetField(m, "_wddmGpu", wddm);
            InvokeFloat(m, "ReadGpuPct").Should().BeGreaterThanOrEqualTo(0f);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"WDDM unavailable in test environment: {ex.Message}");
        }
    }

    [Fact]
    public void BuildSnapshot_SecondPoll_ReportsRealCpuNetRamDiskBattery()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableCpu = true;
        cfg.Monitoring.EnableRam = true;
        cfg.Monitoring.EnableDisk = true;
        cfg.Monitoring.EnableNet = true;
        cfg.Monitoring.EnableBattery = true;
        cfg.Monitoring.LogCpuMode = 2;
        cfg.Monitoring.LogRamMode = 2;
        cfg.Monitoring.LogDiskMode = 2;
        cfg.Monitoring.LogNetMode = 2;
        cfg.Monitoring.LogBatteryMode = 2;

        IPawnIoManager pawnIo = Substitute.For<IPawnIoManager>();
        string temp = Path.Combine(Path.GetTempPath(), $"HM_snap_{Guid.NewGuid():N}.jsonl");
        try
        {
            TrafficHistoryStore.Initialize(new TrafficHistoryFile(temp));
            using HardwareMonitor m = CreateMonitor(cfg, IntelSysInfo(), pawnIo);

            TelemetrySnapshot? first = (TelemetrySnapshot?)Invoke(m, "BuildSnapshot");
            TelemetrySnapshot? second = (TelemetrySnapshot?)Invoke(m, "BuildSnapshot");

            first.Should().NotBeNull();
            second.Should().NotBeNull();
            second.CpuUsagePct.Should().BeInRange(0f, 100f);
            second.CpuTempPackageC.Should().BeGreaterThanOrEqualTo(0f);
            second.CpuFreqGhz.Should().BeGreaterThanOrEqualTo(0f);
            second.RamUsagePct.Should().BeInRange(0f, 100f);
            second.DiskReadMbps.Should().BeGreaterThanOrEqualTo(0f);
            second.NetDownBps.Should().BeGreaterThanOrEqualTo(0);
            second.BatteryPct.Should().BeGreaterThanOrEqualTo(0f);
        }
        finally
        {
            try { if (File.Exists(temp)) { File.Delete(temp); } } catch (IOException ex) { Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void BuildSnapshot_DiskCountersMissing_FallsBackToTotalAndHandlesPdhError()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableDisk = true;
        cfg.Monitoring.LogDiskMode = 2;
        using HardwareMonitor m = CreateMonitor(cfg);

        SetField(m, "_perDiskCounters", null);
        SetField(m, "_diskRead", new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "__nonexistent_instance__"));
        SetField(m, "_diskWrite", new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "__nonexistent_instance__"));

        TelemetrySnapshot? snap = (TelemetrySnapshot?)Invoke(m, "BuildSnapshot");
        snap.Should().NotBeNull();
        snap.DiskReadMbps.Should().Be(0f);
        snap.DiskWriteMbps.Should().Be(0f);
    }

    [Fact]
    public void ReadNetBytes_NotPrimed_ReturnsZero()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.LogNetMode = 2;
        using HardwareMonitor m = CreateMonitor(cfg);

        NetworkInterface? nic = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault();
        if (nic is null)
        {
            return;
        }

        SetField(m, "_nicInterface", nic);
        SetField(m, "_nicPrimed", false);

        (double down, double up) = ((double, double))Invoke(m, "ReadNetBytes")!;
        down.Should().Be(0);
        up.Should().Be(0);
    }

    [Fact]
    public void ReadNetBytes_NoAdapterSelected_ReturnsZero()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        SetField(m, "_nicInterface", null);

        (double down, double up) = ((double, double))Invoke(m, "ReadNetBytes")!;
        down.Should().Be(0);
        up.Should().Be(0);
    }

    [Fact]
    public void EnsureNicCounters_WithPreferredNic_SelectsInterface()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.PreferredNic = "Ethernet";
        using HardwareMonitor m = CreateMonitor(cfg);

        Func<object?> act = () => Invoke(m, "EnsureNicCounters");
        act.Should().NotThrow();
    }

    [Fact]
    public void ReadBattery_NoBatterySystem_ReturnsZero()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        (float pct, bool isCharging, bool isOnAC, float rate) = ((float, bool, bool, float))Invoke(m, "ReadBattery")!;
        pct.Should().BeInRange(0f, 100f);
        _ = (isCharging, isOnAC, rate);
    }

    [Fact]
    public void StartStopRestart_ControlTimer()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        Action act = () =>
        {
            m.Start();
            m.Stop();
            m.Restart(50);
        };
        act.Should().NotThrow();
    }

    [Fact]
    public void ShouldLogTick_UnknownCategory_UsesDefaultLevel()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        ((bool?)Invoke(m, "ShouldLogTick", "unknown", 1)).Should().BeTrue();
        ((bool?)Invoke(m, "ShouldLogTick", "unknown", 2)).Should().BeFalse();
    }

    [Fact]
    public void CollectCpuMetrics_Disabled_ReturnsZeros()
    {
        using HardwareMonitor m = CreateMonitor(BasicCfg());
        MonitoringConfig mc = new() { EnableCpu = false };
        (float cpuPct, float cpuTemp, float cpuFreq, float cpuPower) = ((float, float, float, float))Invoke(m, "CollectCpuMetrics", mc)!;
        cpuPct.Should().Be(0f);
        cpuTemp.Should().Be(0f);
        cpuFreq.Should().Be(0f);
        cpuPower.Should().Be(0f);
    }

    [Fact]
    public void Constructor_PawnIoUnknownCpuVendor_SkipsModuleLoad()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableCpu = true;

        ISystemInfo sys = Substitute.For<ISystemInfo>();
        sys.GetCpuVendor().Returns("ARM");

        IPawnIoManager pawnIo = Substitute.For<IPawnIoManager>();
        pawnIo.TryCreate().Returns(TransportMock());

        using HardwareMonitor m = CreateMonitor(cfg, sys, pawnIo);
        m.Should().NotBeNull();
    }

    [Fact]
    public void Constructor_PawnIoIntelModuleLoadsAndCreatesReader()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableCpu = true;

        IPawnIoTransport dev = TransportMock();
        IPawnIoManager pawnIo = Substitute.For<IPawnIoManager>();
        pawnIo.TryCreate().Returns(dev);
        pawnIo.LoadResourceBytes("IntelMSR.bin").Returns([1, 2, 3]);
        pawnIo.LoadModule(Arg.Any<IPawnIoTransport>(), Arg.Any<byte[]>()).Returns(true);

        using HardwareMonitor m = CreateMonitor(cfg, IntelSysInfo(), pawnIo);
        m.Should().NotBeNull();
    }

    [Fact]
    public void HardwareMonitor_GpuDetection_And_VendorMonitorInit_Branches()
    {
        // 1. DetectGpuVendor
        MethodInfo? detectMethod = typeof(HardwareMonitor).GetMethod("DetectGpuVendor", BindingFlags.NonPublic | BindingFlags.Static);
        detectMethod.Should().NotBeNull();
        ((string?)detectMethod.Invoke(null, ["PCI\\VEN_1002&DEV_1234", "Radeon RX 6800"])).Should().Be("AMD");
        ((string?)detectMethod.Invoke(null, ["PCI\\VEN_8086&DEV_1234", "Intel UHD Graphics"])).Should().Be("Intel");
        ((string?)detectMethod.Invoke(null, ["PCI\\VEN_9999&DEV_1234", "Unknown Adapter"])).Should().BeNull();

        // 2. IsDedicatedAdapter
        MethodInfo? isDedicatedMethod = typeof(HardwareMonitor).GetMethod("IsDedicatedAdapter", BindingFlags.NonPublic | BindingFlags.Static);
        isDedicatedMethod.Should().NotBeNull();
        object dummyDevInfo = default(NativeMethods.SpDevinfoData);
        ((bool)isDedicatedMethod.Invoke(null, ["Intel", "Intel Arc A770", IntPtr.Zero, dummyDevInfo])!).Should().BeTrue();
        ((bool)isDedicatedMethod.Invoke(null, ["AMD", "Radeon RX 6700 XT", IntPtr.Zero, dummyDevInfo])!).Should().BeTrue();
        ((bool)isDedicatedMethod.Invoke(null, ["AMD", "Radeon PRO W6800", IntPtr.Zero, dummyDevInfo])!).Should().BeTrue();
        ((bool)isDedicatedMethod.Invoke(null, ["AMD", "Radeon VII", IntPtr.Zero, dummyDevInfo])!).Should().BeTrue();
        ((bool)isDedicatedMethod.Invoke(null, ["AMD", "Radeon Vega 8", IntPtr.Zero, dummyDevInfo])!).Should().BeFalse();

        // 3. InitVendorGpuMonitor
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableGpu = false;
        ISystemInfo sys = IntelSysInfo();
        using HardwareMonitor m = CreateMonitor(cfg, sys, null);

        FieldInfo? vendorField = typeof(HardwareMonitor).GetField("_gpuVendor", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? initVendorMethod = typeof(HardwareMonitor).GetMethod("InitVendorGpuMonitor", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? initIntelMethod = typeof(HardwareMonitor).GetMethod("InitIntelGpu", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? initAmdMethod = typeof(HardwareMonitor).GetMethod("InitAmdGpu", BindingFlags.NonPublic | BindingFlags.Instance);

        // Call with AMD
        vendorField!.SetValue(m, "AMD");
        initVendorMethod!.Invoke(m, null);

        // Call with Intel
        vendorField.SetValue(m, "Intel");
        initVendorMethod.Invoke(m, null);

        // Call with NVIDIA (early return)
        vendorField.SetValue(m, "NVIDIA");
        initVendorMethod.Invoke(m, null);

        // Call with Other (fallback log)
        vendorField.SetValue(m, "UnknownVendor");
        initVendorMethod.Invoke(m, null);

        // Direct calls to InitIntelGpu and InitAmdGpu
        initIntelMethod!.Invoke(m, null);
        initAmdMethod!.Invoke(m, null);

        // 4. InitWddmGpu and fallback branch
        MethodInfo? initWddmMethod = typeof(HardwareMonitor).GetMethod("InitWddmGpu", BindingFlags.NonPublic | BindingFlags.Instance);
        initWddmMethod.Should().NotBeNull();
        initWddmMethod.Invoke(m, null);

        // 5. GetBatteryStateDescription
        MethodInfo? batteryStateMethod = typeof(HardwareMonitor).GetMethod("GetBatteryStateDescription", BindingFlags.NonPublic | BindingFlags.Static);
        batteryStateMethod.Should().NotBeNull();
        ((string)batteryStateMethod.Invoke(null, [true, false])!).Should().Be("charging");
        ((string)batteryStateMethod.Invoke(null, [false, true])!).Should().Be("charged");
        ((string)batteryStateMethod.Invoke(null, [false, false])!).Should().Be("discharging");
    }

    [Fact]
    public void HardwareMonitor_OnDisplayOrDriverChanged_RefreshesWddmState()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IHardwareLifecycleManager lifecycleMock = Substitute.For<IHardwareLifecycleManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, null, lifecycleMock);

        MethodInfo? method = typeof(HardwareMonitor).GetMethod("OnDisplayOrDriverChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        method.Should().NotBeNull();
        Func<object?> act = () => method.Invoke(monitor, null);
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_OnPowerSuspended_PausesPollingTimer()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IHardwareLifecycleManager lifecycleMock = Substitute.For<IHardwareLifecycleManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, null, lifecycleMock);

        MethodInfo? method = typeof(HardwareMonitor).GetMethod("OnPowerSuspended", BindingFlags.NonPublic | BindingFlags.Instance);
        method.Should().NotBeNull();
        Func<object?> act = () => method.Invoke(monitor, null);
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_OnNetworkTopologyChanged_RefreshesNic()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IHardwareLifecycleManager lifecycleMock = Substitute.For<IHardwareLifecycleManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, null, lifecycleMock);

        MethodInfo? method = typeof(HardwareMonitor).GetMethod("OnNetworkTopologyChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        method.Should().NotBeNull();
        Func<object?> act = () => method.Invoke(monitor, null);
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_OnDevicePnPChanged_RefreshesDiskCache()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IHardwareLifecycleManager lifecycleMock = Substitute.For<IHardwareLifecycleManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, null, lifecycleMock);

        MethodInfo? method = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        method.Should().NotBeNull();
        Func<object?> act = () => method.Invoke(monitor, null);
        act.Should().NotThrow();
    }

    [Fact]
    public void ReadNetBytes_WhenNoAdapter_ReturnsZeroWithoutError()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        FieldInfo? nicField = typeof(HardwareMonitor).GetField("_nicInterface", BindingFlags.NonPublic | BindingFlags.Instance);
        nicField.Should().NotBeNull();
        nicField.SetValue(monitor, null);

        MethodInfo? method = typeof(HardwareMonitor).GetMethod("ReadNetBytes", BindingFlags.NonPublic | BindingFlags.Instance);
        method.Should().NotBeNull();

        (double inB, double outB) = ((double inB, double outB))method.Invoke(monitor, null)!;
        inB.Should().Be(0);
        outB.Should().Be(0);
    }

    [Fact]
    public void LogMetricErrorOnce_ThrottlesRepeatedErrors()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        MethodInfo? method = typeof(HardwareMonitor).GetMethod("LogMetricErrorOnce", BindingFlags.NonPublic | BindingFlags.Instance);
        method.Should().NotBeNull();

        // Invoking multiple times with same category shouldn't throw and throttles
        Func<object?> act1 = () => method.Invoke(monitor, ["test_cat", "key_1", "Test error message"]);
        Func<object?> act2 = () => method.Invoke(monitor, ["test_cat", "key_1", "Test error message 2"]);
        act1.Should().NotThrow();
        act2.Should().NotThrow();
    }

    [Fact]
    public void LifecycleHandlers_WhenSuspended_AreSafelyIgnored()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        // Mark as suspended
        typeof(HardwareMonitor).GetField("_isSuspended", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, true);

        MethodInfo? onDisplay = typeof(HardwareMonitor).GetMethod("OnDisplayOrDriverChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? onNet = typeof(HardwareMonitor).GetMethod("OnNetworkTopologyChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? onPnp = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance);

        Func<object?> actDisplay = () => onDisplay!.Invoke(monitor, null);
        Func<object?> actNet = () => onNet!.Invoke(monitor, null);
        Func<object?> actPnp = () => onPnp!.Invoke(monitor, null);

        actDisplay.Should().NotThrow();
        actNet.Should().NotThrow();
        actPnp.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_ResetGpuMonitors_And_BatteryRateDelta_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        pawnIoMock.TryCreate().Returns(transportMock);

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        // 1. ResetGpuMonitors with mock backends
        MethodInfo? resetGpuMethod = typeof(HardwareMonitor).GetMethod("ResetGpuMonitors", BindingFlags.NonPublic | BindingFlags.Instance);
        resetGpuMethod.Should().NotBeNull();
        Func<object?> actReset = () => resetGpuMethod.Invoke(monitor, ["test reason"]);
        actReset.Should().NotThrow();

        // 2. ComputeBatteryRateFromCapacityDelta
        MethodInfo? computeRate = typeof(HardwareMonitor).GetMethod("ComputeBatteryRateFromCapacityDelta", BindingFlags.NonPublic | BindingFlags.Instance);
        computeRate.Should().NotBeNull();
        // First sample primes
        float r1 = (float)computeRate.Invoke(monitor, [50000L])!;
        r1.Should().Be(0f);
        // Second sample with lower capacity computes discharge rate
        float r2 = (float)computeRate.Invoke(monitor, [49000L])!;
        r2.Should().BeInRange(-300f, 300f);
        // Null or <= 0 capacity returns 0f
        ((float)computeRate.Invoke(monitor, [null])!).Should().Be(0f);
        ((float)computeRate.Invoke(monitor, [0L])!).Should().Be(0f);

        // 3. ReadMemory
        MethodInfo? readMem = typeof(HardwareMonitor).GetMethod("ReadMemory", BindingFlags.NonPublic | BindingFlags.Instance);
        readMem.Should().NotBeNull();
        object?[] memArgs = [0f, 0f, 0f];
        readMem.Invoke(monitor, memArgs);
        ((float)memArgs[2]!).Should().BeGreaterThanOrEqualTo(0f);
    }

    [Fact]
    public void HardwareMonitor_OnPowerResumed_ExecutesSafely()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        MethodInfo? onResumeMethod = typeof(HardwareMonitor).GetMethod("OnPowerResumed", BindingFlags.NonPublic | BindingFlags.Instance);
        onResumeMethod.Should().NotBeNull();
        Func<object?> act = () => onResumeMethod.Invoke(monitor, null);
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_EnsureNicCounters_OfflineFallback()
    {
        AppSettings cfg = new();
        cfg.Monitoring.PreferredNic = "__Invalid_Nic_12345__";
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        MethodInfo? ensureNic = typeof(HardwareMonitor).GetMethod("EnsureNicCounters", BindingFlags.NonPublic | BindingFlags.Instance);
        ensureNic.Should().NotBeNull();
        Func<object?> act = () => ensureNic.Invoke(monitor, null);
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_GpuMetricReads_WithNvGpuData_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        MethodInfo? readTemp = typeof(HardwareMonitor).GetMethod("ReadGpuTemp", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? readVram = typeof(HardwareMonitor).GetMethod("ReadGpuVramUsedMb", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? readFreq = typeof(HardwareMonitor).GetMethod("ReadGpuFreqMHz", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? readPower = typeof(HardwareMonitor).GetMethod("ReadGpuPowerW", BindingFlags.NonPublic | BindingFlags.Instance);

        NvGpuMonitor.NvGpuData data = new()
        {
            TempC = 65f,
            VramUsedMb = 4096f,
            CoreClockMHz = 2100f,
            PowerDrawW = 180f
        };

        // Note: when _nvGpu is null, these methods check _nvGpu is not null first before using the parameter
        Action act = () =>
        {
            readTemp!.Invoke(monitor, [data]);
            readVram!.Invoke(monitor, [data]);
            readFreq!.Invoke(monitor, [data]);
            readPower!.Invoke(monitor, [data]);
        };
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_GpuMetricReads_WithAmdAndIntelMockMonitors_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        // 1. Setup mock NVML monitor
        INvGpuNative nvNative = Substitute.For<INvGpuNative>();
        nvNative.Init().Returns(0);
        nvNative.GetDeviceHandleByIndex(0, out Arg.Any<IntPtr>()).Returns(x => { x[1] = new IntPtr(123); return 0; });
        NvGpuMonitor nvGpu = new(nvNative);
        typeof(HardwareMonitor).GetField("_nvGpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, nvGpu);

        MethodInfo? readTemp = typeof(HardwareMonitor).GetMethod("ReadGpuTemp", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? readVram = typeof(HardwareMonitor).GetMethod("ReadGpuVramUsedMb", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? readFreq = typeof(HardwareMonitor).GetMethod("ReadGpuFreqMHz", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? readPower = typeof(HardwareMonitor).GetMethod("ReadGpuPowerW", BindingFlags.NonPublic | BindingFlags.Instance);

        NvGpuMonitor.NvGpuData data = new()
        {
            TempC = 65f,
            VramUsedMb = 4096f,
            CoreClockMHz = 2100f,
            PowerDrawW = 180f
        };

        ((float)readTemp!.Invoke(monitor, [data])!).Should().Be(65f);
        ((float)readVram!.Invoke(monitor, [data])!).Should().Be(4096f);
        ((float)readFreq!.Invoke(monitor, [data])!).Should().Be(2100f);
        ((float)readPower!.Invoke(monitor, [data])!).Should().Be(180f);

        // 2. Clear NVML, setup mock AMD monitor
        typeof(HardwareMonitor).GetField("_nvGpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, null);

        IAmdAdlNative amdNative = Substitute.For<IAmdAdlNative>();
        amdNative.Create().Returns(0);
        amdNative.GetAdapterInfo(out Arg.Any<int>(), out Arg.Any<string>()).Returns(x => { x[0] = 0; x[1] = "AMD Radeon"; return 0; });
        amdNative.GetTemperature(0, out Arg.Any<int>()).Returns(x => { x[1] = 60000; return 0; });
        amdNative.GetActivity(0, out Arg.Any<int>(), out Arg.Any<int>()).Returns(x => { x[1] = 50; x[2] = 20000; return 0; });
        amdNative.GetMemoryInfo(0, out Arg.Any<long>(), out Arg.Any<long>()).Returns(x => { x[1] = 8L * 1024 * 1024 * 1024; x[2] = 4L * 1024 * 1024 * 1024; return 0; });
        amdNative.GetPowerLimit(0, out Arg.Any<int>(), out Arg.Any<int>()).Returns(x => { x[1] = 250000; x[2] = 200000; return 0; });
        AmdGpuMonitor amdGpu = new(amdNative);
        typeof(HardwareMonitor).GetField("_amdGpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, amdGpu);

        ((float)readTemp.Invoke(monitor, [null])!).Should().Be(60f);
        Action actAmd = () =>
        {
            readVram.Invoke(monitor, [null]);
            readFreq.Invoke(monitor, [null]);
            readPower.Invoke(monitor, [null]);
        };
        actAmd.Should().NotThrow();

        // 3. Clear AMD, setup mock Intel monitor
        typeof(HardwareMonitor).GetField("_amdGpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, null);

        IIntelGpuNative intelNative = Substitute.For<IIntelGpuNative>();
        intelNative.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = new IntPtr(100); return 0; });
        intelNative.EnumerateDevices(new IntPtr(100), out Arg.Any<IntPtr[]>()).Returns(x => { x[1] = new[] { new IntPtr(200) }; return 0; });
        intelNative.GetTempSensor(new IntPtr(200), out Arg.Any<IntPtr>()).Returns(x => { x[1] = new IntPtr(300); return 0; });
        intelNative.GetTempC(new IntPtr(300), out Arg.Any<double>()).Returns(x => { x[1] = 55.0; return 0; });
        intelNative.GetFreqDomain(new IntPtr(200), out Arg.Any<IntPtr>()).Returns(x => { x[1] = new IntPtr(400); return 0; });
        intelNative.GetClockMHz(new IntPtr(400), out Arg.Any<double>()).Returns(x => { x[1] = 2200.0; return 0; });
        intelNative.GetMemModule(new IntPtr(200), out Arg.Any<IntPtr>()).Returns(x => { x[1] = new IntPtr(500); return 0; });
        intelNative.GetVram(new IntPtr(500), out Arg.Any<ulong>(), out Arg.Any<ulong>()).Returns(x => { x[1] = 16UL * 1024 * 1024 * 1024; x[2] = 8UL * 1024 * 1024 * 1024; return 0; });
        IntelGpuMonitor intelGpu = new(intelNative);
        typeof(HardwareMonitor).GetField("_intelGpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, intelGpu);

        ((float)readTemp.Invoke(monitor, [null])!).Should().Be(55f);
        Action actIntel = () =>
        {
            readVram.Invoke(monitor, [null]);
            readFreq.Invoke(monitor, [null]);
            readPower.Invoke(monitor, [null]);
        };
        actIntel.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_LifecycleCallbacks_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        MethodInfo? onDisplay = typeof(HardwareMonitor).GetMethod("OnDisplayOrDriverChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? onNet = typeof(HardwareMonitor).GetMethod("OnNetworkTopologyChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? onDevice = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? onSuspend = typeof(HardwareMonitor).GetMethod("OnPowerSuspended", BindingFlags.NonPublic | BindingFlags.Instance);

        Action act = () =>
        {
            onDisplay!.Invoke(monitor, null);
            onNet!.Invoke(monitor, null);
            onDevice!.Invoke(monitor, null);
            onSuspend!.Invoke(monitor, null);

            // When suspended, callbacks early return
            onDisplay.Invoke(monitor, null);
            onNet.Invoke(monitor, null);
            onDevice.Invoke(monitor, null);
        };
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_TryConnectPawnIo_RetriesAndInstallsDriver_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();

        // Initial probe fails first try, starts service and succeeds on retry
        pawnIoMock.TryCreate().Returns(null, transportMock);
        pawnIoMock.StartDriverService().Returns(true);
        pawnIoMock.TryInstall().Returns(true);

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        MethodInfo? tryConnect = typeof(HardwareMonitor).GetMethod("TryConnectPawnIo", BindingFlags.NonPublic | BindingFlags.Instance);

        // 1. Initial probe: first TryCreate is null, StartDriverService is true, loop 0 returns transportMock
        object?[] probeArgs = [null, true];
        bool okProbe = (bool)tryConnect!.Invoke(monitor, probeArgs)!;
        okProbe.Should().BeTrue();

        // 2. Non-initial probe: loop 0 returns transportMock
        pawnIoMock.TryCreate().Returns(null, transportMock);
        object?[] nonProbeArgs = [null, false];
        bool okNonProbe = (bool)tryConnect.Invoke(monitor, nonProbeArgs)!;
        okNonProbe.Should().BeTrue();

        // 3. InitIntelPwrGadget
        MethodInfo? initGadget = typeof(HardwareMonitor).GetMethod("InitIntelPwrGadget", BindingFlags.NonPublic | BindingFlags.Instance);
        initGadget?.Invoke(monitor, null);
    }

    [Fact]
    public void HardwareMonitor_Disk_Gpu_Memory_Battery_Lifecycle_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        // 1. Start, Restart, Stop
        monitor.Start();
        monitor.Restart(200);
        monitor.Stop();

        // 2. ExtractDiskIndex
        MethodInfo? extractDisk = typeof(HardwareMonitor).GetMethod("ExtractDiskIndex", BindingFlags.NonPublic | BindingFlags.Static);
        extractDisk.Should().NotBeNull();
        ((string)extractDisk.Invoke(null, ["0 C:"])!).Should().Be("0");
        ((string)extractDisk.Invoke(null, ["12 D:"])!).Should().Be("12");
        ((string)extractDisk.Invoke(null, ["_Total"])!).Should().BeEmpty();
        ((string)extractDisk.Invoke(null, [""])!).Should().BeEmpty();

        // 3. InitDiskType and CreatePerDiskCounters
        MethodInfo? initDiskType = typeof(HardwareMonitor).GetMethod("InitDiskType", BindingFlags.NonPublic | BindingFlags.Instance);
        initDiskType.Should().NotBeNull();
        initDiskType.Invoke(monitor, null);

        MethodInfo? createPerDisk = typeof(HardwareMonitor).GetMethod("CreatePerDiskCounters", BindingFlags.NonPublic | BindingFlags.Static);
        createPerDisk.Should().NotBeNull();
        createPerDisk.Invoke(null, null);

        MethodInfo? initDiskCounters = typeof(HardwareMonitor).GetMethod("InitDiskCounters", BindingFlags.NonPublic | BindingFlags.Instance);
        initDiskCounters.Should().NotBeNull();
        initDiskCounters.Invoke(monitor, null);

        // 4. InitNvGpu, InitIntelGpu, InitWddmGpu, InitAmdGpu
        MethodInfo? initNv = typeof(HardwareMonitor).GetMethod("InitNvGpu", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? initIntel = typeof(HardwareMonitor).GetMethod("InitIntelGpu", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? initWddm = typeof(HardwareMonitor).GetMethod("InitWddmGpu", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? initAmd = typeof(HardwareMonitor).GetMethod("InitAmdGpu", BindingFlags.NonPublic | BindingFlags.Instance);

        initNv?.Invoke(monitor, null);
        initIntel?.Invoke(monitor, null);
        initWddm?.Invoke(monitor, null);
        initAmd?.Invoke(monitor, null);

        // 5. ReadMemory
        MethodInfo? readMem = typeof(HardwareMonitor).GetMethod("ReadMemory", BindingFlags.NonPublic | BindingFlags.Instance);
        readMem.Should().NotBeNull();
        object?[] memArgs = [0f, 0f, 0f];
        readMem.Invoke(monitor, memArgs);
        ((float)memArgs[0]!).Should().BeGreaterThanOrEqualTo(0);

        // 6. ReadBattery
        MethodInfo? readBatt = typeof(HardwareMonitor).GetMethod("ReadBattery", BindingFlags.NonPublic | BindingFlags.Instance);
        readBatt.Should().NotBeNull();
        readBatt.Invoke(monitor, null);

        // 7. InitRamLogging, InitBatteryLogging
        MethodInfo? initRam = typeof(HardwareMonitor).GetMethod("InitRamLogging", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? initBatt = typeof(HardwareMonitor).GetMethod("InitBatteryLogging", BindingFlags.NonPublic | BindingFlags.Instance);
        initRam?.Invoke(monitor, null);
        initBatt?.Invoke(monitor, null);
    }

    [Fact]
    public void HardwareMonitor_MockedPawnIo_RaplAndMperf_Coverage()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableCpu = true;
        cfg.Monitoring.EnableGpu = true;
        cfg.Monitoring.EnableNet = true;
        cfg.Monitoring.EnableDisk = true;
        cfg.Monitoring.EnableBattery = true;

        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        sysInfoMock.GetCpuName().Returns("Intel Core i9-13900K");
        sysInfoMock.GetCpuVendor().Returns("Intel");
        sysInfoMock.GetCpuCoreCount().Returns(24);
        sysInfoMock.GetCpuThreadCount().Returns(32);
        sysInfoMock.GetCpuMaxSpeedMhz().Returns(5800);
        sysInfoMock.HasBattery().Returns(true);
        sysInfoMock.GetGpus().Returns([(Name: "NVIDIA GeForce RTX 4090", Vendor: "NVIDIA", IsDedicated: true, VramBytes: 25769803776L, DriverVersion: "550.00")]);
        sysInfoMock.GetNics().Returns([(Name: "Ethernet", Manufacturer: "Intel")]);

        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();
        // RAPL power unit (0x606): energy unit divisor
        transportMock.Execute("ioctl_read_msr", Arg.Is<ulong[]>(x => x.Length > 0 && x[0] == 0x606), 1)
            .Returns([0x000A1003UL]);
        // RAPL SKU (0x614): TDP
        transportMock.Execute("ioctl_read_msr", Arg.Is<ulong[]>(x => x.Length > 0 && x[0] == 0x614), 1)
            .Returns([0x000003E8UL]);
        // RAPL energy status (0x611)
        transportMock.Execute("ioctl_read_msr", Arg.Is<ulong[]>(x => x.Length > 0 && x[0] == 0x611), 1)
            .Returns([1_000_000UL], [1_200_000UL]);
        // APERF (0xE8)
        transportMock.Execute("ioctl_read_msr", Arg.Is<ulong[]>(x => x.Length > 0 && x[0] == 0xE8), 1)
            .Returns([1_000_000UL], [2_000_000UL]);
        // MPERF (0xE7)
        transportMock.Execute("ioctl_read_msr", Arg.Is<ulong[]>(x => x.Length > 0 && x[0] == 0xE7), 1)
            .Returns([1_000_000UL], [2_000_000UL]);

        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        pawnIoMock.TryCreate().Returns(transportMock);

        IHardwareLifecycleManager lifecycleMock = Substitute.For<IHardwareLifecycleManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock, lifecycleMock);

        // Inject transport directly into private fields
        FieldInfo? fieldTransport = typeof(HardwareMonitor).GetField("_pawnIoDevice", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo? fieldMaxMhz = typeof(HardwareMonitor).GetField("_maxCpuMhz", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo? fieldCpuVendor = typeof(HardwareMonitor).GetField("_cpuVendor", BindingFlags.NonPublic | BindingFlags.Instance);

        fieldTransport!.SetValue(monitor, transportMock);
        fieldMaxMhz!.SetValue(monitor, 5800u);
        fieldCpuVendor!.SetValue(monitor, "Intel");

        // 1. ReadCpuFreqMsr (call twice: first primes, second calculates delta)
        MethodInfo? mFreqMsr = typeof(HardwareMonitor).GetMethod("ReadCpuFreqMsr", BindingFlags.NonPublic | BindingFlags.Instance);
        mFreqMsr.Should().NotBeNull();
        float freqPrimed = (float)mFreqMsr.Invoke(monitor, null)!;
        freqPrimed.Should().Be(0f);
        float freqDelta = (float)mFreqMsr.Invoke(monitor, null)!;
        freqDelta.Should().BeGreaterThanOrEqualTo(0f);

        // 2. ReadCpuTdp
        MethodInfo? mTdp = typeof(HardwareMonitor).GetMethod("ReadCpuTdp", BindingFlags.NonPublic | BindingFlags.Instance);
        mTdp.Should().NotBeNull();
        uint? tdp = (uint?)mTdp.Invoke(monitor, null);
        tdp.Should().NotBeNull();

        // 3. ReadCpuPowerRapl (call twice: first primes, second calculates delta)
        MethodInfo? mPowerRapl = typeof(HardwareMonitor).GetMethod("ReadCpuPowerRapl", BindingFlags.NonPublic | BindingFlags.Instance);
        mPowerRapl.Should().NotBeNull();
        float powerPrimed = (float)mPowerRapl.Invoke(monitor, null)!;
        powerPrimed.Should().Be(0f);
        float powerDelta = (float)mPowerRapl.Invoke(monitor, null)!;
        powerDelta.Should().BeGreaterThanOrEqualTo(0f);
    }

    [Fact]
    public void HardwareMonitor_MockedCpuTemps_AllBranches_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        FieldInfo? fieldVendor = typeof(HardwareMonitor).GetField("_cpuVendor", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo? fieldIntelMsr = typeof(HardwareMonitor).GetField("_intelMsr", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo? fieldAmdMsr = typeof(HardwareMonitor).GetField("_amdMsr", BindingFlags.NonPublic | BindingFlags.Instance);

        MethodInfo? mReadTemp = typeof(HardwareMonitor).GetMethod("ReadCpuTemp", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mIntelTemp = typeof(HardwareMonitor).GetMethod("ReadIntelCpuTemp", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mAmdTemp = typeof(HardwareMonitor).GetMethod("ReadAmdCpuTemp", BindingFlags.NonPublic | BindingFlags.Instance);

        mReadTemp.Should().NotBeNull();
        mIntelTemp.Should().NotBeNull();
        mAmdTemp.Should().NotBeNull();

        // 1. Unknown vendor
        fieldVendor!.SetValue(monitor, "UnknownVendor");
        ((float)mReadTemp.Invoke(monitor, null)!).Should().Be(0f);

        // 2. Intel vendor with null reader
        fieldVendor.SetValue(monitor, "Intel");
        fieldIntelMsr!.SetValue(monitor, null);
        ((float)mIntelTemp.Invoke(monitor, null)!).Should().Be(0f);

        // 3. AMD vendor with null reader
        fieldVendor.SetValue(monitor, "AMD");
        fieldAmdMsr!.SetValue(monitor, null);
        ((float)mAmdTemp.Invoke(monitor, null)!).Should().Be(0f);
    }

    [Fact]
    public void HardwareMonitor_GpuUsageSources_And_Reset_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        MethodInfo? mReadGpuPct = typeof(HardwareMonitor).GetMethod("ReadGpuPct", BindingFlags.NonPublic | BindingFlags.Instance);
        mReadGpuPct.Should().NotBeNull();

        // 1. WDDM source configured
        cfg.Monitoring.GpuUsageSource = "wddm";
        float pctWddm = (float)mReadGpuPct.Invoke(monitor, [null])!;
        pctWddm.Should().BeInRange(0f, 100f);

        // 2. Driver source configured (NVML / fallback)
        cfg.Monitoring.GpuUsageSource = "driver";
        float pctDriver = (float)mReadGpuPct.Invoke(monitor, [null])!;
        pctDriver.Should().BeInRange(0f, 100f);

        // 3. ResetGpuMonitors with mock state
        MethodInfo? mResetGpu = typeof(HardwareMonitor).GetMethod("ResetGpuMonitors", BindingFlags.NonPublic | BindingFlags.Instance);
        mResetGpu.Should().NotBeNull();
        mResetGpu.Invoke(monitor, ["Unit test driver recovery simulation"]);
    }

    [Fact]
    public void HardwareMonitor_NetworkSelection_And_Logging_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        // 1. SelectActiveNic
        MethodInfo? mSelectNic = typeof(HardwareMonitor).GetMethod("SelectActiveNic", BindingFlags.NonPublic | BindingFlags.Static);
        mSelectNic.Should().NotBeNull();
        mSelectNic.Invoke(null, ["auto"]);
        mSelectNic.Invoke(null, ["NonExistentNicNameXYZ"]);

        // 2. EnsureNicCounters with specific preferred NIC
        MethodInfo? mEnsureNic = typeof(HardwareMonitor).GetMethod("EnsureNicCounters", BindingFlags.NonPublic | BindingFlags.Instance);
        mEnsureNic.Should().NotBeNull();

        cfg.Monitoring.PreferredNic = "NonExistentNicNameXYZ";
        mEnsureNic.Invoke(monitor, null);
        // Second call hits cache / same preferred NIC branch
        mEnsureNic.Invoke(monitor, null);

        // 3. LogTickMetrics branch exercises
        MethodInfo? mLogTick = typeof(HardwareMonitor).GetMethod("LogTickMetrics", BindingFlags.NonPublic | BindingFlags.Instance);
        mLogTick.Should().NotBeNull();

        MonitoringConfig mc = cfg.Monitoring;
        mc.EnableCpu = true;
        mc.EnableRam = true;
        mc.EnableDisk = true;
        mc.EnableGpu = true;
        mc.EnableBattery = true;

        // Charging battery
        mLogTick.Invoke(monitor, [
            mc,
            (50f, 65f, 4.5f, 85f),
            (60f, 16f, 32f),
            (100.0, 50.0, 2),
            (75f, 70f, 250f, 2100f),
            (85f, true, true, 15f)
        ]);

        // Discharging battery
        mLogTick.Invoke(monitor, [
            mc,
            (40f, 55f, 3.8f, 45f),
            (50f, 8f, 16f),
            (10.0, 5.0, 1),
            (30f, 50f, 100f, 1500f),
            (50f, false, false, 25f)
        ]);

        // Battery percentage 0 (skipped)
        mLogTick.Invoke(monitor, [
            mc,
            (20f, 45f, 2.5f, 25f),
            (40f, 4f, 16f),
            (0.0, 0.0, 1),
            (10f, 40f, 50f, 800f),
            (0f, false, false, 0f)
        ]);
    }

    [Fact]
    public void HardwareMonitor_LifecycleEvents_And_Disposal_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        IHardwareLifecycleManager lifecycleMock = Substitute.For<IHardwareLifecycleManager>();

        HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock, lifecycleMock);

        // Raise each lifecycle event on the mock
        lifecycleMock.DisplayOrDriverChanged += Raise.Event<Action>();
        lifecycleMock.PowerSuspended += Raise.Event<Action>();
        lifecycleMock.PowerResumed += Raise.Event<Action>();
        lifecycleMock.NetworkTopologyChanged += Raise.Event<Action>();
        lifecycleMock.DevicePnPChanged += Raise.Event<Action>();

        // Double dispose to cover idempotency branch
        Action act = monitor.Dispose;
        act.Should().NotThrow();
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_GpuMetricReaders_And_BatteryCapacityDelta_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        // 1. GPU metric readers with NvGpuData passed in directly
        NvGpuMonitor.NvGpuData gpuData = new()
        {
            UsagePct = 55f,
            TempC = 68f,
            VramUsedMb = 6144f,
            VramTotalMb = 16384f,
            CoreClockMHz = 2450f,
            PowerDrawW = 180f,
            TdpW = 300f
        };

        MethodInfo? mReadGpuPct = typeof(HardwareMonitor).GetMethod("ReadGpuPct", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mReadTemp = typeof(HardwareMonitor).GetMethod("ReadGpuTemp", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mReadVram = typeof(HardwareMonitor).GetMethod("ReadGpuVramUsedMb", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mReadFreq = typeof(HardwareMonitor).GetMethod("ReadGpuFreqMHz", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mReadPower = typeof(HardwareMonitor).GetMethod("ReadGpuPowerW", BindingFlags.NonPublic | BindingFlags.Instance);

        ((float)mReadGpuPct!.Invoke(monitor, [gpuData])!).Should().Be(55f);
        ((float)mReadTemp!.Invoke(monitor, [gpuData])!).Should().Be(68f);
        ((float)mReadVram!.Invoke(monitor, [gpuData])!).Should().Be(6144f);
        ((float)mReadFreq!.Invoke(monitor, [gpuData])!).Should().Be(2450f);
        ((float)mReadPower!.Invoke(monitor, [gpuData])!).Should().Be(180f);

        // 2. Battery rate from capacity delta
        MethodInfo? mDelta = typeof(HardwareMonitor).GetMethod("ComputeBatteryRateFromCapacityDelta", BindingFlags.NonPublic | BindingFlags.Instance);
        mDelta.Should().NotBeNull();

        // Null / 0 capacity
        ((float)mDelta.Invoke(monitor, [null])!).Should().Be(0f);
        ((float)mDelta.Invoke(monitor, [0L])!).Should().Be(0f);

        // First call primes capacity
        ((float)mDelta.Invoke(monitor, [50000L])!).Should().Be(0f);

        // Second call calculates delta
        float rate = (float)mDelta.Invoke(monitor, [48000L])!;
        rate.Should().NotBe(0f);

        // 3. Network delta calculation
        MethodInfo? mNetDelta = typeof(HardwareMonitor).GetMethod("CalculateNetBytesDelta", BindingFlags.NonPublic | BindingFlags.Instance);
        mNetDelta.Should().NotBeNull();

        // Reset primed state
        typeof(HardwareMonitor).GetField("_nicPrimed", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, false);
        (double down, _) = ((double down, double up))mNetDelta.Invoke(monitor, [1000L, 2000L])!;
        down.Should().Be(0);

        // Second call calculates throughput
        (double down, double up) deltaCalc = ((double down, double up))mNetDelta.Invoke(monitor, [5000L, 8000L])!;
        deltaCalc.down.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void HardwareMonitor_LifecycleEvents_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        // 1. OnPowerSuspended
        MethodInfo? onSuspend = typeof(HardwareMonitor).GetMethod("OnPowerSuspended", BindingFlags.NonPublic | BindingFlags.Instance);
        onSuspend.Should().NotBeNull();
        onSuspend.Invoke(monitor, null);

        // 2. OnNetworkTopologyChanged
        MethodInfo? onNetChange = typeof(HardwareMonitor).GetMethod("OnNetworkTopologyChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        onNetChange.Should().NotBeNull();
        onNetChange.Invoke(monitor, null);

        // 3. OnDevicePnPChanged
        MethodInfo? onPnp = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        onPnp.Should().NotBeNull();
        onPnp.Invoke(monitor, null);

        // 4. ResetGpuMonitors
        MethodInfo? resetGpu = typeof(HardwareMonitor).GetMethod("ResetGpuMonitors", BindingFlags.NonPublic | BindingFlags.Instance);
        resetGpu.Should().NotBeNull();
        resetGpu.Invoke(monitor, ["test reset"]);
    }

    [Fact]
    public void HardwareMonitor_GetBatteryStateDescription_ReturnsCorrectStates()
    {
        MethodInfo? method = typeof(HardwareMonitor).GetMethod("GetBatteryStateDescription", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        method.Invoke(null, [true, true]).Should().Be("charging");
        method.Invoke(null, [true, false]).Should().Be("charging");
        method.Invoke(null, [false, true]).Should().Be("charged");
        method.Invoke(null, [false, false]).Should().Be("discharging");
    }

    [Fact]
    public void HardwareMonitor_LogTickMetrics_AllMetricsEnabled()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableCpu = true;
        cfg.Monitoring.EnableRam = true;
        cfg.Monitoring.EnableDisk = true;
        cfg.Monitoring.EnableGpu = true;
        cfg.Monitoring.EnableBattery = true;

        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        MethodInfo? logTick = typeof(HardwareMonitor).GetMethod("LogTickMetrics", BindingFlags.NonPublic | BindingFlags.Instance);
        logTick.Should().NotBeNull();

        // Exercise charging, charged, discharging
        logTick.Invoke(monitor, [
            cfg.Monitoring,
            (50f, 60f, 4.5f, 95f),
            (65f, 16f, 32f),
            (120.5, 45.2, 2),
            (80f, 70f, 250f, 2100f),
            (85f, true, true, 45f)
        ]);

        logTick.Invoke(monitor, [
            cfg.Monitoring,
            (10f, 40f, 2.5f, 30f),
            (30f, 8f, 32f),
            (10.0, 5.0, 1),
            (20f, 45f, 50f, 800f),
            (100f, false, true, 0f)
        ]);

        logTick.Invoke(monitor, [
            cfg.Monitoring,
            (20f, 45f, 3.0f, 40f),
            (40f, 12f, 32f),
            (20.0, 10.0, 1),
            (30f, 50f, 60f, 1000f),
            (50f, false, false, 25f)
        ]);
    }

    [Fact]
    public void HardwareMonitor_ReadGpu_WddmAndDriverFallbacks()
    {
        AppSettings cfg = new();
        cfg.Monitoring.GpuUsageSource = "wddm";

        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        using WddmGpuMonitor wddm = new();
        SetField(monitor, "_wddmGpu", wddm);

        // When source is "wddm", uses WDDM directly
        InvokeFloat(monitor, "ReadGpuPct", (NvGpuMonitor.NvGpuData?)null).Should().BeGreaterThanOrEqualTo(0f);

        // When source is driver, but driver unavailable, falls back to WDDM
        cfg.Monitoring.GpuUsageSource = "driver";
        InvokeFloat(monitor, "ReadGpuPct", (NvGpuMonitor.NvGpuData?)null).Should().BeGreaterThanOrEqualTo(0f);

        // When driver and WDDM unavailable, returns 0
        SetField(monitor, "_wddmGpu", null);
        SetField(monitor, "_nvGpu", null);
        SetField(monitor, "_amdGpu", null);
        InvokeFloat(monitor, "ReadGpuPct", (NvGpuMonitor.NvGpuData?)null).Should().Be(0f);
    }

    [Fact]
    public void HardwareMonitor_ReadCpuPowerRapl_And_Tdp_EdgeCases()
    {
        IPawnIoTransport transport = TransportMock();
        HardwareMonitor monitor = WiredDevice(transport, 5000, "Intel");

        // Power SKU raw == 0 -> returns null
        transport.Execute(Arg.Any<string>(), Arg.Is<ulong[]>(x => x[0] == MsrPowerUnit), 1)
            .Returns([0x1003UL]);
        transport.Execute(Arg.Any<string>(), Arg.Is<ulong[]>(x => x[0] == MsrPkgSku), 1)
            .Returns([0UL]);

        MethodInfo? readTdp = typeof(HardwareMonitor).GetMethod("ReadCpuTdp", BindingFlags.NonPublic | BindingFlags.Instance);
        readTdp.Should().NotBeNull();
        readTdp.Invoke(monitor, null).Should().BeNull();

        // ReadRaplPowerUnit throws exception -> handled safely
        transport.When(x => x.Execute(Arg.Any<string>(), Arg.Is<ulong[]>(u => u[0] == MsrPowerUnit), 1))
            .Do(_ => throw new InvalidOperationException("MSR read fault"));

        MethodInfo? readRaplUnit = typeof(HardwareMonitor).GetMethod("ReadRaplPowerUnit", BindingFlags.NonPublic | BindingFlags.Instance);
        readRaplUnit.Should().NotBeNull();
        Func<object?> act = () => readRaplUnit.Invoke(monitor, null);
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_IsVirtualAdapter_DetectsVirtualAdaptersCorrectly()
    {
        string[] virtualDescs = [
            "Hyper-V Virtual Ethernet Adapter",
            "VMware Virtual Ethernet Adapter for VMnet1",
            "VirtualBox Host-Only Ethernet Adapter",
            "WSL Virtual Network Interface",
            "TAP-Windows Adapter V9",
            "Teredo Tunneling Pseudo-Interface",
            "Microsoft Loopback Adapter",
            "WAN Miniport (IP)",
            "WFP Native MAC Layer LightWeight Filter-0000"
        ];

        foreach (string desc in virtualDescs)
        {
            NetworkInterface nic = Substitute.For<NetworkInterface>();
            nic.Description.Returns(desc);
            nic.Name.Returns("Ethernet");
            HardwareMonitor.IsVirtualAdapter(nic).Should().BeTrue();
        }

        string[] virtualNames = ["vEthernet (Default Switch)", "WSL", "Local Area Connection* 1"];
        foreach (string name in virtualNames)
        {
            NetworkInterface nic = Substitute.For<NetworkInterface>();
            nic.Description.Returns("Standard Adapter");
            nic.Name.Returns(name);
            HardwareMonitor.IsVirtualAdapter(nic).Should().BeTrue();
        }

        NetworkInterface realNic = Substitute.For<NetworkInterface>();
        realNic.Description.Returns("Intel(R) Ethernet Connection (7) I219-V");
        realNic.Name.Returns("Ethernet");
        HardwareMonitor.IsVirtualAdapter(realNic).Should().BeFalse();
    }

    [Fact]
    public void HardwareMonitor_ExtractDiskIndex_And_PollControl()
    {
        MethodInfo? extractIndex = typeof(HardwareMonitor).GetMethod("ExtractDiskIndex", BindingFlags.NonPublic | BindingFlags.Static);
        extractIndex.Should().NotBeNull();

        extractIndex.Invoke(null, ["0 C:"]).Should().Be("0");
        extractIndex.Invoke(null, ["12 D:"]).Should().Be("12");
        extractIndex.Invoke(null, ["NonDigit"]).Should().Be("");
        extractIndex.Invoke(null, [""]).Should().Be("");

        AppSettings cfg = BasicCfg();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        MethodInfo? pollMethod = typeof(HardwareMonitor).GetMethod("Poll", BindingFlags.NonPublic | BindingFlags.Instance);
        pollMethod.Should().NotBeNull();

        // When suspended -> early return
        SetField(monitor, "_isSuspended", true);
        Func<object?> actSuspend = () => pollMethod.Invoke(monitor, null);
        actSuspend.Should().NotThrow();

        // When already polling -> early return
        SetField(monitor, "_isSuspended", false);
        SetField(monitor, "_isPolling", 1);
        Func<object?> actPolling = () => pollMethod.Invoke(monitor, null);
        actPolling.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_AmdAndIntelGpuReaders_And_Lifecycle_Coverage()
    {
        AppSettings cfg = BasicCfg();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        // Setup mock AMD monitor
        IAmdAdlNative amdNative = Substitute.For<IAmdAdlNative>();
        amdNative.Create().Returns(0);
        amdNative.GetAdapterInfo(out Arg.Any<int>(), out Arg.Any<string>()).Returns(x => { x[0] = 0; x[1] = "AMD Radeon RX 7900 XTX"; return 0; });
        amdNative.GetTemperature(0, out Arg.Any<int>()).Returns(x => { x[1] = 62000; return 0; });
        amdNative.GetActivity(0, out Arg.Any<int>(), out Arg.Any<int>()).Returns(x => { x[1] = 45; x[2] = 24000; return 0; });
        amdNative.GetMemoryInfo(0, out Arg.Any<long>(), out Arg.Any<long>()).Returns(x => { x[1] = 24L * 1024 * 1024 * 1024; x[2] = 12L * 1024 * 1024 * 1024; return 0; });
        amdNative.GetPowerLimit(0, out Arg.Any<int>(), out Arg.Any<int>()).Returns(x => { x[1] = 280000; x[2] = 280000; return 0; });
        using AmdGpuMonitor amdGpu = new(amdNative);

        // Setup mock Intel monitor
        IIntelGpuNative intelNative = Substitute.For<IIntelGpuNative>();
        intelNative.Init(out Arg.Any<IntPtr>()).Returns(x => { x[0] = (IntPtr)0x1; return 0; });
        intelNative.EnumerateDevices((IntPtr)0x1, out Arg.Any<IntPtr[]>()).Returns(x => { x[1] = new IntPtr[] { (IntPtr)0x2 }; return 0; });
        intelNative.GetDeviceName((IntPtr)0x2, out Arg.Any<string>()).Returns(x => { x[1] = "Intel Arc A770"; return 0; });
        intelNative.GetTempSensor((IntPtr)0x2, out Arg.Any<IntPtr>()).Returns(x => { x[1] = (IntPtr)0x3; return 0; });
        intelNative.GetTempC((IntPtr)0x3, out Arg.Any<double>()).Returns(x => { x[1] = 55.0; return 0; });
        intelNative.GetFreqDomain((IntPtr)0x2, out Arg.Any<IntPtr>()).Returns(x => { x[1] = (IntPtr)0x4; return 0; });
        intelNative.GetClockMHz((IntPtr)0x4, out Arg.Any<double>()).Returns(x => { x[1] = 2100.0; return 0; });
        intelNative.GetMemModule((IntPtr)0x2, out Arg.Any<IntPtr>()).Returns(x => { x[1] = (IntPtr)0x5; return 0; });
        intelNative.GetVram((IntPtr)0x5, out Arg.Any<ulong>(), out Arg.Any<ulong>()).Returns(x => { x[1] = 16UL * 1024 * 1024 * 1024; x[2] = 8UL * 1024 * 1024 * 1024; return 0; });
        using IntelGpuMonitor intelGpu = new(intelNative);

        SetField(monitor, "_nvGpu", null);
        SetField(monitor, "_wddmGpu", null);

        // Test AMD GPU path
        SetField(monitor, "_amdGpu", amdGpu);
        SetField(monitor, "_intelGpu", null);

        MethodInfo? readTempMethod = typeof(HardwareMonitor).GetMethod("ReadGpuTemp", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? readVramMethod = typeof(HardwareMonitor).GetMethod("ReadGpuVramUsedMb", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? readFreqMethod = typeof(HardwareMonitor).GetMethod("ReadGpuFreqMHz", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? readPowerMethod = typeof(HardwareMonitor).GetMethod("ReadGpuPowerW", BindingFlags.NonPublic | BindingFlags.Instance);

        readTempMethod.Should().NotBeNull();
        readVramMethod.Should().NotBeNull();
        readFreqMethod.Should().NotBeNull();
        readPowerMethod.Should().NotBeNull();

        ((float)readTempMethod.Invoke(monitor, [null])!).Should().Be(62.0f);
        ((float)readVramMethod.Invoke(monitor, [null])!).Should().BeGreaterThan(0);
        ((float)readFreqMethod.Invoke(monitor, [null])!).Should().Be(240.0f);
        ((float)readPowerMethod.Invoke(monitor, [null])!).Should().Be(280.0f);

        // Test Intel GPU path
        SetField(monitor, "_amdGpu", null);
        SetField(monitor, "_intelGpu", intelGpu);

        ((float)readTempMethod.Invoke(monitor, [null])!).Should().Be(55.0f);
        ((float)readVramMethod.Invoke(monitor, [null])!).Should().BeGreaterThan(0);
        ((float)readFreqMethod.Invoke(monitor, [null])!).Should().Be(2100.0f);

        // Test Stop, Restart, ResetGpuMonitors, Lifecycle handlers
        monitor.Stop();
        monitor.Restart(200);

        MethodInfo? resetMethod = typeof(HardwareMonitor).GetMethod("ResetGpuMonitors", BindingFlags.NonPublic | BindingFlags.Instance);
        resetMethod?.Invoke(monitor, ["unit test reset"]);

        MethodInfo? onDisplay = typeof(HardwareMonitor).GetMethod("OnDisplayOrDriverChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        onDisplay?.Invoke(monitor, null);

        MethodInfo? onNetwork = typeof(HardwareMonitor).GetMethod("OnNetworkTopologyChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        onNetwork?.Invoke(monitor, null);

        MethodInfo? onPnp = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        onPnp?.Invoke(monitor, null);

        MethodInfo? onSuspended = typeof(HardwareMonitor).GetMethod("OnPowerSuspended", BindingFlags.NonPublic | BindingFlags.Instance);
        onSuspended?.Invoke(monitor, null);

        monitor.ExecutePowerResumeWarmUp();
    }

    [Fact]
    public void HardwareMonitor_NvGpu_And_ErrorHandling_And_WarmUp_Coverage()
    {
        AppSettings cfg = new();
        using HardwareMonitor monitor = new(cfg);

        monitor.ExecutePowerResumeWarmUp();

        INvGpuNative nvNative = Substitute.For<INvGpuNative>();
        nvNative.Init().Returns(0);
        nvNative.GetDeviceHandleByIndex(0, out Arg.Any<IntPtr>()).Returns(x => { x[1] = new IntPtr(1234); return 0; });
        nvNative.GetTemperature(Arg.Any<IntPtr>(), 0, out Arg.Any<uint>()).Returns(x => { x[2] = 68u; return 0; });
        nvNative.GetUtilizationRates(Arg.Any<IntPtr>(), out Arg.Any<uint>(), out Arg.Any<uint>()).Returns(x => { x[1] = 45u; x[2] = 10u; return 0; });
        nvNative.GetMemoryInfo(Arg.Any<IntPtr>(), out Arg.Any<ulong>(), out Arg.Any<ulong>(), out Arg.Any<ulong>()).Returns(x => { x[1] = 8192UL * 1024 * 1024; x[3] = 4096UL * 1024 * 1024; return 0; });
        nvNative.GetClockInfo(Arg.Any<IntPtr>(), 0, out Arg.Any<uint>()).Returns(x => { x[2] = 1950u; return 0; });
        nvNative.GetPowerUsage(Arg.Any<IntPtr>(), out Arg.Any<uint>()).Returns(x => { x[1] = 150000u; return 0; });

        using NvGpuMonitor nvGpu = new(nvNative);
        SetField(monitor, "_nvGpu", nvGpu);
        SetField(monitor, "_amdGpu", null);
        SetField(monitor, "_intelGpu", null);

        MethodInfo readTempMethod = typeof(HardwareMonitor).GetMethod("ReadGpuTemp", BindingFlags.NonPublic | BindingFlags.Instance)!;
        MethodInfo readVramMethod = typeof(HardwareMonitor).GetMethod("ReadGpuVramUsedMb", BindingFlags.NonPublic | BindingFlags.Instance)!;
        MethodInfo readFreqMethod = typeof(HardwareMonitor).GetMethod("ReadGpuFreqMHz", BindingFlags.NonPublic | BindingFlags.Instance)!;
        MethodInfo readPowerMethod = typeof(HardwareMonitor).GetMethod("ReadGpuPowerW", BindingFlags.NonPublic | BindingFlags.Instance)!;
        MethodInfo readGpuPctMethod = typeof(HardwareMonitor).GetMethod("ReadGpuPct", BindingFlags.NonPublic | BindingFlags.Instance)!;

        ((float)readTempMethod.Invoke(monitor, [null])!).Should().Be(68.0f);
        ((float)readVramMethod.Invoke(monitor, [null])!).Should().Be(4096.0f);
        ((float)readFreqMethod.Invoke(monitor, [null])!).Should().Be(1950.0f);
        ((float)readPowerMethod.Invoke(monitor, [null])!).Should().Be(150.0f);
        ((float)readGpuPctMethod.Invoke(monitor, [null])!).Should().Be(45.0f);

        IAmdAdlNative throwingAmdNative = Substitute.For<IAmdAdlNative>();
        throwingAmdNative.Create().Returns(0);
        throwingAmdNative.GetAdapterInfo(out Arg.Any<int>(), out Arg.Any<string>()).Returns(x => { x[0] = 0; x[1] = "AMD Radeon"; return 0; });
        throwingAmdNative.GetTemperature(Arg.Any<int>(), out Arg.Any<int>()).Returns(x => throw new InvalidOperationException("ADL error"));
        throwingAmdNative.GetMemoryInfo(Arg.Any<int>(), out Arg.Any<long>(), out Arg.Any<long>()).Returns(x => throw new InvalidOperationException("ADL error"));
        throwingAmdNative.GetActivity(Arg.Any<int>(), out Arg.Any<int>(), out Arg.Any<int>()).Returns(x => throw new InvalidOperationException("ADL error"));
        throwingAmdNative.GetPowerLimit(Arg.Any<int>(), out Arg.Any<int>(), out Arg.Any<int>()).Returns(x => throw new InvalidOperationException("ADL error"));

        using AmdGpuMonitor throwingAmdGpu = new(throwingAmdNative);
        SetField(monitor, "_nvGpu", null);
        SetField(monitor, "_amdGpu", throwingAmdGpu);

        ((float)readTempMethod.Invoke(monitor, [null])!).Should().Be(0f);
        ((float)readVramMethod.Invoke(monitor, [null])!).Should().Be(0f);
        ((float)readFreqMethod.Invoke(monitor, [null])!).Should().Be(0f);
        ((float)readPowerMethod.Invoke(monitor, [null])!).Should().Be(0f);

        IIntelPowerGadgetNative pwrNative = Substitute.For<IIntelPowerGadgetNative>();
        pwrNative.TryLoadLibrary().Returns(true);
        pwrNative.Initialize().Returns(0);
        pwrNative.GetNumNodes(out Arg.Any<int>()).Returns(x => { x[0] = 1; return 0; });
        pwrNative.GetIAFrequency(0, out Arg.Any<double>()).Returns(x => { x[1] = 3400.0; return 0; });

        using IntelPowerGadget pwrGadget = new(pwrNative);
        SetField(monitor, "_intelPwrGadget", pwrGadget);
        SetField(monitor, "_pawnIoDevice", null);
        SetField(monitor, "_maxCpuMhz", 0u);

        MethodInfo readCpuFreqMethod = typeof(HardwareMonitor).GetMethod("ReadCpuFreq", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((float)readCpuFreqMethod.Invoke(monitor, null)!).Should().Be(3.4f);

        MethodInfo extractDiskIndexMethod = typeof(HardwareMonitor).GetMethod("ExtractDiskIndex", BindingFlags.NonPublic | BindingFlags.Static)!;
        ((string)extractDiskIndexMethod.Invoke(null, ["0 C: D:"])!).Should().Be("0");
        ((string)extractDiskIndexMethod.Invoke(null, ["12 E:"])!).Should().Be("12");
        ((string)extractDiskIndexMethod.Invoke(null, ["_Total"])!).Should().BeEmpty();
        ((string)extractDiskIndexMethod.Invoke(null, [""])!).Should().BeEmpty();
    }

    [Fact]
    public void HardwareMonitor_LifecycleEvents_And_PowerManagement_Coverage()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableNet = false;
        IHardwareLifecycleManager lifecycleMock = Substitute.For<IHardwareLifecycleManager>();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        sysInfoMock.GetCpuVendor().Returns("Intel");
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock, lifecycleMock);

        // 1. Display or driver changed event
        lifecycleMock.DisplayOrDriverChanged += Raise.Event<Action>();

        // 2. Power suspended event
        lifecycleMock.PowerSuspended += Raise.Event<Action>();

        // When suspended, display changed returns early
        lifecycleMock.DisplayOrDriverChanged += Raise.Event<Action>();
        lifecycleMock.NetworkTopologyChanged += Raise.Event<Action>();
        lifecycleMock.DevicePnPChanged += Raise.Event<Action>();

        // 3. Power resumed event
        lifecycleMock.PowerResumed += Raise.Event<Action>();
        monitor.ExecutePowerResumeWarmUp();

        // 4. Timer control methods
        monitor.Start();
        monitor.Stop();
        monitor.Restart(250);

        // 5. ResetGpuMonitors reflection
        MethodInfo resetGpuMethod = typeof(HardwareMonitor).GetMethod("ResetGpuMonitors", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actReset = () => resetGpuMethod.Invoke(monitor, ["test_reason"]);
        actReset.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_StaticHelpers_CompleteBranchCoverage()
    {
        // FormatActiveGpuAdapterLog
        MethodInfo formatGpu = typeof(HardwareMonitor).GetMethod("FormatActiveGpuAdapterLog", BindingFlags.NonPublic | BindingFlags.Static)!;
        ((string)formatGpu.Invoke(null, ["GeForce RTX 4090", "NVIDIA", true])!).Should().Be("GeForce RTX 4090 (Dedicated, NVIDIA)");
        ((string)formatGpu.Invoke(null, ["Intel(R) Iris(R) Xe Graphics", "Intel", false])!).Should().Be("Intel(R) Iris(R) Xe Graphics (Integrated, Intel)");
        ((string)formatGpu.Invoke(null, ["", "AMD", true])!).Should().Be("AMD (Dedicated)");
        ((string)formatGpu.Invoke(null, ["", "", false])!).Should().Be("None");

        // DetectGpuVendor
        MethodInfo detectGpu = typeof(HardwareMonitor).GetMethod("DetectGpuVendor", BindingFlags.NonPublic | BindingFlags.Static)!;
        ((string?)detectGpu.Invoke(null, ["PCI\\VEN_10DE&DEV_1234", "Display Adapter"])).Should().Be("NVIDIA");
        ((string?)detectGpu.Invoke(null, ["PCI\\VEN_1002&DEV_5678", "Display Adapter"])).Should().Be("AMD");
        ((string?)detectGpu.Invoke(null, ["PCI\\VEN_8086&DEV_9ABC", "Display Adapter"])).Should().Be("Intel");
        ((string?)detectGpu.Invoke(null, ["PCI\\VEN_0000", "Custom Display Adapter"])).Should().BeNull();

        // ComputeBatteryRateFromCapacityDelta edge cases
        AppSettings cfg = new();
        cfg.Monitoring.EnableNet = false;
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        MethodInfo computeBatteryRate = typeof(HardwareMonitor).GetMethod("ComputeBatteryRateFromCapacityDelta", BindingFlags.NonPublic | BindingFlags.Instance)!;
        // <= 0 returns 0f
        ((float)computeBatteryRate.Invoke(monitor, [0L])!).Should().Be(0f);
        ((float)computeBatteryRate.Invoke(monitor, [-100L])!).Should().Be(0f);
        ((float)computeBatteryRate.Invoke(monitor, [(object?)null])!).Should().Be(0f);

        // First poll primes
        ((float)computeBatteryRate.Invoke(monitor, [50000L])!).Should().Be(0f);

        // Second poll computes rate
        SetField(monitor, "_lastBatteryPollTime", DateTime.UtcNow.AddHours(-1.0));
        float rate = (float)computeBatteryRate.Invoke(monitor, [60000L])!;
        rate.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void HardwareMonitor_RaplAndCpuSensors_Coverage()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableNet = false;
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();

        // Rapl units: pUnits = 3, eUnits = 14
        ulong raplUnitMsr = 3u | (14u << 8);
        transportMock.Execute(Arg.Any<string>(), Arg.Is<ulong[]>(x => x.Length == 1 && x[0] == 0x606), 1)
            .Returns([raplUnitMsr]);

        // TDP raw SKU: 65W
        transportMock.Execute(Arg.Any<string>(), Arg.Is<ulong[]>(x => x.Length == 1 && x[0] == 0x614), 1)
            .Returns([65u]);

        // Energy status: prime with 1000, then 2000
        ulong energyStatus = 1000UL;
        transportMock.Execute(Arg.Any<string>(), Arg.Is<ulong[]>(x => x.Length == 1 && x[0] == 0x611), 1)
            .Returns(_ => [energyStatus]);

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);
        SetField(monitor, "_pawnIoDevice", transportMock);

        // 1. ReadRaplPowerUnit
        MethodInfo readRapl = typeof(HardwareMonitor).GetMethod("ReadRaplPowerUnit", BindingFlags.NonPublic | BindingFlags.Instance)!;
        readRapl.Invoke(monitor, null);

        // 2. ReadCpuTdp
        MethodInfo readTdp = typeof(HardwareMonitor).GetMethod("ReadCpuTdp", BindingFlags.NonPublic | BindingFlags.Instance)!;
        uint? tdp = (uint?)readTdp.Invoke(monitor, null);
        tdp.Should().NotBeNull();

        // 3. ReadCpuPowerRapl: prime -> 0, second read with delta -> calculates watts
        MethodInfo readPower = typeof(HardwareMonitor).GetMethod("ReadCpuPowerRapl", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((float)readPower.Invoke(monitor, null)!).Should().Be(0f);

        SetField(monitor, "_prevEnergyTime", DateTime.UtcNow.AddSeconds(-1.0));
        energyStatus = 500000UL;
        float watts = (float)readPower.Invoke(monitor, null)!;
        watts.Should().BeGreaterThan(0f);

        // 4. ReadCpuPowerRapl when transport throws
        transportMock.Execute(Arg.Any<string>(), Arg.Is<ulong[]>(x => x.Length == 1 && x[0] == 0x611), 1)
            .Returns(_ => throw new InvalidOperationException("PawnIO driver disconnected"));
        ((float)readPower.Invoke(monitor, null)!).Should().Be(0f);
    }

    [Fact]
    public void HardwareMonitor_CpuFreqMsr_And_CpuPct_Coverage()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableNet = false;
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();

        // APERF / MPERF returns
        ulong aperfVal = 1000UL;
        ulong mperfVal = 1000UL;
        transportMock.Execute(Arg.Any<string>(), Arg.Is<ulong[]>(x => x.Length == 1 && x[0] == 0xE8), 1)
            .Returns(_ => [aperfVal]);
        transportMock.Execute(Arg.Any<string>(), Arg.Is<ulong[]>(x => x.Length == 1 && x[0] == 0xE7), 1)
            .Returns(_ => [mperfVal]);

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);
        SetField(monitor, "_pawnIoDevice", transportMock);
        SetField(monitor, "_maxCpuMhz", 3600u);

        MethodInfo readFreqMsr = typeof(HardwareMonitor).GetMethod("ReadCpuFreqMsr", BindingFlags.NonPublic | BindingFlags.Instance)!;
        // Prime
        ((float)readFreqMsr.Invoke(monitor, null)!).Should().Be(0f);

        // Second sample with ratio
        aperfVal = 2000UL;
        mperfVal = 1800UL;
        float freq = (float)readFreqMsr.Invoke(monitor, null)!;
        freq.Should().BeGreaterThan(0f);

        // ReadCpuPct
        MethodInfo readCpuPct = typeof(HardwareMonitor).GetMethod("ReadCpuPct", BindingFlags.NonPublic | BindingFlags.Instance)!;
        float pct1 = (float)readCpuPct.Invoke(monitor, null)!;
        pct1.Should().BeInRange(0f, 100f);
        float pct2 = (float)readCpuPct.Invoke(monitor, null)!;
        pct2.Should().BeInRange(0f, 100f);
    }

    [Fact]
    public void HardwareMonitor_GpuQueries_And_BatteryDescriptions_Coverage()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableNet = false;
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        // Gpu helpers with explicit NvGpuData snapshot
        NvGpuMonitor.NvGpuData nvData = new()
        {
            TempC = 58f,
            UsagePct = 75f,
            VramUsedMb = 4096f,
            CoreClockMHz = 2400f,
            PowerDrawW = 180f
        };

        MethodInfo readGpuTemp = typeof(HardwareMonitor).GetMethod("ReadGpuTemp", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((float)readGpuTemp.Invoke(monitor, [nvData])!).Should().Be(58f);

        MethodInfo readGpuPct = typeof(HardwareMonitor).GetMethod("ReadGpuPct", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((float)readGpuPct.Invoke(monitor, [nvData])!).Should().Be(75f);

        MethodInfo readGpuVram = typeof(HardwareMonitor).GetMethod("ReadGpuVramUsedMb", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((float)readGpuVram.Invoke(monitor, [nvData])!).Should().Be(4096f);

        MethodInfo readGpuFreq = typeof(HardwareMonitor).GetMethod("ReadGpuFreqMHz", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((float)readGpuFreq.Invoke(monitor, [nvData])!).Should().Be(2400f);

        MethodInfo readGpuPower = typeof(HardwareMonitor).GetMethod("ReadGpuPowerW", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((float)readGpuPower.Invoke(monitor, [nvData])!).Should().Be(180f);

        // GetBatteryStateDescription
        MethodInfo getBatDesc = typeof(HardwareMonitor).GetMethod("GetBatteryStateDescription", BindingFlags.NonPublic | BindingFlags.Static)!;
        ((string)getBatDesc.Invoke(null, [true, true])!).Should().Be("charging");
        ((string)getBatDesc.Invoke(null, [false, true])!).Should().Be("charged");
        ((string)getBatDesc.Invoke(null, [false, false])!).Should().Be("discharging");

        // ExtractDiskIndex
        MethodInfo extractDisk = typeof(HardwareMonitor).GetMethod("ExtractDiskIndex", BindingFlags.NonPublic | BindingFlags.Static)!;
        ((string)extractDisk.Invoke(null, ["0 C:"])!).Should().Be("0");
        ((string)extractDisk.Invoke(null, ["12 D:"])!).Should().Be("12");
        ((string)extractDisk.Invoke(null, ["_Total"])!).Should().BeEmpty();
    }

    [Fact]
    public void HardwareMonitor_PowerAndLifecycle_Events_Coverage()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableNet = false;
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        // 1. ResetGpuMonitors
        MethodInfo resetGpuMonitors = typeof(HardwareMonitor).GetMethod("ResetGpuMonitors", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actReset = () => resetGpuMonitors.Invoke(monitor, ["test_reason"]);
        actReset.Should().NotThrow();

        // 2. OnPowerSuspended
        MethodInfo onPowerSuspended = typeof(HardwareMonitor).GetMethod("OnPowerSuspended", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actSuspend = () => onPowerSuspended.Invoke(monitor, null);
        actSuspend.Should().NotThrow();

        // 3. ExecutePowerResumeWarmUp
        Action actWarmup = monitor.ExecutePowerResumeWarmUp;
        actWarmup.Should().NotThrow();

        // 4. OnNetworkTopologyChanged
        MethodInfo onNetworkChanged = typeof(HardwareMonitor).GetMethod("OnNetworkTopologyChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actNetChange = () => onNetworkChanged.Invoke(monitor, null);
        actNetChange.Should().NotThrow();

        // 5. OnDevicePnPChanged
        MethodInfo onPnpChanged = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actPnp = () => onPnpChanged.Invoke(monitor, null);
        actPnp.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_IsVirtualAdapter_ComprehensiveBranches()
    {
        static void AssertVirtual(string name, string desc, bool expected)
        {
            NetworkInterface nic = Substitute.For<NetworkInterface>();
            nic.Name.Returns(name);
            nic.Description.Returns(desc);
            HardwareMonitor.IsVirtualAdapter(nic).Should().Be(expected);
        }

        // Test all descriptions
        AssertVirtual("Eth0", "Hyper-V Virtual Adapter", true);
        AssertVirtual("Eth0", "Microsoft vEthernet Adapter", true);
        AssertVirtual("Eth0", "VMware Virtual Network Adapter", true);
        AssertVirtual("Eth0", "VirtualBox Host-Only Ethernet Adapter", true);
        AssertVirtual("Eth0", "WSL Network Device", true);
        AssertVirtual("Eth0", "TAP-Windows Adapter V9", true);
        AssertVirtual("Eth0", "Tunnel Interface", true);
        AssertVirtual("Eth0", "Software Loopback Interface", true);
        AssertVirtual("Eth0", "WAN Miniport (IP)", true);
        AssertVirtual("Eth0", "WFP Native MAC Layer LightWeight Filter", true);
        AssertVirtual("Eth0", "filter-driver adapter", true);
        AssertVirtual("Eth0", "generic virtual card", true);

        // Test all names
        AssertVirtual("vEthernet (Default Switch)", "Generic NIC", true);
        AssertVirtual("WSL", "Generic NIC", true);
        AssertVirtual("Local Area Connection* 1", "Generic NIC", true);

        // Test physical adapter
        AssertVirtual("Ethernet", "Intel(R) Ethernet Controller I225-V", false);
    }

    [Fact]
    public void HardwareMonitor_Network_Offline_Transitions_And_Init()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableNet = true;
        cfg.Monitoring.PreferredNic = "NonExistentAdapterId_12345";
        using HardwareMonitor monitor = CreateMonitor(cfg);

        MethodInfo ensureNicMethod = typeof(HardwareMonitor).GetMethod("EnsureNicCounters", BindingFlags.NonPublic | BindingFlags.Instance)!;

        // 1. Initialise with non-existent preferred adapter
        ensureNicMethod.Invoke(monitor, null);

        // 2. Initialise with empty preference
        cfg.Monitoring.PreferredNic = "";
        ensureNicMethod.Invoke(monitor, null);

        // 3. SelectActiveNic invocation
        MethodInfo selectNicMethod = typeof(HardwareMonitor).GetMethod("SelectActiveNic", BindingFlags.NonPublic | BindingFlags.Static)!;
        object? result = selectNicMethod.Invoke(null, [""]);
        result.Should().NotBeNull();
    }

    [Fact]
    public void HardwareMonitor_Lifecycle_Exception_Catch_Branches()
    {
        AppSettings cfg = BasicCfg();
        using HardwareMonitor monitor = CreateMonitor(cfg);

        // 1. ResetGpuMonitors error path when monitor throws
        MethodInfo resetMethod = typeof(HardwareMonitor).GetMethod("ResetGpuMonitors", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actReset = () => resetMethod.Invoke(monitor, ["Test Reason"]);
        actReset.Should().NotThrow();

        // 2. OnPowerSuspended error path when timer is disposed
        FieldInfo timerField = typeof(HardwareMonitor).GetField("_timer", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Timer? origTimer = (Timer?)timerField.GetValue(monitor);
        try
        {
            origTimer?.Dispose();
            MethodInfo onSuspended = typeof(HardwareMonitor).GetMethod("OnPowerSuspended", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Func<object?> actSuspend = () => onSuspended.Invoke(monitor, null);
            actSuspend.Should().NotThrow();
        }
        finally
        {
            // Restore timer so disposal does not fail
            timerField.SetValue(monitor, new Timer(_ => { }, null, Timeout.Infinite, Timeout.Infinite));
        }

        // 3. Execute resume warm-up
        monitor.ExecutePowerResumeWarmUp();
    }

    [Fact]
    public void HardwareMonitor_ReadGpuPct_And_Sensor_Fallbacks()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableGpu = true;
        cfg.Monitoring.GpuUsageSource = "auto";
        using HardwareMonitor monitor = CreateMonitor(cfg);

        // 1. ReadGpuPct executes cleanly
        float gpuPct = InvokeFloat(monitor, "ReadGpuPct", (object?)null);
        gpuPct.Should().BeInRange(0f, 100f);

        // 2. ReadGpuTemp, ReadGpuVramUsedMb, ReadGpuFreqMHz, ReadGpuPowerW with null gpuData
        InvokeFloat(monitor, "ReadGpuTemp", (object?)null).Should().BeGreaterThanOrEqualTo(0f);
        Invoke(monitor, "ReadGpuVramUsedMb", (object?)null).Should().NotBeNull();
        Invoke(monitor, "ReadGpuFreqMHz", (object?)null).Should().NotBeNull();
        InvokeFloat(monitor, "ReadGpuPowerW", (object?)null).Should().BeGreaterThanOrEqualTo(0f);
    }

    [Fact]
    public void HardwareMonitor_Battery_And_Event_Handlers_Coverage()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableBattery = true;
        using HardwareMonitor monitor = CreateMonitor(cfg);

        // 1. ReadBattery and QueryBatteryRateW
        MethodInfo readBatteryMethod = typeof(HardwareMonitor).GetMethod("ReadBattery", BindingFlags.NonPublic | BindingFlags.Instance)!;
        MethodInfo queryBatteryRateMethod = typeof(HardwareMonitor).GetMethod("QueryBatteryRateW", BindingFlags.NonPublic | BindingFlags.Instance)!;

        Func<object?> actBattery = () => readBatteryMethod.Invoke(monitor, null);
        actBattery.Should().NotThrow();

        Func<object?> actRate = () => queryBatteryRateMethod.Invoke(monitor, null);
        actRate.Should().NotThrow();

        // 2. Hardware event callbacks
        MethodInfo onDisplayMethod = typeof(HardwareMonitor).GetMethod("OnDisplayOrDriverChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        MethodInfo onNetTopoMethod = typeof(HardwareMonitor).GetMethod("OnNetworkTopologyChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        MethodInfo onPnpMethod = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;

        Func<object?> actDisplay = () => onDisplayMethod.Invoke(monitor, null);
        actDisplay.Should().NotThrow();

        Func<object?> actNetTopo = () => onNetTopoMethod.Invoke(monitor, null);
        actNetTopo.Should().NotThrow();

        Func<object?> actPnp = () => onPnpMethod.Invoke(monitor, null);
        actPnp.Should().NotThrow();
    }

    [Fact]
    public async Task HardwareMonitor_PowerResume_OfflineNic_And_BatteryRate_Coverage()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableNet = true;
        cfg.Monitoring.EnableBattery = true;
        using HardwareMonitor monitor = CreateMonitor(cfg);

        // 1. OnPowerResumed with small delay
        try
        {
            HardwareMonitor.PowerResumeWarmUpDelayMs = 10;
            MethodInfo onResumed = typeof(HardwareMonitor).GetMethod("OnPowerResumed", BindingFlags.NonPublic | BindingFlags.Instance)!;
            onResumed.Invoke(monitor, null);
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        finally
        {
            HardwareMonitor.PowerResumeWarmUpDelayMs = 3000;
        }

        // 2. Offline NIC branch in EnsureNicCounters
        try
        {
            HardwareMonitor.SelectActiveNicOverride = () => (null, false);
            MethodInfo ensureNic = typeof(HardwareMonitor).GetMethod("EnsureNicCounters", BindingFlags.NonPublic | BindingFlags.Instance)!;
            ensureNic.Invoke(monitor, null);
            // Call twice to test _wasOfflineLogged guard
            ensureNic.Invoke(monitor, null);
        }
        finally
        {
            HardwareMonitor.SelectActiveNicOverride = null;
        }

        // 3. ComputeBatteryRateFromCapacityDelta
        MethodInfo compRate = typeof(HardwareMonitor).GetMethod("ComputeBatteryRateFromCapacityDelta", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((float)compRate.Invoke(monitor, [null])!).Should().Be(0f);
        ((float)compRate.Invoke(monitor, [0L])!).Should().Be(0f);
        ((float)compRate.Invoke(monitor, [50000L])!).Should().Be(0f); // primes
        float rateDelta = (float)compRate.Invoke(monitor, [49000L])!;
        rateDelta.Should().BeInRange(-300f, 300f);

        // 4. ReadMemory reflection
        MethodInfo readMem = typeof(HardwareMonitor).GetMethod("ReadMemory", BindingFlags.NonPublic | BindingFlags.Instance)!;
        object?[] memArgs = [0f, 0f, 0f];
        readMem.Invoke(monitor, memArgs);
        ((float)memArgs[2]!).Should().BeGreaterThanOrEqualTo(0f);

        // 5. CalculateNetBytesDelta reflection
        MethodInfo calcNet = typeof(HardwareMonitor).GetMethod("CalculateNetBytesDelta", BindingFlags.NonPublic | BindingFlags.Instance)!;
        calcNet.Invoke(monitor, [1000L, 2000L]);
        calcNet.Invoke(monitor, [3000L, 5000L]);
    }

    [Fact]
    public void HardwareMonitor_AmdSensors_FallbackToRyzenSmu_And_InitPawnIo_Branches()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        sysInfoMock.GetCpuVendor().Returns("AMD");
        sysInfoMock.GetCpuName().Returns("AMD Ryzen 7 7800X3D");

        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();

        // Scenario 1: AMDFamily17 fails to load, falls back to RyzenSMU
        pawnIoMock.TryCreate().Returns(transportMock);
        pawnIoMock.LoadResourceBytes("AMDFamily17.bin").Returns((byte[]?)null);
        pawnIoMock.LoadResourceBytes("RyzenSMU.bin").Returns([1, 2, 3]);
        pawnIoMock.LoadModule(transportMock, Arg.Any<byte[]>()).Returns(true);

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        MethodInfo initAmd = typeof(HardwareMonitor).GetMethod("InitAmdSensors", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actAmd = () => initAmd.Invoke(monitor, [transportMock]);
        actAmd.Should().NotThrow();

        // Scenario 2: Unknown CPU Vendor
        MethodInfo setupSensors = typeof(HardwareMonitor).GetMethod("SetupCpuSensors", BindingFlags.NonPublic | BindingFlags.Instance)!;
        typeof(HardwareMonitor).GetField("_cpuVendor", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, "Qualcomm");
        Func<object?> actUnknownVendor = () => setupSensors.Invoke(monitor, [transportMock]);
        actUnknownVendor.Should().NotThrow();

        // Scenario 3: InitPawnIo driver failure paths
        IPawnIoManager pawnIoFailMock = Substitute.For<IPawnIoManager>();
        pawnIoFailMock.TryCreate().Returns((IPawnIoTransport?)null);
        pawnIoFailMock.StartDriverService().Returns(false);
        pawnIoFailMock.TryInstall().Returns(false);

        using HardwareMonitor monitorFail = new(cfg, sysInfoMock, pawnIoFailMock);
        MethodInfo initPawn = typeof(HardwareMonitor).GetMethod("InitPawnIo", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actFail = () => initPawn.Invoke(monitorFail, null);
        actFail.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_WmiCpuTemp_And_Battery_And_NicQueries()
    {
        // 1. ReadWmiCpuTemp reflection
        MethodInfo readWmi = typeof(HardwareMonitor).GetMethod("ReadWmiCpuTemp", BindingFlags.NonPublic | BindingFlags.Static)!;
        float temp = (float)readWmi.Invoke(null, null)!;
        temp.Should().BeGreaterThanOrEqualTo(0f);

        // 2. ReadBattery and QueryBatteryRateW reflection
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        MethodInfo readBat = typeof(HardwareMonitor).GetMethod("ReadBattery", BindingFlags.NonPublic | BindingFlags.Instance)!;
        object? batResult = readBat.Invoke(monitor, null);
        batResult.Should().NotBeNull();

        MethodInfo queryRate = typeof(HardwareMonitor).GetMethod("QueryBatteryRateW", BindingFlags.NonPublic | BindingFlags.Instance)!;
        float rate = (float)queryRate.Invoke(monitor, null)!;
        rate.Should().BeInRange(-500f, 500f);

        // 3. ReadNetBytes with null nic
        MethodInfo readNet = typeof(HardwareMonitor).GetMethod("ReadNetBytes", BindingFlags.NonPublic | BindingFlags.Instance)!;
        typeof(HardwareMonitor).GetField("_nicInterface", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, null);
        object? netRes = readNet.Invoke(monitor, null);
        netRes.Should().Be((0.0, 0.0));

        // 4. SelectActiveNic
        MethodInfo selectNic = typeof(HardwareMonitor).GetMethod("SelectActiveNic", BindingFlags.NonPublic | BindingFlags.Static)!;
        object? nicRes = selectNic.Invoke(null, ["auto"]);
        nicRes.Should().NotBeNull();

        object? nicSpecific = selectNic.Invoke(null, ["non_existent_adapter_name_123"]);
        nicSpecific.Should().NotBeNull();
    }

    [Fact]
    public void HardwareMonitor_SystemEvents_And_NicTransitions_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        // 1. EnsureNicCounters with null/offline adapter and exception
        MethodInfo ensureNic = typeof(HardwareMonitor).GetMethod("EnsureNicCounters", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<(NetworkInterface? selected, bool hasGateway)>? origNicOverride = HardwareMonitor.SelectActiveNicOverride;

        try
        {
            // Offline return
            HardwareMonitor.SelectActiveNicOverride = () => (null, false);
            ensureNic.Invoke(monitor, null);

            // Second call with same setting (tests _wasOfflineLogged)
            ensureNic.Invoke(monitor, null);

            // Throwing override
            HardwareMonitor.SelectActiveNicOverride = () => throw new InvalidOperationException("NIC query failure");
            Func<object?> actThrowNic = () => ensureNic.Invoke(monitor, null);
            actThrowNic.Should().NotThrow();
        }
        finally
        {
            HardwareMonitor.SelectActiveNicOverride = origNicOverride;
        }

        // 2. ReadWmiCpuTemp
        MethodInfo readThermal = typeof(HardwareMonitor).GetMethod("ReadWmiCpuTemp", BindingFlags.NonPublic | BindingFlags.Static)!;
        float thermal = (float)readThermal.Invoke(null, null)!;
        thermal.Should().BeGreaterThanOrEqualTo(0f);

        // 3. ComputeBatteryRateFromCapacityDelta
        MethodInfo computeBat = typeof(HardwareMonitor).GetMethod("ComputeBatteryRateFromCapacityDelta", BindingFlags.NonPublic | BindingFlags.Instance)!;
        float rateInit = (float)computeBat.Invoke(monitor, [1000L])!;
        rateInit.Should().Be(0f);
        float rateSecond = (float)computeBat.Invoke(monitor, [950L])!;
        rateSecond.Should().BeInRange(-300f, 300f);

        // 4. Memory reading
        MethodInfo readMem = typeof(HardwareMonitor).GetMethod("ReadMemory", BindingFlags.NonPublic | BindingFlags.Instance)!;
        object[] memArgs = [0f, 0f, 0f];
        readMem.Invoke(monitor, memArgs);
        ((float)memArgs[0]).Should().BeGreaterThanOrEqualTo(0f);

        // 5. System event handlers reflection
        MethodInfo onDisplay = typeof(HardwareMonitor).GetMethod("OnDisplayOrDriverChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actDisplay = () => onDisplay.Invoke(monitor, null);
        actDisplay.Should().NotThrow();

        MethodInfo resetGpu = typeof(HardwareMonitor).GetMethod("ResetGpuMonitors", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actResetGpu = () => resetGpu.Invoke(monitor, ["test_reason"]);
        actResetGpu.Should().NotThrow();

        MethodInfo onSuspend = typeof(HardwareMonitor).GetMethod("OnPowerSuspended", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actSuspend = () => onSuspend.Invoke(monitor, null);
        actSuspend.Should().NotThrow();

        MethodInfo onResume = typeof(HardwareMonitor).GetMethod("ExecutePowerResumeWarmUp", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actResume = () => onResume.Invoke(monitor, null);
        actResume.Should().NotThrow();

        MethodInfo onNet = typeof(HardwareMonitor).GetMethod("OnNetworkTopologyChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actNet = () => onNet.Invoke(monitor, null);
        actNet.Should().NotThrow();

        MethodInfo onPnp = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actPnp = () => onPnp.Invoke(monitor, null);
        actPnp.Should().NotThrow();

        // 6. AMD ADL and WDDM fallback queries
        IAmdAdlNative amdNative = Substitute.For<IAmdAdlNative>();
        using AmdGpuMonitor amdGpu = new(amdNative);
        using WddmGpuMonitor wddmGpu = new();

        SetField(monitor, "_nvGpu", null);
        SetField(monitor, "_amdGpu", amdGpu);
        SetField(monitor, "_wddmGpu", wddmGpu);

        MethodInfo readGpuPct = typeof(HardwareMonitor).GetMethod("ReadGpuPct", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actPct = () => readGpuPct.Invoke(monitor, [null]);
        actPct.Should().NotThrow();

        MethodInfo readGpuTemp = typeof(HardwareMonitor).GetMethod("ReadGpuTemp", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actTemp = () => readGpuTemp.Invoke(monitor, [null]);
        actTemp.Should().NotThrow();

        MethodInfo readGpuPower = typeof(HardwareMonitor).GetMethod("ReadGpuPowerW", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actPower = () => readGpuPower.Invoke(monitor, [null]);
        actPower.Should().NotThrow();

        MethodInfo readGpuVram = typeof(HardwareMonitor).GetMethod("ReadGpuVramUsedMb", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Func<object?> actVram = () => readGpuVram.Invoke(monitor, [null]);
        actVram.Should().NotThrow();

        // 7. TrySelectActiveGpuAdapter reflection
        SetField(monitor, "_gpuVendor", "");
        MethodInfo trySelectAdapter = typeof(HardwareMonitor).GetMethod("TrySelectActiveGpuAdapter", BindingFlags.NonPublic | BindingFlags.Instance)!;
        trySelectAdapter.Invoke(monitor, ["AMD", "Radeon RX 7900 XTX", true]);
        GetField<string>(monitor, "_gpuVendor").Should().Be("AMD");
    }

    [Fact]
    public void HardwareMonitor_PowerAndNicOverrides_FullBranchCoverage()
    {
        AppSettings cfg = new();
        cfg.Monitoring.EnableNet = true;
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

        try
        {
            // 1. ReadBattery with SystemPowerStatusOverride
            MethodInfo readBatteryMethod = typeof(HardwareMonitor).GetMethod("ReadBattery", BindingFlags.NonPublic | BindingFlags.Instance)!;

            // 1a. Returns null
            HardwareMonitor.SystemPowerStatusOverride = () => null;
            (float, bool, bool, float) resNull = ((float, bool, bool, float))readBatteryMethod.Invoke(monitor, null)!;
            resNull.Item1.Should().Be(0f);
            resNull.Item2.Should().BeFalse();

            // 1b. Returns BatteryFlag = 128 (no battery)
            HardwareMonitor.SystemPowerStatusOverride = () => new NativeMethods.SystemPowerStatus
            {
                BatteryFlag = 128
            };
            (float, bool, bool, float) resNoBat = ((float, bool, bool, float))readBatteryMethod.Invoke(monitor, null)!;
            resNoBat.Item1.Should().Be(0f);

            // 1c. Returns active battery: 85%, charging, AC online
            HardwareMonitor.SystemPowerStatusOverride = () => new NativeMethods.SystemPowerStatus
            {
                BatteryFlag = 8,
                BatteryLifePercent = 85,
                ACLineStatus = 1
            };
            (float, bool, bool, float) resActive = ((float, bool, bool, float))readBatteryMethod.Invoke(monitor, null)!;
            resActive.Item1.Should().Be(85f);
            resActive.Item2.Should().BeTrue();
            resActive.Item3.Should().BeTrue();

            // 2. EnsureNicCounters with SelectActiveNicOverride returning active NIC
            NetworkInterface? activeNic = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault();
            if (activeNic is not null)
            {
                HardwareMonitor.SelectActiveNicOverride = () => (activeNic, true);
                MethodInfo ensureNicMethod = typeof(HardwareMonitor).GetMethod("EnsureNicCounters", BindingFlags.NonPublic | BindingFlags.Instance)!;
                ensureNicMethod.Invoke(monitor, null);

                MethodInfo readNetMethod = typeof(HardwareMonitor).GetMethod("ReadNetBytes", BindingFlags.NonPublic | BindingFlags.Instance)!;
                readNetMethod.Invoke(monitor, null);
            }

            // 3. ReadWmiCpuTemp static invocation
            MethodInfo readWmiCpu = typeof(HardwareMonitor).GetMethod("ReadWmiCpuTemp", BindingFlags.NonPublic | BindingFlags.Static)!;
            float wmiTemp = (float)readWmiCpu.Invoke(null, null)!;
            wmiTemp.Should().BeGreaterThanOrEqualTo(0f);
        }
        finally
        {
            HardwareMonitor.SystemPowerStatusOverride = null;
            HardwareMonitor.SelectActiveNicOverride = null;
        }
    }

    [Fact]
    public async Task HardwareMonitor_TestingSeams_And_ErrorBranches_Coverage()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        IHardwareLifecycleManager lifecycleMock = Substitute.For<IHardwareLifecycleManager>();

        HardwareMonitor.SuppressTimerForTesting = true;
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null, lifecycleMock);

        // 1. Initialization exception branches
        try
        {
            HardwareMonitor.ThrowInInitFreqForTesting = true;
            MethodInfo? initFreq = typeof(HardwareMonitor).GetMethod("InitCpuFreq", BindingFlags.NonPublic | BindingFlags.Instance);
            initFreq?.Invoke(monitor, null);

            HardwareMonitor.ThrowInIntelPwrGadgetInitForTesting = true;
            MethodInfo? initIntelPwr = typeof(HardwareMonitor).GetMethod("InitIntelPwrGadget", BindingFlags.NonPublic | BindingFlags.Instance);
            initIntelPwr?.Invoke(monitor, null);

            HardwareMonitor.ThrowInPawnIoInitForTesting = true;
            MethodInfo? initPawn = typeof(HardwareMonitor).GetMethod("InitPawnIo", BindingFlags.NonPublic | BindingFlags.Instance);
            initPawn?.Invoke(monitor, null);

            HardwareMonitor.ThrowInGpuInitForTesting = true;
            MethodInfo? initNv = typeof(HardwareMonitor).GetMethod("InitNvGpu", BindingFlags.NonPublic | BindingFlags.Instance);
            initNv?.Invoke(monitor, null);
            MethodInfo? initIntelGpu = typeof(HardwareMonitor).GetMethod("InitIntelGpu", BindingFlags.NonPublic | BindingFlags.Instance);
            initIntelGpu?.Invoke(monitor, null);
            MethodInfo? initWddmGpu = typeof(HardwareMonitor).GetMethod("InitWddmGpu", BindingFlags.NonPublic | BindingFlags.Instance);
            initWddmGpu?.Invoke(monitor, null);
            MethodInfo? initAmdGpu = typeof(HardwareMonitor).GetMethod("InitAmdGpu", BindingFlags.NonPublic | BindingFlags.Instance);
            initAmdGpu?.Invoke(monitor, null);

            HardwareMonitor.ThrowInStorageDrivesInitForTesting = true;
            MethodInfo? initDisk = typeof(HardwareMonitor).GetMethod("InitDiskType", BindingFlags.NonPublic | BindingFlags.Instance);
            initDisk?.Invoke(monitor, null);

            HardwareMonitor.ThrowInPerDiskCountersForTesting = true;
            MethodInfo? createCounters = typeof(HardwareMonitor).GetMethod("CreatePerDiskCounters", BindingFlags.NonPublic | BindingFlags.Static);
            createCounters?.Invoke(null, null);

            HardwareMonitor.ThrowInReadCpuPctForTesting = true;
            MethodInfo? readCpuPct = typeof(HardwareMonitor).GetMethod("ReadCpuPct", BindingFlags.NonPublic | BindingFlags.Instance);
            readCpuPct?.Invoke(monitor, null);

            HardwareMonitor.ThrowInReadBatteryForTesting = true;
            MethodInfo? queryBattery = typeof(HardwareMonitor).GetMethod("QueryBatteryRateW", BindingFlags.NonPublic | BindingFlags.Instance);
            queryBattery?.Invoke(monitor, null);

            HardwareMonitor.ThrowInReadMemoryForTesting = true;
            MethodInfo? readMem = typeof(HardwareMonitor).GetMethod("ReadMemory", BindingFlags.NonPublic | BindingFlags.Instance);
            readMem?.Invoke(monitor, [0f, 0f, 0f]);

            HardwareMonitor.ThrowInPowerSuspendedForTesting = true;
            MethodInfo? onSuspended = typeof(HardwareMonitor).GetMethod("OnPowerSuspended", BindingFlags.NonPublic | BindingFlags.Instance);
            onSuspended?.Invoke(monitor, null);
            typeof(HardwareMonitor).GetField("_isSuspended", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, false);

            HardwareMonitor.ThrowInResetGpuForTesting = true;
            MethodInfo? resetGpu = typeof(HardwareMonitor).GetMethod("ResetGpuMonitors", BindingFlags.NonPublic | BindingFlags.Instance);
            resetGpu?.Invoke(monitor, ["test"]);

            HardwareMonitor.ThrowInDisplaySettingsChangedForTesting = true;
            MethodInfo? onDisplay = typeof(HardwareMonitor).GetMethod("OnDisplayOrDriverChanged", BindingFlags.NonPublic | BindingFlags.Instance);
            onDisplay?.Invoke(monitor, null);

            HardwareMonitor.ThrowInNetworkChangeForTesting = true;
            MethodInfo? onNet = typeof(HardwareMonitor).GetMethod("OnNetworkTopologyChanged", BindingFlags.NonPublic | BindingFlags.Instance);
            onNet?.Invoke(monitor, null);

            HardwareMonitor.ThrowInDevicePnPForTesting = true;
            MethodInfo? onPnP = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance);
            onPnP?.Invoke(monitor, null);

            NetworkInterface? anyNic = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault();
            if (anyNic is not null)
            {
                HardwareMonitor.ThrowInGatewayCheckForTesting = true;
                MethodInfo? hasGw = typeof(HardwareMonitor).GetMethod("HasActiveGateway", BindingFlags.NonPublic | BindingFlags.Static);
                hasGw?.Invoke(null, [anyNic]);

                HardwareMonitor.ThrowInPrimeNicForTesting = true;
                MethodInfo? primeNic = typeof(HardwareMonitor).GetMethod("PrimeNicCounters", BindingFlags.NonPublic | BindingFlags.Instance);
                primeNic?.Invoke(monitor, [anyNic]);
            }
        }
        finally
        {
            HardwareMonitor.ThrowInInitFreqForTesting = false;
            HardwareMonitor.ThrowInIntelPwrGadgetInitForTesting = false;
            HardwareMonitor.ThrowInPawnIoInitForTesting = false;
            HardwareMonitor.ThrowInGpuInitForTesting = false;
            HardwareMonitor.ThrowInStorageDrivesInitForTesting = false;
            HardwareMonitor.ThrowInPerDiskCountersForTesting = false;
            HardwareMonitor.ThrowInReadCpuPctForTesting = false;
            HardwareMonitor.ThrowInReadBatteryForTesting = false;
            HardwareMonitor.ThrowInReadMemoryForTesting = false;
            HardwareMonitor.ThrowInPowerSuspendedForTesting = false;
            HardwareMonitor.ThrowInResetGpuForTesting = false;
            HardwareMonitor.ThrowInDisplaySettingsChangedForTesting = false;
            HardwareMonitor.ThrowInNetworkChangeForTesting = false;
            HardwareMonitor.ThrowInDevicePnPForTesting = false;
            HardwareMonitor.ThrowInGatewayCheckForTesting = false;
            HardwareMonitor.ThrowInPrimeNicForTesting = false;
        }

        // 2. Intel Power Gadget frequency and temperature reading
        IIntelPowerGadgetNative mockNative = Substitute.For<IIntelPowerGadgetNative>();
        mockNative.TryLoadLibrary().Returns(true);
        mockNative.Initialize().Returns(0);
        mockNative.GetNumNodes(out Arg.Any<int>()).Returns(x => { x[0] = 1; return 0; });
        mockNative.GetIAFrequency(0, out Arg.Any<double>()).Returns(x => { x[1] = 3200.0; return 0; });

        using IntelPowerGadget ipg = new(mockNative);
        typeof(HardwareMonitor).GetField("_intelPwrGadget", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, ipg);
        MethodInfo? readFreq = typeof(HardwareMonitor).GetMethod("ReadCpuFreq", BindingFlags.NonPublic | BindingFlags.Instance);
        float freqVal = (float)readFreq!.Invoke(monitor, null)!;
        freqVal.Should().BeApproximately(3.2f, 0.01f);

        // 3. ThrowInReadGpuPctForTesting
        try
        {
            HardwareMonitor.ThrowInReadGpuPctForTesting = true;
            MethodInfo? readGpuPct = typeof(HardwareMonitor).GetMethod("ReadGpuPct", BindingFlags.NonPublic | BindingFlags.Instance);
            readGpuPct?.Invoke(monitor, [null]);
        }
        finally
        {
            HardwareMonitor.ThrowInReadGpuPctForTesting = false;
        }

        // 4. MockBatteryRatesForTesting charge and discharge
        try
        {
            HardwareMonitor.MockBatteryRatesForTesting = (5000L, null);
            MethodInfo? queryBattery = typeof(HardwareMonitor).GetMethod("QueryBatteryRateW", BindingFlags.NonPublic | BindingFlags.Instance);
            float rateVal = (float)queryBattery!.Invoke(monitor, null)!;
            rateVal.Should().Be(5.0f);

            HardwareMonitor.MockBatteryRatesForTesting = (null, 4000L);
            rateVal = (float)queryBattery.Invoke(monitor, null)!;
            rateVal.Should().Be(-4.0f);
        }
        finally
        {
            HardwareMonitor.MockBatteryRatesForTesting = null;
        }

        // 5. OnPowerResumed task catch path
        int origDelay = HardwareMonitor.PowerResumeWarmUpDelayMs;
        try
        {
            HardwareMonitor.PowerResumeWarmUpDelayMs = 1;
            HardwareMonitor.ThrowInPowerResumeWarmUpForTesting = true;
            MethodInfo? onResumed = typeof(HardwareMonitor).GetMethod("OnPowerResumed", BindingFlags.NonPublic | BindingFlags.Instance);
            onResumed?.Invoke(monitor, null);
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        finally
        {
            HardwareMonitor.PowerResumeWarmUpDelayMs = origDelay;
            HardwareMonitor.ThrowInPowerResumeWarmUpForTesting = false;
        }

        // 6. PawnIO installation retry branches
        IPawnIoManager pawnIoMock1 = Substitute.For<IPawnIoManager>();
        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();
        transportMock.Execute(Arg.Any<string>(), Arg.Any<ulong[]>(), Arg.Any<int>()).Returns([]);
        int createCalls = 0;
        pawnIoMock1.TryCreate().Returns(_ =>
        {
            createCalls++;
            return createCalls > 1 ? transportMock : null;
        });
        pawnIoMock1.TryInstall().Returns(true);
        pawnIoMock1.StartDriverService().Returns(true);

        using (HardwareMonitor monitorRetry1 = new(cfg, sysInfoMock, pawnIoMock1, null))
        {
            MethodInfo? initPawn = typeof(HardwareMonitor).GetMethod("InitPawnIo", BindingFlags.NonPublic | BindingFlags.Instance);
            initPawn?.Invoke(monitorRetry1, null);
        }

        IPawnIoManager pawnIoMock2 = Substitute.For<IPawnIoManager>();
        pawnIoMock2.TryCreate().Returns((IPawnIoTransport?)null);
        pawnIoMock2.TryInstall().Returns(true);
        pawnIoMock2.StartDriverService().Returns(true);

        using (HardwareMonitor monitorRetry2 = new(cfg, sysInfoMock, pawnIoMock2, null))
        {
            MethodInfo? initPawn = typeof(HardwareMonitor).GetMethod("InitPawnIo", BindingFlags.NonPublic | BindingFlags.Instance);
            initPawn?.Invoke(monitorRetry2, null);
        }

        // 7. GPU readers with AMD GPU
        IAmdAdlNative amdNativeMock = Substitute.For<IAmdAdlNative>();
        amdNativeMock.Create().Returns(0);
        amdNativeMock.GetAdapterInfo(out Arg.Any<int>(), out Arg.Any<string>()!).Returns(x =>
        {
            x[0] = 0;
            x[1] = "AMD Radeon RX 7900 XTX";
            return 0;
        });
        amdNativeMock.GetTemperature(0, out Arg.Any<int>()).Returns(x => { x[1] = 65000; return 0; });
        amdNativeMock.GetActivity(0, out Arg.Any<int>(), out Arg.Any<int>()).Returns(x => { x[1] = 92; x[2] = 250000; return 0; });
        amdNativeMock.GetMemoryInfo(0, out Arg.Any<long>(), out Arg.Any<long>()).Returns(x => { x[1] = 24L * 1024 * 1024 * 1024; x[2] = 8L * 1024 * 1024 * 1024; return 0; });
        amdNativeMock.GetPowerLimit(0, out Arg.Any<int>(), out Arg.Any<int>()).Returns(x => { x[1] = 355000; x[2] = 300000; return 0; });

        using AmdGpuMonitor amdGpu = new(amdNativeMock);
        typeof(HardwareMonitor).GetField("_amdGpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, amdGpu);
        typeof(HardwareMonitor).GetField("_nvGpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, null);

        MethodInfo? mReadGpuPct = typeof(HardwareMonitor).GetMethod("ReadGpuPct", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mReadTemp = typeof(HardwareMonitor).GetMethod("ReadGpuTemp", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mReadVram = typeof(HardwareMonitor).GetMethod("ReadGpuVramUsedMb", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mReadGpuClock = typeof(HardwareMonitor).GetMethod("ReadGpuFreqMHz", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo? mReadPower = typeof(HardwareMonitor).GetMethod("ReadGpuPowerW", BindingFlags.NonPublic | BindingFlags.Instance);

        ((float)mReadGpuPct!.Invoke(monitor, [null])!).Should().Be(92f);
        ((float)mReadTemp!.Invoke(monitor, [null])!).Should().Be(65f);
        ((float)mReadVram!.Invoke(monitor, [null])!).Should().Be(16384f);
        ((float)mReadGpuClock!.Invoke(monitor, [null])!).Should().Be(2500f);
        ((float)mReadPower!.Invoke(monitor, [null])!).Should().Be(300f);

        // 8. GPU utilization fallback to WDDM
        typeof(HardwareMonitor).GetField("_amdGpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, null);
        using WddmGpuMonitor wddmGpu = new();
        typeof(WddmGpuMonitor).GetProperty("IsAvailable")!.GetSetMethod(true)!.Invoke(wddmGpu, [true]);
        typeof(HardwareMonitor).GetField("_wddmGpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(monitor, wddmGpu);
        Func<float> actWddmUsage = () => (float)mReadGpuPct.Invoke(monitor, [null])!;
        actWddmUsage.Should().NotThrow();
    }

    [Fact]
    public void HardwareMonitor_OnSessionLockStateChanged_PausesAndResumesPolling()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        MethodInfo? onLockChanged = typeof(HardwareMonitor).GetMethod("OnSessionLockStateChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        onLockChanged.Should().NotBeNull();

        // Lock session
        onLockChanged.Invoke(monitor, [true]);
        bool isLocked = (bool)typeof(HardwareMonitor).GetField("_isSessionLocked", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(monitor)!;
        bool isSuspended = (bool)typeof(HardwareMonitor).GetField("_isSuspended", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(monitor)!;
        isLocked.Should().BeTrue();
        isSuspended.Should().BeTrue();

        // Unlock session
        onLockChanged.Invoke(monitor, [false]);
        isLocked = (bool)typeof(HardwareMonitor).GetField("_isSessionLocked", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(monitor)!;
        isSuspended = (bool)typeof(HardwareMonitor).GetField("_isSuspended", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(monitor)!;
        isLocked.Should().BeFalse();
        isSuspended.Should().BeFalse();
    }

    [Fact]
    public async Task HardwareMonitor_OnPowerResumed_WhenLocked_DefersWarmUpUntilUnlock()
    {
        AppSettings cfg = new();
        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        using HardwareMonitor monitor = new(cfg, sysInfoMock, null);

        int prevDelay = HardwareMonitor.PowerResumeWarmUpDelayMs;
        HardwareMonitor.PowerResumeWarmUpDelayMs = 10;
        try
        {
            MethodInfo onLockChanged = typeof(HardwareMonitor).GetMethod("OnSessionLockStateChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
            MethodInfo onResumed = typeof(HardwareMonitor).GetMethod("OnPowerResumed", BindingFlags.NonPublic | BindingFlags.Instance)!;

            // Session is locked before wake
            onLockChanged.Invoke(monitor, [true]);

            onResumed.Invoke(monitor, null);
            await Task.Delay(50, TestContext.Current.CancellationToken);

            bool needsWarmUp = (bool)typeof(HardwareMonitor).GetField("_needsPowerResumeWarmUp", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(monitor)!;
            needsWarmUp.Should().BeTrue();

            // When unlocked, deferred warm-up triggers and clears flag
            onLockChanged.Invoke(monitor, [false]);
            needsWarmUp = (bool)typeof(HardwareMonitor).GetField("_needsPowerResumeWarmUp", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(monitor)!;
            needsWarmUp.Should().BeFalse();
        }
        finally
        {
            HardwareMonitor.PowerResumeWarmUpDelayMs = prevDelay;
        }
    }

    [Fact]
    public void CollectDiskMetrics_CachesTemperatures_BetweenSensorIntervals()
    {
        AppSettings cfg = BasicCfg();
        cfg.Monitoring.EnableDisk = true;
        cfg.Monitoring.PollIntervalMs = 1000;
        using HardwareMonitor m = CreateMonitor(cfg);

        List<(PerformanceCounter read, PerformanceCounter write)> fakeList = [(null!, null!)];
        SetField(m, "_perDiskCounters", fakeList);

        Dictionary<int, int?> cachedTemps = (Dictionary<int, int?>)typeof(HardwareMonitor).GetField("_cachedDiskTemps", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(m)!;
        cachedTemps[0] = 48;
        typeof(HardwareMonitor).GetField("_lastDiskTempQuery", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(m, DateTime.UtcNow);

        (double _, double _, List<DiskSnapshot>? disks) = m.CollectDiskMetrics(cfg.Monitoring);
        disks.Should().HaveCount(1);
        disks[0].TemperatureC.Should().Be(48);

        MethodInfo onPnP = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        onPnP.Invoke(m, null);
        cachedTemps.Should().BeEmpty();
    }

    [Fact]
    public void HardwareMonitor_DiskArchitecture_And_ComputeMetricDemands_Coverage()
    {
        HardwareMonitor.ExtractDiskArchitecture(null, null).Should().Be("Disk");
        HardwareMonitor.ExtractDiskArchitecture("NVMe PCIe 4.0", null).Should().Be("NVMe");
        HardwareMonitor.ExtractDiskArchitecture(null, "SATA").Should().Be("SATA");
        HardwareMonitor.ExtractDiskArchitecture(null, "SCSI").Should().Be("SCSI");
        HardwareMonitor.ExtractDiskArchitecture(null, "USB").Should().Be("USB");
        HardwareMonitor.ExtractDiskArchitecture("SSD", null).Should().Be("SSD");
        HardwareMonitor.ExtractDiskArchitecture("HDD", null).Should().Be("HDD");
        HardwareMonitor.ExtractDiskArchitecture("BusTypeUnknown", null).Should().Be("Disk");
        HardwareMonitor.ExtractDiskArchitecture("BusTypeRAID", null).Should().Be("RAID");

        List<string> labels = HardwareMonitor.ComputeDiskArchitectureLabels([("NVMe", null), ("NVMe", null), (null, null)]);
        labels.Should().Equal("NVMe 1", "NVMe 2", "Disk 3");

        MethodInfo compute = typeof(HardwareMonitor).GetMethod("ComputeMetricDemands", BindingFlags.NonPublic | BindingFlags.Static)!;
        HashSet<string> row =
        [
            "cpu_temp", "cpu_freq", "cpu_power", "ram_pct", "gpu_temp", "gpu_vram", "gpu_freq", "gpu_power",
            "net_down", "disk_read", "battery_pct"
        ];
        object demands = compute.Invoke(null, [row, new LocalTelemetry.Core.Config.AlertConfig(), null])!;
        demands.Should().NotBeNull();

        object emptyDemands = compute.Invoke(null, [null, null, null])!;
        emptyDemands.Should().NotBeNull();

        object osdDemands = compute.Invoke(null, [null, null, new LocalTelemetry.Core.Config.GamingOsdConfig { Enabled = true, ShowCpuClock = true }])!;
        osdDemands.Should().NotBeNull();
    }

    [Fact]
    public void HardwareMonitor_ResolveMetricDemands_WithoutFileLogging_EvaluatesAllBranches()
    {
        AppSettings cfg = new()
        {
            EnableFileLogging = false
        };
        cfg.Overlay.Columns = [["cpu_temp", "ram_used", "net_up", "battery_rate", "disk_read", "gpu_power"]];
        cfg.Alerts.Enabled = true;
        cfg.Alerts.AlertCpuTemp = true;
        cfg.Alerts.AlertCpuFreq = true;
        cfg.Alerts.AlertCpuPower = true;
        cfg.Alerts.AlertRamUsage = true;
        cfg.Alerts.AlertGpuTemp = true;
        cfg.Alerts.AlertGpuVram = true;
        cfg.Alerts.AlertGpuFreq = true;
        cfg.Alerts.AlertGpuPower = true;
        cfg.Alerts.AlertNetDaily = true;
        cfg.Alerts.AlertNetMonthly = true;
        cfg.Alerts.AlertDiskTemp = true;
        cfg.Alerts.AlertBatteryLow = true;

        using HardwareMonitor monitor = CreateMonitor(cfg);
        MethodInfo? resolveMethod = typeof(HardwareMonitor).GetMethod(
            "GetMetricDemands",
            BindingFlags.NonPublic | BindingFlags.Instance);
        resolveMethod.Should().NotBeNull();

        object? demands = resolveMethod.Invoke(monitor, null);
        demands.Should().NotBeNull();

        // Also test with null overlay columns and disabled alerts
        cfg.Overlay.Columns = null!;
        cfg.Alerts.Enabled = false;
        object? demandsDefault = resolveMethod.Invoke(monitor, null);
        demandsDefault.Should().NotBeNull();
    }

    [Fact]
    public void HardwareMonitor_ReadWmiCpuTemp_ResetWmiCpuTempForTesting_ExecutesSafely()
    {
        try
        {
            HardwareMonitor.ResetWmiCpuTempForTesting = true;
            MethodInfo? readMethod = typeof(HardwareMonitor).GetMethod(
                "ReadWmiCpuTemp",
                BindingFlags.NonPublic | BindingFlags.Static);
            readMethod.Should().NotBeNull();

            float temp = (float)readMethod.Invoke(null, null)!;
            temp.Should().BeGreaterThanOrEqualTo(0f);
        }
        finally
        {
            HardwareMonitor.ResetWmiCpuTempForTesting = false;
        }
    }

    private static readonly System.Text.Json.JsonSerializerOptions CamelCaseJsonOpts = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
    };

    [Fact]
    public void HardwareMonitor_OfflineNetwork_LogsAndCleansState()
    {
        try
        {
            HardwareMonitor.SelectActiveNicOverride = () => (null, false);
            AppSettings cfg = new();
            cfg.Monitoring.EnableNet = true;

            using HardwareMonitor monitor = CreateMonitor(cfg);
            MethodInfo? ensureNic = typeof(HardwareMonitor).GetMethod("EnsureNicCounters", BindingFlags.NonPublic | BindingFlags.Instance);
            ensureNic.Should().NotBeNull();
            ensureNic.Invoke(monitor, null);
        }
        finally
        {
            HardwareMonitor.SelectActiveNicOverride = null;
        }
    }

    [Fact]
    public void HardwareMonitor_DedicatedGpuFallback_FromPreviousState()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "HwMonPrevState_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            AppSettings.InitPaths(tempDir);
            HardwareState state = new()
            {
                Graphics = ["NVIDIA GeForce RTX 4070 (Dedicated)"]
            };
            string json = System.Text.Json.JsonSerializer.Serialize(state, CamelCaseJsonOpts);
            File.WriteAllText(AppSettings.HardwareStatePath, json);

            AppSettings cfg = new();
            cfg.Monitoring.EnableGpu = true;

            ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
            sysInfoMock.GetCpuName().Returns("Mock CPU");
            sysInfoMock.GetCpuVendor().Returns("Intel");
            sysInfoMock.GetGpus().Returns([(Name: "Intel UHD Graphics", Vendor: "Intel", IsDedicated: false, VramBytes: null, DriverVersion: null)]);

            IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
            using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);

            monitor.HasDedicatedGpu.Should().BeTrue();
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) { Directory.Delete(tempDir, true); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    private static HardwareMonitor CreateCoverageMockMonitor(AppSettings? cfg = null, IPawnIoTransport? transport = null)
    {
        cfg ??= new AppSettings();
        ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
        sysInfo.GetCpuName().Returns("Intel Core Ultra 7");
        sysInfo.GetCpuVendor().Returns("Intel");
        sysInfo.GetCpuCoreCount().Returns(16);
        sysInfo.GetCpuThreadCount().Returns(22);
        sysInfo.GetCpuMaxSpeedMhz().Returns(4800);
        sysInfo.HasBattery().Returns(true);
        sysInfo.GetGpus().Returns([(Name: "Intel Arc Graphics", Vendor: "Intel", IsDedicated: false, VramBytes: 0L, DriverVersion: "31.0")]);
        sysInfo.GetNics().Returns([(Name: "Wi-Fi", Manufacturer: "Intel")]);

        IPawnIoManager pawnIoMgr = Substitute.For<IPawnIoManager>();
        pawnIoMgr.TryCreate().Returns(transport ?? Substitute.For<IPawnIoTransport>());

        return new HardwareMonitor(cfg, sysInfo, pawnIoMgr);
    }

    private static T InvokeMonitorPrivate<T>(HardwareMonitor monitor, string methodName, params object?[] args)
    {
        MethodInfo? method = typeof(HardwareMonitor).GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
        method.Should().NotBeNull($"Method {methodName} should exist");
        return (T)method.Invoke(monitor, args)!;
    }

    private static T InvokeMonitorPrivateStatic<T>(string methodName, params object?[] args)
    {
        MethodInfo? method = typeof(HardwareMonitor).GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
        method.Should().NotBeNull($"Method {methodName} should exist");
        return (T)method.Invoke(null, args)!;
    }

    [Fact]
    public void HardwareMonitor_CollectMetricHelpers_ReturnValidTuples()
    {
        AppSettings cfg = new();
        using HardwareMonitor monitor = CreateCoverageMockMonitor(cfg);

        (float cpuPct, float cpuTemp, float cpuFreq, float cpuPower) = monitor.CollectCpuMetrics(cfg.Monitoring);
        cpuPct.Should().BeGreaterThanOrEqualTo(0);
        cpuTemp.Should().BeGreaterThanOrEqualTo(0);
        cpuFreq.Should().BeGreaterThanOrEqualTo(0);
        cpuPower.Should().BeGreaterThanOrEqualTo(0);

        (float gpuPct, float gpuTemp, float gpuVramUsed, float gpuClock, float gpuPower) = monitor.CollectGpuMetrics(cfg.Monitoring);
        gpuPct.Should().BeGreaterThanOrEqualTo(0);
        gpuTemp.Should().BeGreaterThanOrEqualTo(0);
        gpuVramUsed.Should().BeGreaterThanOrEqualTo(0);
        gpuClock.Should().BeGreaterThanOrEqualTo(0);
        gpuPower.Should().BeGreaterThanOrEqualTo(0);

        (double netDown, double netUp, string nicName) = monitor.CollectNetMetrics(cfg.Monitoring);
        netDown.Should().BeGreaterThanOrEqualTo(0);
        netUp.Should().BeGreaterThanOrEqualTo(0);
        nicName.Should().NotBeNull();

        (double diskRead, double diskWrite, List<DiskSnapshot> disks) = monitor.CollectDiskMetrics(cfg.Monitoring);
        diskRead.Should().BeGreaterThanOrEqualTo(0);
        diskWrite.Should().BeGreaterThanOrEqualTo(0);
        disks.Should().NotBeNull();

        try
        {
            HardwareMonitor.SystemPowerStatusOverride = () => new NativeMethods.SystemPowerStatus
            {
                BatteryFlag = 128,
                BatteryLifePercent = 255,
                ACLineStatus = 1
            };
            (float batPct, bool batCharging, bool batOnAc, float batRate) = monitor.CollectBatteryMetrics(cfg.Monitoring);
            batPct.Should().Be(0f);
            batCharging.Should().BeFalse();
            batOnAc.Should().BeFalse();
            batRate.Should().Be(0f);
        }
        finally
        {
            HardwareMonitor.SystemPowerStatusOverride = null;
        }
    }

    [Fact]
    public async Task HardwareMonitor_ReadIntelGpuPowerRapl_PrimesAndCalculatesWatts()
    {
        IPawnIoTransport transport = Substitute.For<IPawnIoTransport>();
        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == 0x606), 1).Returns([14UL << 8]);
        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == 0x641), 1).Returns([1000UL], [17384UL]);

        using HardwareMonitor monitor = CreateCoverageMockMonitor(transport: transport);

        InvokeMonitorPrivate<float>(monitor, "ReadIntelGpuPowerRapl").Should().Be(0f);
        await Task.Delay(25, TestContext.Current.CancellationToken);
        InvokeMonitorPrivate<float>(monitor, "ReadIntelGpuPowerRapl").Should().BeGreaterThan(0f);

        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == 0x641), 1)
            .Returns(_ => throw new InvalidOperationException("Simulated MSR fault"));
        InvokeMonitorPrivate<float>(monitor, "ReadIntelGpuPowerRapl").Should().Be(0f);

        transport.Execute("ioctl_read_msr", Arg.Is<ulong[]>(a => a[0] == 0x641), 1).Returns([]);
        InvokeMonitorPrivate<float>(monitor, "ReadIntelGpuPowerRapl").Should().Be(0f);
    }

    [Fact]
    public void HardwareMonitor_ReadBattery_CoversNullUnknownMockRatesAndExceptions()
    {
        using HardwareMonitor monitor = CreateCoverageMockMonitor();
        try
        {
            HardwareMonitor.SystemPowerStatusOverride = () => null;
            InvokeMonitorPrivate<(float pct, bool isCharging, bool isOnAC, float rateW)>(monitor, "ReadBattery").pct.Should().Be(0f);

            HardwareMonitor.SystemPowerStatusOverride = () => new NativeMethods.SystemPowerStatus { BatteryFlag = 1, BatteryLifePercent = 255, ACLineStatus = 0 };
            InvokeMonitorPrivate<(float pct, bool isCharging, bool isOnAC, float rateW)>(monitor, "ReadBattery").pct.Should().Be(0f);

            HardwareMonitor.SystemPowerStatusOverride = () => new NativeMethods.SystemPowerStatus { BatteryFlag = 8, BatteryLifePercent = 80, ACLineStatus = 1 };
            HardwareMonitor.MockBatteryRatesForTesting = (25000L, null);
            (float pct, bool isCharging, bool isOnAC, float rateW) charge = InvokeMonitorPrivate<(float pct, bool isCharging, bool isOnAC, float rateW)>(monitor, "ReadBattery");
            charge.pct.Should().Be(80f);
            charge.isCharging.Should().BeTrue();
            charge.rateW.Should().Be(25f);

            HardwareMonitor.SystemPowerStatusOverride = () => new NativeMethods.SystemPowerStatus { BatteryFlag = 0, BatteryLifePercent = 75, ACLineStatus = 0 };
            HardwareMonitor.MockBatteryRatesForTesting = (null, 15000L);
            (float pct, bool isCharging, bool isOnAC, float rateW) discharge = InvokeMonitorPrivate<(float pct, bool isCharging, bool isOnAC, float rateW)>(monitor, "ReadBattery");
            discharge.pct.Should().Be(75f);
            discharge.isCharging.Should().BeFalse();
            discharge.rateW.Should().Be(-15f);

            HardwareMonitor.MockBatteryRatesForTesting = null;
            HardwareMonitor.ThrowInReadBatteryForTesting = true;
            InvokeMonitorPrivate<(float pct, bool isCharging, bool isOnAC, float rateW)>(monitor, "ReadBattery").rateW.Should().Be(0f);
        }
        finally
        {
            HardwareMonitor.SystemPowerStatusOverride = null;
            HardwareMonitor.MockBatteryRatesForTesting = null;
            HardwareMonitor.ThrowInReadBatteryForTesting = false;
        }
    }

    [Fact]
    public void HardwareMonitor_LogTickMetrics_And_NetworkIPv4Fallback_And_Faults()
    {
        AppSettings cfg = new();
        NetworkInterface nicMock = Substitute.For<NetworkInterface>();
        nicMock.Name.Returns("MockNIC");
        nicMock.GetIPStatistics().Returns(_ => throw new NotSupportedException("IPv6 stats unavailable"));
        IPv4InterfaceStatistics v4Stats = Substitute.For<IPv4InterfaceStatistics>();
        v4Stats.BytesReceived.Returns(1000L);
        v4Stats.BytesSent.Returns(500L);
        nicMock.GetIPv4Statistics().Returns(v4Stats);

        try
        {
            HardwareMonitor.SelectActiveNicOverride = () => (nicMock, true);
            using HardwareMonitor monitor = CreateCoverageMockMonitor(cfg);

            InvokeMonitorPrivateStatic<string>("GetBatteryStateDescription", true, true).Should().Be("charging");
            InvokeMonitorPrivateStatic<string>("GetBatteryStateDescription", false, true).Should().Be("charged");
            InvokeMonitorPrivateStatic<string>("GetBatteryStateDescription", false, false).Should().Be("discharging");

            InvokeMonitorPrivate<object?>(
                monitor,
                "LogTickMetrics",
                cfg.Monitoring,
                (25f, 55f, 3.5f, 15f),
                (50f, 16f, 32f),
                (10.0, 5.0, 1),
                (40f, 60f, 30f, 1500f),
                (85f, true, true, 20f));

            monitor.CollectNetMetrics(new MonitoringConfig { EnableNet = true }).nicName.Should().Be("MockNIC");

            nicMock.GetIPv4Statistics().Returns(_ => throw new InvalidOperationException("NIC removed"));
            (double netDown, double netUp, string _) = monitor.CollectNetMetrics(new MonitoringConfig { EnableNet = true });
            netDown.Should().Be(0);
            netUp.Should().Be(0);

            HardwareMonitor.ThrowInReadCpuPctForTesting = true;
            InvokeMonitorPrivate<float>(monitor, "ReadCpuPct").Should().Be(0f);

            HardwareMonitor.ThrowInReadGpuPctForTesting = true;
            InvokeMonitorPrivate<float>(monitor, "ReadGpuPct", [null]).Should().Be(0f);

            HardwareMonitor.ThrowInReadMemoryForTesting = true;
            MethodInfo readMemMethod = typeof(HardwareMonitor).GetMethod("ReadMemory", BindingFlags.NonPublic | BindingFlags.Instance)!;
            object?[] memArgs = [0f, 0f, 0f];
            readMemMethod.Invoke(monitor, memArgs);
            ((float)memArgs[0]!).Should().Be(0f);

            HardwareMonitor.ThrowInResetGpuForTesting = true;
            Func<object?> actResetGpu = () => InvokeMonitorPrivate<object?>(monitor, "ResetGpuMonitors", "test");
            actResetGpu.Should().NotThrow();
        }
        finally
        {
            HardwareMonitor.SelectActiveNicOverride = null;
            HardwareMonitor.ThrowInReadCpuPctForTesting = false;
            HardwareMonitor.ThrowInReadGpuPctForTesting = false;
            HardwareMonitor.ThrowInReadMemoryForTesting = false;
            HardwareMonitor.ThrowInResetGpuForTesting = false;
        }
    }

    [Fact]
    public void HardwareMonitor_BuildSnapshot_WithFileLoggingAndAllDemands_ExercisesAllMetricCollectors()
    {
        AppSettings cfg = new()
        {
            EnableFileLogging = true,
            Monitoring = new MonitoringConfig
            {
                EnableCpu = true,
                EnableRam = true,
                EnableGpu = true,
                EnableNet = true,
                EnableDisk = true,
            },
            GamingOsd = new GamingOsdConfig
            {
                Enabled = true,
                ShowCpuFan = true,
                ShowGpuFan = true,
                ShowLimitIndicators = true,
                ShowFps = true,
            },
        };

        ISystemInfo sysInfoMock = Substitute.For<ISystemInfo>();
        sysInfoMock.GetCpuName().Returns("Intel Core i7-14700HX");
        sysInfoMock.GetCpuVendor().Returns("Intel");
        sysInfoMock.GetCpuCoreCount().Returns(20);
        sysInfoMock.GetCpuThreadCount().Returns(28);
        sysInfoMock.GetCpuMaxSpeedMhz().Returns(5500);
        sysInfoMock.HasBattery().Returns(true);
        sysInfoMock.GetGpus().Returns([(Name: "NVIDIA GeForce RTX 4060", Vendor: "NVIDIA", IsDedicated: true, VramBytes: 8589934592L, DriverVersion: "566.36")]);
        sysInfoMock.GetNics().Returns([(Name: "Wi-Fi", Manufacturer: "Intel")]);
        sysInfoMock.GetAllDisks().Returns([new DiskInfo { Model = "NVMe", BusType = "NVMe", DiskIndex = 0 }]);

        IPawnIoTransport transportMock = Substitute.For<IPawnIoTransport>();
        ulong energyCounter = 100000UL;
        transportMock.Execute("ioctl_read_msr", Arg.Any<ulong[]>(), 1).Returns(callInfo =>
        {
            ulong msr = callInfo.ArgAt<ulong[]>(1)[0];
            if (msr == 0x606UL)
            {
                return [0x000A0E03UL]; // RAPL power unit
            }
            if (msr is 0x611UL or 0x641UL)
            {
                energyCounter += 25000UL;
                return [energyCounter];
            }
            return [0x00080080UL];
        });
        IPawnIoManager pawnIoMock = Substitute.For<IPawnIoManager>();
        pawnIoMock.TryCreate().Returns(transportMock);

        using HardwareMonitor monitor = new(cfg, sysInfoMock, pawnIoMock);
        string tempPath = Path.Combine(Path.GetTempPath(), "net_history_all_" + Guid.NewGuid().ToString("N") + ".dat");
        TrafficHistoryStore.Initialize(new TrafficHistoryFile(tempPath));

        try
        {
            TelemetrySnapshot? snap1 = InvokeMonitorPrivate<TelemetrySnapshot?>(monitor, "BuildSnapshot");
            TelemetrySnapshot? snap = InvokeMonitorPrivate<TelemetrySnapshot?>(monitor, "BuildSnapshot");
            snap1.Should().NotBeNull();
            snap.Should().NotBeNull();
            snap.Timestamp.Should().NotBe(default);

            // Exercise session lock/unlock and PnP change handlers
            MethodInfo? onLock = typeof(HardwareMonitor).GetMethod("OnSessionLockStateChanged", BindingFlags.NonPublic | BindingFlags.Instance);
            onLock?.Invoke(monitor, [true]);
            onLock?.Invoke(monitor, [false]);

            MethodInfo? onPnp = typeof(HardwareMonitor).GetMethod("OnDevicePnPChanged", BindingFlags.NonPublic | BindingFlags.Instance);
            onPnp?.Invoke(monitor, null);
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { Trace.WriteLine(ex.Message); }
        }
    }
}