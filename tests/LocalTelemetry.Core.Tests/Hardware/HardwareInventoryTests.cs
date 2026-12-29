using System.Reflection;
using AwesomeAssertions;
using LocalTelemetry.Core.Hardware;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public sealed class HardwareInventoryTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _stateFilePath;

    public HardwareInventoryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "HwInventoryTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _stateFilePath = Path.Combine(_tempDir, "hardware_state.json");
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) { Directory.Delete(_tempDir, true); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
    }

    private static ISystemInfo CreateMockSysInfo(
        string cpu = "Intel Core i7-10750H",
        string gpu = "NVIDIA GeForce RTX 2060",
        int diskCount = 2)
    {
        ISystemInfo mock = Substitute.For<ISystemInfo>();
        mock.GetSystemModel().Returns("GL65 Leopard 10SEK");
        mock.GetOsDisplayVersion().Returns("Windows 11 Home 25H2 (build 26200)");
        mock.GetSystemTypeLabel().Returns("Laptop");
        mock.GetMotherboardManufacturer().Returns("Micro-Star International Co., Ltd.");
        mock.GetMotherboardProductName().Returns("MS-16U7");
        mock.GetMotherboardVersion().Returns("REV:1.0");
        mock.GetBiosVersion().Returns("E16U7IMS.10C");
        mock.GetBiosIsUefi().Returns(true);

        mock.GetCpuName().Returns(cpu);
        mock.GetCpuCoreCount().Returns(6);
        mock.GetCpuThreadCount().Returns(12);
        mock.GetCpuBaseSpeedMhz().Returns(2592);
        mock.GetCpuMaxSpeedMhz().Returns(5000);
        mock.GetCpuSocket().Returns("BGA1440");

        mock.GetGpus().Returns([(Name: gpu, Vendor: "NVIDIA", IsDedicated: true, VramBytes: 6442450944, DriverVersion: "550.00")]);

        List<DiskInfo> disks = [];
        if (diskCount >= 1)
        {
            disks.Add(new DiskInfo
            {
                DiskIndex = 0,
                Model = "ST1000LM048-2E7172",
                DisplayType = "SATA HDD",
                BusType = "SATA",
                MediaType = "HDD",
                SizeBytes = 1000204886016, // 1 TB
                IsBootDrive = false
            });
        }
        if (diskCount >= 2)
        {
            disks.Add(new DiskInfo
            {
                DiskIndex = 1,
                Model = "WDC PC SN530 SDBPNPZ-256G-1032",
                DisplayType = "NVMe SSD",
                BusType = "NVMe",
                MediaType = "SSD",
                SizeBytes = 256060514304, // 256 GB
                IsBootDrive = true
            });
        }
        mock.GetAllDisks().Returns(disks);

        mock.GetInstalledRamGb().Returns(16.0);
        mock.GetRamType().Returns("DDR4");
        mock.GetRamSpeed().Returns("2933");
        mock.GetRamModuleCount().Returns(2);

        mock.HasBattery().Returns(true);
        mock.GetBatteryManufacturer().Returns("MSI");
        mock.GetBatteryDeviceName().Returns("BTY-M6J");
        mock.GetBatteryDesignCapacity().Returns("51000 mWh");
        mock.GetBatteryFullChargedCapacity().Returns("48500 mWh");

        return mock;
    }

    [Fact]
    public void LogHardwareConfiguration_FirstRun_CreatesStateFileAndUses1BasedDrives()
    {
        ISystemInfo sysInfo = CreateMockSysInfo();

        HardwareState state = HardwareInventory.LogHardwareConfiguration(sysInfo, _stateFilePath);

        state.Should().NotBeNull();
        File.Exists(_stateFilePath).Should().BeTrue();
        state.Fingerprint.Should().NotBeNullOrEmpty();
        state.SystemModel.Should().Contain("GL65 Leopard 10SEK");
        state.Processor.Should().Contain("Intel Core i7-10750H");
        state.Graphics.Should().ContainSingle().Which.Should().Contain("NVIDIA GeForce RTX 2060");
        state.Memory.Should().Contain("16.0 GB");
        state.Memory.Should().Contain("DDR4");
        state.Battery.Should().Contain("MSI BTY-M6J");

        // Verify 1-based drive numbering in storage list
        state.Storage.Should().HaveCount(2);
        state.Storage[0].Should().StartWith("Drive 1 - ");
        state.Storage[1].Should().StartWith("Drive 2 - ");
        state.Storage[1].Should().Contain("Boot Drive");
    }

    [Fact]
    public void LogHardwareConfiguration_SubsequentRun_UnchangedHardware_KeepsSameFingerprint()
    {
        ISystemInfo sysInfo = CreateMockSysInfo();

        // First run
        HardwareState state1 = HardwareInventory.LogHardwareConfiguration(sysInfo, _stateFilePath);
        DateTime firstDetected = state1.LastDetectedUtc;

        // Second run with identical hardware
        HardwareState state2 = HardwareInventory.LogHardwareConfiguration(sysInfo, _stateFilePath);

        state2.Fingerprint.Should().Be(state1.Fingerprint);
        state2.LastDetectedUtc.Should().BeOnOrAfter(firstDetected);
    }

    [Fact]
    public void LogHardwareConfiguration_HardwareChanged_GeneratesNewFingerprintAndUpdatesState()
    {
        ISystemInfo sysInfoInitial = CreateMockSysInfo(cpu: "Intel Core i7-10750H");
        HardwareState state1 = HardwareInventory.LogHardwareConfiguration(sysInfoInitial, _stateFilePath);

        // Simulate hardware upgrade (e.g. replaced CPU)
        ISystemInfo sysInfoUpgraded = CreateMockSysInfo(cpu: "Intel Core i9-10900K");
        HardwareState state2 = HardwareInventory.LogHardwareConfiguration(sysInfoUpgraded, _stateFilePath);

        state2.Fingerprint.Should().NotBe(state1.Fingerprint);
        state2.Processor.Should().Contain("Intel Core i9-10900K");
    }

    [Fact]
    public void LogHardwareConfiguration_DiscreteGpuAsleep_PreservesDiscreteGpuFromPreviousState()
    {
        // First run: laptop with both Intel integrated and NVIDIA dedicated GPUs detected
        ISystemInfo sysInfo1 = CreateMockSysInfo();
        sysInfo1.GetGpus().Returns([
            (Name: "Intel(R) UHD Graphics", Vendor: "Intel", IsDedicated: false, VramBytes: null, DriverVersion: "32.0.101.7088"),
            (Name: "NVIDIA GeForce RTX 2060", Vendor: "NVIDIA", IsDedicated: true, VramBytes: 6442450944, DriverVersion: "550.00")
        ]);
        HardwareState state1 = HardwareInventory.LogHardwareConfiguration(sysInfo1, _stateFilePath);
        state1.Graphics.Should().HaveCount(2);

        // Second run: NVIDIA dGPU enters D3cold sleep, only Intel UHD returned by active enumeration
        ISystemInfo sysInfo2 = CreateMockSysInfo();
        sysInfo2.GetGpus().Returns([
            (Name: "Intel(R) UHD Graphics", Vendor: "Intel", IsDedicated: false, VramBytes: null, DriverVersion: "32.0.101.7088")
        ]);
        HardwareState state2 = HardwareInventory.LogHardwareConfiguration(sysInfo2, _stateFilePath);

        // Fingerprint must stay identical and dedicated GPU must be preserved
        state2.Fingerprint.Should().Be(state1.Fingerprint);
        state2.Graphics.Should().HaveCount(2);
        state2.Graphics.Should().Contain(g => g.Contains("NVIDIA GeForce RTX 2060") && g.Contains("Dedicated"));
    }

    [Fact]
    public void LogHardwareConfiguration_BatteryFullChargedCapacityChanged_KeepsSameFingerprint()
    {
        ISystemInfo sysInfo1 = CreateMockSysInfo();
        sysInfo1.GetBatteryFullChargedCapacity().Returns("48500 mWh");
        HardwareState state1 = HardwareInventory.LogHardwareConfiguration(sysInfo1, _stateFilePath);

        // Simulate battery wear recalibration (+50 mWh shift in full charge capacity)
        ISystemInfo sysInfo2 = CreateMockSysInfo();
        sysInfo2.GetBatteryFullChargedCapacity().Returns("48550 mWh");
        HardwareState state2 = HardwareInventory.LogHardwareConfiguration(sysInfo2, _stateFilePath);

        state2.Fingerprint.Should().Be(state1.Fingerprint);
        state2.Battery.Should().Contain("full charge 48550 mWh");
    }

    [Fact]
    public void LogHardwareConfiguration_NullOrEmptyPath_DoesNotThrow()
    {
        ISystemInfo sysInfo = CreateMockSysInfo();

        Func<HardwareState> act = () => HardwareInventory.LogHardwareConfiguration(sysInfo, stateFilePath: string.Empty);

        act.Should().NotThrow();
    }

    [Fact]
    public void LogHardwareConfiguration_DesktopWithoutBattery_SetsNoneBatteryLine()
    {
        ISystemInfo sysInfo = CreateMockSysInfo();
        sysInfo.HasBattery().Returns(false);
        HardwareState state = HardwareInventory.LogHardwareConfiguration(sysInfo, _stateFilePath);
        state.Battery.Should().Be("None (AC Mains / Desktop)");
    }

    [Fact]
    public void LogHardwareConfiguration_CorruptStateFile_RecoversGracefully()
    {
        File.WriteAllText(_stateFilePath, "{ invalid json content");
        ISystemInfo sysInfo = CreateMockSysInfo();
        Func<HardwareState> act = () => HardwareInventory.LogHardwareConfiguration(sysInfo, _stateFilePath);
        act.Should().NotThrow();
    }

    [Fact]
    public void LogHardwareConfiguration_SaveStateError_CatchesException()
    {
        ISystemInfo sysInfo = CreateMockSysInfo();
        string invalidPath = "Z:\\NonExistent_Invalid_Dir_123\\state.json";
        Func<HardwareState> act = () => HardwareInventory.LogHardwareConfiguration(sysInfo, invalidPath);
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareInventory_LogChangedHardware_LogsAllDifferentFields()
    {
        HardwareState prev = new()
        {
            SystemModel = "Model A",
            OsVersion = "Win 10",
            FormFactor = "Desktop",
            Motherboard = "Mobo A",
            Processor = "CPU A",
            Graphics = ["GPU A"],
            Storage = ["Disk A"],
            Memory = "16 GB",
            Battery = "Battery A"
        };
        HardwareState curr = new()
        {
            SystemModel = "Model B",
            OsVersion = "Win 11",
            FormFactor = "Laptop",
            Motherboard = "Mobo B",
            Processor = "CPU B",
            Graphics = ["GPU B1", "GPU B2"],
            Storage = ["Disk B1", "Disk B2"],
            Memory = "32 GB",
            Battery = "Battery B"
        };

        MethodInfo? method = typeof(HardwareInventory).GetMethod(
            "LogHardwareDelta",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        method.Should().NotBeNull();

        Func<object?> act = () => method.Invoke(null, [prev, curr, "NVMe", 2]);
        act.Should().NotThrow();
    }

    [Fact]
    public void SaveCachedGpuDetailsIfMissing_PersistsAndPreservesTdpW()
    {
        string path = Path.Combine(Path.GetTempPath(), $"lt_hw_gpu_{Guid.NewGuid():N}.json");
        try
        {
            ISystemInfo sysInfo = Substitute.For<ISystemInfo>();
            sysInfo.GetCpuName().Returns("Intel Core i7-14700HX");
            sysInfo.GetCpuVendor().Returns("Intel");
            sysInfo.GetCpuCoreCount().Returns(20);
            sysInfo.GetCpuThreadCount().Returns(28);
            sysInfo.GetGpus().Returns([("RTX 5060", "NVIDIA", true, 8L * 1024 * 1024 * 1024, "32.0.15.7640")]);
            sysInfo.GetNics().Returns([("Ethernet", "Realtek")]);
            sysInfo.GetAllDisks().Returns([]);
            sysInfo.GetRamModules().Returns([]);

            HardwareState state = HardwareInventory.LogHardwareConfiguration(sysInfo, path);
            state.CpuVendor.Should().Be("Intel");
            state.Nics.Should().Contain("Ethernet");
            state.GpuDetails.Should().ContainSingle(g => g.Name == "RTX 5060" && g.Driver == "32.0.15.7640");

            HardwareInventory.SaveCachedGpuDetailsIfMissing(path, [
                new CachedGpuSpec("RTX 5060", "NVIDIA", true, "8.0", "32.0.15.7640", "100 W (115 W Max)")
            ]);

            HardwareState? reloaded = HardwareInventory.ReadPreviousState(path);
            reloaded.Should().NotBeNull();
            reloaded.GpuDetails.Should().ContainSingle(g => g.TdpW == "100 W (115 W Max)");

            // Cover SaveCachedPowerLimitsIfMissing & LoadCachedPowerLimits
            HardwareInventory.SaveCachedPowerLimitsIfMissing(string.Empty, 65, 115, 100f, 115f);
            HardwareInventory.SaveCachedPowerLimitsIfMissing(path + ".missing", 65, 115, 100f, 115f);
            HardwareInventory.SaveCachedPowerLimitsIfMissing(path, 65, 115, 100f, 115f);
            (int? cpuTdp, int? cpuPl2, float? gpuTdp, float? gpuMax) = HardwareInventory.LoadCachedPowerLimits(path);
            cpuTdp.Should().Be(65);
            cpuPl2.Should().Be(115);
            gpuTdp.Should().Be(100f);
            gpuMax.Should().Be(115f);

            // Empty battery fields + empty motherboard/processor/memory lines
            sysInfo.HasBattery().Returns(true);
            sysInfo.GetBatteryManufacturer().Returns(string.Empty);
            sysInfo.GetBatteryDeviceName().Returns(string.Empty);
            sysInfo.GetBatteryDesignCapacity().Returns(string.Empty);
            sysInfo.GetBatteryFullChargedCapacity().Returns(string.Empty);
            sysInfo.GetBatteryCycleCount().Returns(0);
            sysInfo.GetBatteryHealthPct().Returns(0);
            HardwareState batState = HardwareInventory.LogHardwareConfiguration(sysInfo, path);
            batState.Battery.Should().Be("Standard Battery");
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}