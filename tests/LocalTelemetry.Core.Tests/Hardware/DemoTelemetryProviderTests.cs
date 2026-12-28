using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Models;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public sealed class DemoTelemetryProviderTests
{
    [Fact]
    public void CreateSampleProbeSnapshot_ReturnsExpectedFlags()
    {
        TelemetryProbeSnapshot probes = DemoTelemetryProvider.CreateSampleProbeSnapshot();

        Assert.True(probes.IsElevated);
        Assert.True(probes.NvmlActive);
        Assert.True(probes.AdlActive);
        Assert.True(probes.WddmActive);
        Assert.True(probes.SrumAvailable);
        Assert.False(probes.IgclActive);
    }

    [Fact]
    public void CreateSampleSnapshot_GeneratesDeterministicMetrics()
    {
        TelemetrySnapshot snap = DemoTelemetryProvider.CreateSampleSnapshot(tickIndex: 3);

        Assert.InRange(snap.CpuUsagePct, 0f, 100f);
        Assert.InRange(snap.GpuUsagePct, 0f, 100f);
        Assert.InRange(snap.RamUsagePct, 0f, 100f);
        Assert.Equal("Intel(R) Wi-Fi 6E AX210", snap.NetInterfaceName);
        Assert.Equal("NVMe", snap.PrimaryDiskType);
        Assert.Single(snap.Disks);
        Assert.Equal(2, snap.GpuProcesses.Count);
    }

    [Fact]
    public void SystemInfo_ExposesAllInventoryFields()
    {
        ISystemInfo info = DemoTelemetryProvider.SystemInfo;

        Assert.Equal("FP8", info.GetCpuSocket());
        Assert.Contains("Ryzen", info.GetCpuName());
        Assert.Equal("AMD", info.GetCpuVendor());
        Assert.Equal(8, info.GetCpuCoreCount());
        Assert.Equal(16, info.GetCpuThreadCount());
        Assert.Equal(5100, info.GetCpuMaxSpeedMhz());
        Assert.Equal(3800, info.GetCpuBaseSpeedMhz());
        Assert.Equal(2, info.GetGpus().Length);
        Assert.Equal(32L * 1024 * 1024 * 1024, info.GetTotalRamBytes());
        Assert.Equal(32.0, info.GetInstalledRamGb());
        Assert.Equal("SK Hynix", info.GetRamManufacturer());
        Assert.Equal(2, info.GetRamModuleCount());
        Assert.Equal("5600 MT/s", info.GetRamSpeed());
        Assert.Equal("LENOVO", info.GetMotherboardManufacturer());
        Assert.Equal("LNVNB161216", info.GetMotherboardProductName());
        Assert.Equal("SDK0T76461 WIN", info.GetMotherboardVersion());
        Assert.Equal("DEMO-SERIAL-0000", info.GetMotherboardSerial());
        Assert.Equal("JUCN68WW", info.GetBiosVersion());
        Assert.True(info.GetBiosIsUefi());
        Assert.Equal("LENOVO", info.GetSystemManufacturer());
        Assert.Equal("82RG", info.GetSystemProductName());
        Assert.Contains("LENOVO", info.GetSystemModel());
        Assert.Empty(info.GetRamModules());
        Assert.Equal("DDR5", info.GetRamType());
        Assert.Equal("Laptop", info.GetSystemTypeLabel());
        Assert.True(info.HasBattery());
        Assert.Equal("SMP", info.GetBatteryManufacturer());
        Assert.Equal("L21M4PC0", info.GetBatteryDeviceName());
        Assert.Equal("80,000 mWh", info.GetBatteryDesignCapacity());
        Assert.Equal("76,800 mWh", info.GetBatteryFullChargedCapacity());
        Assert.Equal(42, info.GetBatteryCycleCount());
        Assert.Equal(96.0, info.GetBatteryHealthPct());
        Assert.Equal(4.0, info.GetBatteryWearLevelPct());
        Assert.Equal("AC Adapter", info.GetPsuName());
        Assert.Equal("230 W", info.GetPsuMaxCapacity());
        Assert.Contains("Samsung", info.GetDiskModel());
        Assert.Equal("Samsung", info.GetDiskManufacturer());
        Assert.Single(info.GetAllDisks());
        Assert.Single(info.GetNics());
        Assert.Contains("Windows 11", info.GetOsDisplayVersion());
        Assert.Equal("#ED1C24", info.GetCpuColor());
        Assert.Equal("#76B900", info.GetGpuColor());
        Assert.Equal("NVIDIA", info.GetGpuVendor());
        Assert.Equal("#38BDF8", info.GetDiskColor());
        Assert.Equal("#22C55E", info.GetRamColor());
        Assert.Equal("#06B6D4", info.GetNicColor());
        Assert.Equal("#E2231A", info.GetSystemOemColor());
    }
}