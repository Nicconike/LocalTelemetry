using System.Runtime.Versioning;

namespace LocalTelemetry.Core.Hardware;

/// <summary>Abstraction for Windows hardware, OS, and OEM vendor discovery queries.</summary>
[SupportedOSPlatform("windows")]
public interface ISystemInfo
{
    /// <summary>Gets the CPU socket designation.</summary>
    string GetCpuSocket();

    /// <summary>Gets the processor display name.</summary>
    string GetCpuName();

    /// <summary>Gets the CPU vendor identifier.</summary>
    string GetCpuVendor();

    /// <summary>Gets the physical CPU core count.</summary>
    int GetCpuCoreCount();

    /// <summary>Gets the logical CPU thread count.</summary>
    int GetCpuThreadCount();

    /// <summary>Gets the maximum CPU boost frequency in MHz.</summary>
    int GetCpuMaxSpeedMhz();

    /// <summary>Gets the base CPU clock frequency in MHz.</summary>
    int GetCpuBaseSpeedMhz();

    /// <summary>Gets all detected graphics adapters and their metadata.</summary>
    (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[] GetGpus();

    /// <summary>Gets total installed physical RAM in bytes.</summary>
    long GetTotalRamBytes();

    /// <summary>Gets installed physical RAM in gigabytes.</summary>
    double GetInstalledRamGb();

    /// <summary>Gets the memory module manufacturer.</summary>
    string GetRamManufacturer();

    /// <summary>Gets the number of populated memory DIMM slots.</summary>
    int GetRamModuleCount();

    /// <summary>Gets the configured memory speed label.</summary>
    string GetRamSpeed();

    /// <summary>Gets the motherboard manufacturer name.</summary>
    string GetMotherboardManufacturer();

    /// <summary>Gets the motherboard product name.</summary>
    string GetMotherboardProductName();

    /// <summary>Gets the motherboard hardware revision.</summary>
    string GetMotherboardVersion();

    /// <summary>Gets the motherboard serial number.</summary>
    string GetMotherboardSerial();

    /// <summary>Gets the BIOS/UEFI firmware version string.</summary>
    string GetBiosVersion();

    /// <summary>Gets whether the system booted in UEFI mode.</summary>
    bool GetBiosIsUefi();

    /// <summary>Gets the system OEM manufacturer.</summary>
    string GetSystemManufacturer();

    /// <summary>Gets the system product name.</summary>
    string GetSystemProductName();

    /// <summary>Gets the formatted system model string.</summary>
    string GetSystemModel();

    /// <summary>Gets detailed per-slot RAM module metadata.</summary>
    List<Dictionary<string, object?>> GetRamModules();

    /// <summary>Gets the memory type label (e.g., DDR4 or DDR5).</summary>
    string GetRamType();

    /// <summary>Gets the chassis form factor label (e.g., Desktop or Laptop).</summary>
    string GetSystemTypeLabel();

    /// <summary>Gets whether the system has an installed battery.</summary>
    bool HasBattery();

    /// <summary>Gets the battery manufacturer name.</summary>
    string GetBatteryManufacturer();

    /// <summary>Gets the battery device name.</summary>
    string GetBatteryDeviceName();

    /// <summary>Gets the battery design capacity label.</summary>
    string GetBatteryDesignCapacity();

    /// <summary>Gets the battery full-charge capacity label.</summary>
    string GetBatteryFullChargedCapacity();

    /// <summary>Gets the battery charge cycle count.</summary>
    int GetBatteryCycleCount();

    /// <summary>Gets the battery health percentage.</summary>
    double GetBatteryHealthPct();

    /// <summary>Gets the battery wear level percentage.</summary>
    double GetBatteryWearLevelPct();

    /// <summary>Gets the power supply unit name, if available.</summary>
    string GetPsuName();

    /// <summary>Gets the power supply maximum wattage label.</summary>
    string GetPsuMaxCapacity();

    /// <summary>Gets the primary storage disk model.</summary>
    string GetDiskModel();

    /// <summary>Gets the primary storage disk manufacturer.</summary>
    string GetDiskManufacturer();

    /// <summary>Gets metadata for all detected physical storage disks.</summary>
    List<DiskInfo> GetAllDisks();

    /// <summary>Gets all detected network interface adapters.</summary>
    (string Name, string Manufacturer)[] GetNics();

    /// <summary>Gets the Windows OS display version (e.g., 24H2).</summary>
    string GetOsDisplayVersion();

    /// <summary>Gets the OEM brand accent hex color for the CPU.</summary>
    string GetCpuColor();

    /// <summary>Gets the OEM brand accent hex color for the GPU.</summary>
    string GetGpuColor();

    /// <summary>Gets the primary GPU vendor identifier.</summary>
    string GetGpuVendor();

    /// <summary>Gets the OEM brand accent hex color for the primary disk.</summary>
    string GetDiskColor();

    /// <summary>Gets the OEM brand accent hex color for RAM.</summary>
    string GetRamColor();

    /// <summary>Gets the OEM brand accent hex color for the active NIC.</summary>
    string GetNicColor();

    /// <summary>Gets the OEM brand accent hex color for the system manufacturer.</summary>
    string GetSystemOemColor();
}