using System.Runtime.Versioning;

namespace LocalTelemetry.Core.Hardware;

[SupportedOSPlatform("windows")]
public sealed class SystemInfoWrapper : ISystemInfo
{
    public string GetCpuSocket()
    {
        return SystemInfo.GetCpuSocket();
    }

    public string GetCpuName()
    {
        return SystemInfo.GetCpuName();
    }

    public string GetCpuVendor()
    {
        return SystemInfo.GetCpuVendor();
    }

    public int GetCpuCoreCount()
    {
        return SystemInfo.GetCpuCoreCount();
    }

    public int GetCpuThreadCount()
    {
        return SystemInfo.GetCpuThreadCount();
    }

    public int GetCpuMaxSpeedMhz()
    {
        return SystemInfo.GetCpuMaxSpeedMhz();
    }

    public int GetCpuBaseSpeedMhz()
    {
        return SystemInfo.GetCpuBaseSpeedMhz();
    }

    public (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[] GetGpus()
    {
        return SystemInfo.GetGpus();
    }

    public long GetTotalRamBytes()
    {
        return SystemInfo.GetTotalRamBytes();
    }

    public double GetInstalledRamGb()
    {
        return SystemInfo.GetInstalledRamGb();
    }

    public string GetRamManufacturer()
    {
        return SystemInfo.GetRamManufacturer();
    }

    public int GetRamModuleCount()
    {
        return SystemInfo.GetRamModuleCount();
    }

    public string GetRamSpeed()
    {
        return SystemInfo.GetRamSpeed();
    }

    public string GetMotherboardManufacturer()
    {
        return SystemInfo.GetMotherboardManufacturer();
    }

    public string GetMotherboardProductName()
    {
        return SystemInfo.GetMotherboardProductName();
    }

    public string GetMotherboardVersion()
    {
        return SystemInfo.GetMotherboardVersion();
    }

    public string GetMotherboardSerial()
    {
        return SystemInfo.GetMotherboardSerial();
    }

    public string GetBiosVersion()
    {
        return SystemInfo.GetBiosVersion();
    }

    public bool GetBiosIsUefi()
    {
        return SystemInfo.GetBiosIsUefi();
    }

    public string GetSystemManufacturer()
    {
        return SystemInfo.GetSystemManufacturer();
    }

    public string GetSystemProductName()
    {
        return SystemInfo.GetSystemProductName();
    }

    public string GetSystemModel()
    {
        return SystemInfo.GetSystemModel();
    }

    public List<Dictionary<string, object?>> GetRamModules()
    {
        return SystemInfo.GetRamModules();
    }

    public string GetRamType()
    {
        return SystemInfo.GetRamType();
    }

    public string GetSystemTypeLabel()
    {
        return SystemInfo.GetSystemTypeLabel();
    }

    public bool HasBattery()
    {
        return SystemInfo.HasBattery();
    }

    public string GetBatteryManufacturer()
    {
        return SystemInfo.GetBatteryManufacturer();
    }

    public string GetBatteryDeviceName()
    {
        return SystemInfo.GetBatteryDeviceName();
    }

    public string GetBatteryDesignCapacity()
    {
        return SystemInfo.GetBatteryDesignCapacity();
    }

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

    public int GetBatteryCycleCount()
    {
        return ((ISystemInfo)this).GetBatteryCycleCount();
    }

    public double GetBatteryHealthPct()
    {
        return ((ISystemInfo)this).GetBatteryHealthPct();
    }

    public double GetBatteryWearLevelPct()
    {
        return ((ISystemInfo)this).GetBatteryWearLevelPct();
    }

    public string GetPsuName()
    {
        return SystemInfo.GetPsuName();
    }

    public string GetPsuMaxCapacity()
    {
        return SystemInfo.GetPsuMaxCapacity();
    }

    public string GetDiskModel()
    {
        return SystemInfo.GetDiskModel();
    }

    public string GetDiskManufacturer()
    {
        return SystemInfo.GetDiskManufacturer();
    }

    public List<DiskInfo> GetAllDisks()
    {
        return SystemInfo.GetAllDisks();
    }

    public (string Name, string Manufacturer)[] GetNics()
    {
        return SystemInfo.GetNics();
    }

    public string GetOsDisplayVersion()
    {
        return SystemInfo.GetOsDisplayVersion();
    }

    public string GetCpuColor()
    {
        return SystemInfo.GetCpuColor();
    }

    public string GetGpuColor()
    {
        return SystemInfo.GetGpuColor();
    }

    public string GetGpuVendor()
    {
        return SystemInfo.GetGpuVendor();
    }

    public string GetDiskColor()
    {
        return SystemInfo.GetDiskColor();
    }

    public string GetRamColor()
    {
        return SystemInfo.GetRamColor();
    }

    public string GetNicColor()
    {
        return SystemInfo.GetNicColor();
    }

    public string GetSystemOemColor()
    {
        return SystemInfo.GetSystemOemColor();
    }
}

