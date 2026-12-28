using System.Runtime.Versioning;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Provides deterministic sample hardware inventory, probe status, and telemetry waveforms
/// for <c>--demo</c> mode, UI previews, and hardware-independent tests.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DemoTelemetryProvider
{
    /// <summary>Shared deterministic <see cref="ISystemInfo"/> implementation for demo mode.</summary>
    public static ISystemInfo SystemInfo { get; } = new DemoSystemInfo();

    /// <summary>Builds a deterministic <see cref="TelemetryProbeSnapshot"/> with all primary probes active.</summary>
    public static TelemetryProbeSnapshot CreateSampleProbeSnapshot()
    {
        return new(
        IsElevated: true,
        PawnIoInstalled: true,
        PawnIoConnected: true,
        NvmlActive: true,
        AdlActive: true,
        IgclActive: false,
        WddmActive: true,
        IntelPowerGadgetActive: false,
        SrumAvailable: true);
    }

    /// <summary>Generates a deterministic <see cref="TelemetrySnapshot"/> for the specified tick index.</summary>
    public static TelemetrySnapshot CreateSampleSnapshot(int tickIndex)
    {
        double phase = tickIndex * 0.35;
        float cpuPct = (float)(34.0 + 18.0 * Math.Sin(phase));
        float gpuPct = (float)(52.0 + 22.0 * Math.Cos(phase * 0.8));
        float ramPct = (float)(46.0 + 4.0 * Math.Sin(phase * 0.25));
        float diskRead = (float)Math.Max(0.2, 42.0 + 30.0 * Math.Sin(phase * 1.1));
        float diskWrite = (float)Math.Max(0.1, 18.0 + 14.0 * Math.Cos(phase * 0.9));

        return new TelemetrySnapshot
        {
            CpuUsagePct = cpuPct,
            CpuTempPackageC = 58f + (cpuPct - 34f) * 0.35f,
            CpuFreqGhz = 4.35f + (float)(0.45 * Math.Sin(phase * 0.7)),
            CpuPackagePowerW = 28f + cpuPct * 0.45f,
            RamUsagePct = ramPct,
            RamUsedGb = 32.0f * (ramPct / 100f),
            GpuUsagePct = gpuPct,
            GpuTempC = 64f + (gpuPct - 52f) * 0.25f,
            GpuVramUsedMb = 4120f + (float)(280.0 * Math.Sin(phase * 0.4)),
            GpuFreqMHz = 1980f + (float)(180.0 * Math.Cos(phase * 0.6)),
            GpuPowerW = 55f + gpuPct * 0.75f,
            NetDownBps = 2_450_000 + 950_000 * Math.Sin(phase * 0.9),
            NetUpBps = 420_000 + 180_000 * Math.Cos(phase * 0.6),
            NetInterfaceName = "Intel(R) Wi-Fi 6E AX210",
            NetTotalBytes = 1_480_000_000L + tickIndex * 2_870_000L,
            PrimaryDiskType = "NVMe",
            DiskReadMbps = diskRead,
            DiskWriteMbps = diskWrite,
            Disks =
            [
                new DiskSnapshot
                {
                    Id = "disk0",
                    Label = "NVMe0",
                    BusType = "NVMe",
                    ReadMBps = diskRead,
                    WriteMBps = diskWrite,
                    TemperatureC = 41,
                },
            ],
            BatteryPct = 84f,
            BatteryIsCharging = false,
            IsOnACPower = true,
            BatteryChargeRateW = 0f,
            GpuProcesses =
            [
                new GpuProcessInfo(14208, "Cyberpunk2077", 3420),
                new GpuProcessInfo(9840, "obs64", 412),
            ],
            Timestamp = DateTime.UtcNow,
        };
    }

    private sealed class DemoSystemInfo : ISystemInfo
    {
        public string GetCpuSocket()
        {
            return "FP8";
        }

        public string GetCpuName()
        {
            return "AMD Ryzen 7 7840HS w/ Radeon 780M Graphics";
        }

        public string GetCpuVendor()
        {
            return "AMD";
        }

        public int GetCpuCoreCount()
        {
            return 8;
        }

        public int GetCpuThreadCount()
        {
            return 16;
        }

        public int GetCpuMaxSpeedMhz()
        {
            return 5100;
        }

        public int GetCpuBaseSpeedMhz()
        {
            return 3800;
        }

        public (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[] GetGpus()
        {
            return [
            ("NVIDIA GeForce RTX 4060 Laptop GPU", "NVIDIA", true, 8L * 1024 * 1024 * 1024, "566.36"),
            ("AMD Radeon 780M Graphics", "AMD", false, 512L * 1024 * 1024, "24.10.1"),
        ];
        }

        public long GetTotalRamBytes()
        {
            return 32L * 1024 * 1024 * 1024;
        }

        public double GetInstalledRamGb()
        {
            return 32.0;
        }

        public string GetRamManufacturer()
        {
            return "SK Hynix";
        }

        public int GetRamModuleCount()
        {
            return 2;
        }

        public string GetRamSpeed()
        {
            return "5600 MT/s";
        }

        public string GetMotherboardManufacturer()
        {
            return "LENOVO";
        }

        public string GetMotherboardProductName()
        {
            return "LNVNB161216";
        }

        public string GetMotherboardVersion()
        {
            return "SDK0T76461 WIN";
        }

        public string GetMotherboardSerial()
        {
            return "DEMO-SERIAL-0000";
        }

        public string GetBiosVersion()
        {
            return "JUCN68WW";
        }

        public bool GetBiosIsUefi()
        {
            return true;
        }

        public string GetSystemManufacturer()
        {
            return "LENOVO";
        }

        public string GetSystemProductName()
        {
            return "82RG";
        }

        public string GetSystemModel()
        {
            return "LENOVO 82RG (Demo)";
        }

        public List<Dictionary<string, object?>> GetRamModules()
        {
            return [];
        }

        public string GetRamType()
        {
            return "DDR5";
        }

        public string GetSystemTypeLabel()
        {
            return "Laptop";
        }

        public bool HasBattery()
        {
            return true;
        }

        public string GetBatteryManufacturer()
        {
            return "SMP";
        }

        public string GetBatteryDeviceName()
        {
            return "L21M4PC0";
        }

        public string GetBatteryDesignCapacity()
        {
            return "80,000 mWh";
        }

        public string GetBatteryFullChargedCapacity()
        {
            return "76,800 mWh";
        }

        public int GetBatteryCycleCount()
        {
            return 42;
        }

        public double GetBatteryHealthPct()
        {
            return 96.0;
        }

        public double GetBatteryWearLevelPct()
        {
            return 4.0;
        }

        public string GetPsuName()
        {
            return "AC Adapter";
        }

        public string GetPsuMaxCapacity()
        {
            return "230 W";
        }

        public string GetDiskModel()
        {
            return "Samsung PM9A1 NVMe 1TB";
        }

        public string GetDiskManufacturer()
        {
            return "Samsung";
        }

        public List<DiskInfo> GetAllDisks()
        {
            return [
            new DiskInfo
            {
                Model = "Samsung PM9A1 NVMe 1TB",
                Vendor = "Samsung",
                BusType = "NVMe",
                MediaType = "SSD",
                DisplayType = "NVMe SSD",
                SizeBytes = 1000L * 1024 * 1024 * 1024,
                DiskIndex = 0,
                IsBootDrive = true,
                HealthStatus = "Healthy",
                TemperatureC = 41,
                RemainingLifePercent = 98,
                TotalWrittenTb = 12.4,
                TotalReadTb = 18.7,
            },
        ];
        }

        public (string Name, string Manufacturer)[] GetNics()
        {
            return [
            ("Intel(R) Wi-Fi 6E AX210", "Intel"),
        ];
        }

        public string GetOsDisplayVersion()
        {
            return "Windows 11 Pro 24H2";
        }

        public string GetCpuColor()
        {
            return "#ED1C24";
        }

        public string GetGpuColor()
        {
            return "#76B900";
        }

        public string GetGpuVendor()
        {
            return "NVIDIA";
        }

        public string GetDiskColor()
        {
            return "#38BDF8";
        }

        public string GetRamColor()
        {
            return "#22C55E";
        }

        public string GetNicColor()
        {
            return "#06B6D4";
        }

        public string GetSystemOemColor()
        {
            return "#E2231A";
        }
    }
}