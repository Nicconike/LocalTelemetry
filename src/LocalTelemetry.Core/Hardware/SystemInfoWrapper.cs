using System.Runtime.Versioning;

namespace LocalTelemetry.Core.Hardware;

/// <summary>Default <see cref="ISystemInfo"/> implementation delegating to <see cref="SystemInfo"/>.</summary>
[SupportedOSPlatform("windows")]
public sealed class SystemInfoWrapper : ISystemInfo
{
    /// <inheritdoc />
    public string GetCpuSocket()
    {
        return SystemInfo.GetCpuSocket();
    }

    /// <inheritdoc />
    public string GetCpuName()
    {
        return SystemInfo.GetCpuName();
    }

    /// <inheritdoc />
    public string GetCpuVendor()
    {
        return SystemInfo.GetCpuVendor();
    }

    /// <inheritdoc />
    public int GetCpuCoreCount()
    {
        return SystemInfo.GetCpuCoreCount();
    }

    /// <inheritdoc />
    public int GetCpuThreadCount()
    {
        return SystemInfo.GetCpuThreadCount();
    }

    /// <inheritdoc />
    public int GetCpuMaxSpeedMhz()
    {
        return SystemInfo.GetCpuMaxSpeedMhz();
    }

    /// <inheritdoc />
    public int GetCpuBaseSpeedMhz()
    {
        return SystemInfo.GetCpuBaseSpeedMhz();
    }

    /// <inheritdoc />
    public (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[] GetGpus()
    {
        return SystemInfo.GetGpus();
    }

    /// <inheritdoc />
    public long GetTotalRamBytes()
    {
        return SystemInfo.GetTotalRamBytes();
    }

    /// <inheritdoc />
    public double GetInstalledRamGb()
    {
        return SystemInfo.GetInstalledRamGb();
    }

    /// <inheritdoc />
    public string GetRamManufacturer()
    {
        return SystemInfo.GetRamManufacturer();
    }

    /// <inheritdoc />
    public int GetRamModuleCount()
    {
        return SystemInfo.GetRamModuleCount();
    }

    /// <inheritdoc />
    public string GetRamSpeed()
    {
        return SystemInfo.GetRamSpeed();
    }

    /// <inheritdoc />
    public string GetMotherboardManufacturer()
    {
        return SystemInfo.GetMotherboardManufacturer();
    }

    /// <inheritdoc />
    public string GetMotherboardProductName()
    {
        return SystemInfo.GetMotherboardProductName();
    }

    /// <inheritdoc />
    public string GetMotherboardVersion()
    {
        return SystemInfo.GetMotherboardVersion();
    }

    /// <inheritdoc />
    public string GetMotherboardSerial()
    {
        return SystemInfo.GetMotherboardSerial();
    }

    /// <inheritdoc />
    public string GetBiosVersion()
    {
        return SystemInfo.GetBiosVersion();
    }

    /// <inheritdoc />
    public bool GetBiosIsUefi()
    {
        return SystemInfo.GetBiosIsUefi();
    }

    /// <inheritdoc />
    public string GetSystemManufacturer()
    {
        return SystemInfo.GetSystemManufacturer();
    }

    /// <inheritdoc />
    public string GetSystemProductName()
    {
        return SystemInfo.GetSystemProductName();
    }

    /// <inheritdoc />
    public string GetSystemModel()
    {
        return SystemInfo.GetSystemModel();
    }

    /// <inheritdoc />
    public List<Dictionary<string, object?>> GetRamModules()
    {
        return SystemInfo.GetRamModules();
    }

    /// <inheritdoc />
    public string GetRamType()
    {
        return SystemInfo.GetRamType();
    }

    /// <inheritdoc />
    public string GetSystemTypeLabel()
    {
        return SystemInfo.GetSystemTypeLabel();
    }

    /// <inheritdoc />
    public bool HasBattery()
    {
        return SystemInfo.HasBattery();
    }

    /// <inheritdoc />
    public string GetBatteryManufacturer()
    {
        return SystemInfo.GetBatteryManufacturer();
    }

    /// <inheritdoc />
    public string GetBatteryDeviceName()
    {
        return SystemInfo.GetBatteryDeviceName();
    }

    /// <inheritdoc />
    public string GetBatteryDesignCapacity()
    {
        return SystemInfo.GetBatteryDesignCapacity();
    }

    /// <inheritdoc />
    public string GetBatteryFullChargedCapacity()
    {
        return SystemInfo.GetBatteryFullChargedCapacity();
    }

    int ISystemInfo.GetBatteryCycleCount()
    {
        return SystemInfo.GetBatteryCycleCount();
    }

    double ISystemInfo.GetBatteryHealthPct()
    {
        return SystemInfo.GetBatteryHealthPct();
    }

    double ISystemInfo.GetBatteryWearLevelPct()
    {
        return SystemInfo.GetBatteryWearLevelPct();
    }

    /// <inheritdoc />
    public int GetBatteryCycleCount()
    {
        return ((ISystemInfo)this).GetBatteryCycleCount();
    }

    /// <inheritdoc />
    public double GetBatteryHealthPct()
    {
        return ((ISystemInfo)this).GetBatteryHealthPct();
    }

    /// <inheritdoc />
    public double GetBatteryWearLevelPct()
    {
        return ((ISystemInfo)this).GetBatteryWearLevelPct();
    }

    /// <inheritdoc />
    public string GetPsuName()
    {
        return SystemInfo.GetPsuName();
    }

    /// <inheritdoc />
    public string GetPsuMaxCapacity()
    {
        return SystemInfo.GetPsuMaxCapacity();
    }

    /// <inheritdoc />
    public string GetDiskModel()
    {
        return SystemInfo.GetDiskModel();
    }

    /// <inheritdoc />
    public string GetDiskManufacturer()
    {
        return SystemInfo.GetDiskManufacturer();
    }

    /// <inheritdoc />
    public List<DiskInfo> GetAllDisks()
    {
        return SystemInfo.GetAllDisks();
    }

    /// <inheritdoc />
    public (string Name, string Manufacturer)[] GetNics()
    {
        return SystemInfo.GetNics();
    }

    /// <inheritdoc />
    public string GetOsDisplayVersion()
    {
        return SystemInfo.GetOsDisplayVersion();
    }

    /// <inheritdoc />
    public string GetCpuColor()
    {
        return SystemInfo.GetCpuColor();
    }

    /// <inheritdoc />
    public string GetGpuColor()
    {
        return SystemInfo.GetGpuColor();
    }

    /// <inheritdoc />
    public string GetGpuVendor()
    {
        return SystemInfo.GetGpuVendor();
    }

    /// <inheritdoc />
    public string GetDiskColor()
    {
        return SystemInfo.GetDiskColor();
    }

    /// <inheritdoc />
    public string GetRamColor()
    {
        return SystemInfo.GetRamColor();
    }

    /// <inheritdoc />
    public string GetNicColor()
    {
        return SystemInfo.GetNicColor();
    }

    /// <inheritdoc />
    public string GetSystemOemColor()
    {
        return SystemInfo.GetSystemOemColor();
    }
}