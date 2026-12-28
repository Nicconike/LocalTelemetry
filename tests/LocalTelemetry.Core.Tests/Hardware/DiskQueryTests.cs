using System.Collections.Concurrent;
using System.Reflection;
using AwesomeAssertions;
using LocalTelemetry.Core.Hardware;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public class DiskQueryTests
{
    [Fact]
    public void DiskQuery_QueryAllDrives_ExecutesAndCaches()
    {
        List<DiskInfo> drives = DiskQuery.QueryAllDrives();
        drives.Should().NotBeNull();

        List<DiskInfo> drivesCached = DiskQuery.QueryAllDrives();
        drivesCached.Should().BeEquivalentTo(drives);

        DiskQuery.RefreshDiskCache();
        List<DiskInfo> drivesRefreshed = DiskQuery.QueryAllDrives();
        drivesRefreshed.Should().NotBeNull();

        DiskInfo? drive0 = DiskQuery.QueryPhysicalDrive0();
        if (drivesRefreshed.Count > 0)
        {
            drive0.Should().NotBeNull();
            drive0.Should().BeEquivalentTo(drivesRefreshed[0]);
        }
    }

    [Fact]
    public void DiskQuery_BusTypeFromPnpId_ParsesKeywordsCorrectly()
    {
        MethodInfo? method = typeof(DiskQuery).GetMethod("BusTypeFromPnpId", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        method.Invoke(null, ["SCSI\\DISK&VEN_NVME&PROD_SAMSUNG_SSD_980_PRO"]).Should().Be("NVMe");
        method.Invoke(null, ["IDE\\DISKSAMSUNG_SSD_870_EVO\\SATA"]).Should().Be("SATA");
        method.Invoke(null, ["USBSTOR\\DISK&VEN_SANDISK&PROD_CRUZER"]).Should().Be("USB");
        method.Invoke(null, ["SCSI\\DISK&VEN_HP&PROD_SAS_DRIVE"]).Should().Be("SAS");
        method.Invoke(null, ["UNKNOWN_BUS_ID"]).Should().Be("");
    }

    [Fact]
    public void DiskQuery_ExtractVendorFromModel_ParsesVendorsCorrectly()
    {
        MethodInfo? method = typeof(DiskQuery).GetMethod("ExtractVendorFromModel", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        method.Invoke(null, ["Samsung SSD 980 PRO 1TB"]).Should().Be("Samsung");
        method.Invoke(null, ["WDC WD10EZEX-00BN5A0"]).Should().Be("WDC");
        method.Invoke(null, ["Western Digital WD_BLACK 1TB"]).Should().Be("Western Digital");
        method.Invoke(null, ["WD Blue 1TB"]).Should().Be("WD");
        method.Invoke(null, ["HGST Ultrastar 7K4000"]).Should().Be("HGST");
        method.Invoke(null, ["HP EG0300FCVBF"]).Should().Be("HP");
        method.Invoke(null, ["Seagate BarraCuda 2TB"]).Should().Be("Seagate");
        method.Invoke(null, ["ST1000DM010-2EP102"]).Should().Be("Seagate");
        method.Invoke(null, ["Crucial MX500 1TB"]).Should().Be("Crucial");
        method.Invoke(null, ["CT1000P3SSD8"]).Should().Be("Crucial");
        method.Invoke(null, ["Kingston A400 480GB"]).Should().Be("Kingston");
        method.Invoke(null, ["ADATA SU800 512GB"]).Should().Be("ADATA");
        method.Invoke(null, ["Kioxia Exceria G2"]).Should().Be("Kioxia");
        method.Invoke(null, ["KXG60ZNV512G KIOXIA"]).Should().Be("Kioxia");
        method.Invoke(null, ["Toshiba DT01ACA100"]).Should().Be("Toshiba");
        method.Invoke(null, ["LITEON CV8-8CE128"]).Should().Be("LITEON");
        method.Invoke(null, ["SanDisk Ultra 3D"]).Should().Be("SanDisk");
        method.Invoke(null, ["Micron 2450 NVMe"]).Should().Be("Micron");
        method.Invoke(null, ["Intel 660p SSD"]).Should().Be("Intel");
        method.Invoke(null, ["PNY CS900 240GB"]).Should().Be("PNY");
        method.Invoke(null, ["Corsair MP600 PRO"]).Should().Be("Corsair");
        method.Invoke(null, ["SK Hynix Gold P31"]).Should().Be("SK Hynix");
        method.Invoke(null, ["SKHynix BC711"]).Should().Be("SK Hynix");
        method.Invoke(null, ["HFS512G39MND-3510A"]).Should().Be("SK Hynix");
        method.Invoke(null, ["Generic Unknown Drive"]).Should().Be("");
        method.Invoke(null, [""]).Should().Be("");
    }

    [Fact]
    public void DiskQuery_QueryMsftMediaTypes_ExecutesSafely()
    {
        MethodInfo? method = typeof(DiskQuery).GetMethod("QueryMsftMediaTypes", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        Dictionary<string, string>? result = (Dictionary<string, string>?)method.Invoke(null, null);
        result.Should().NotBeNull();
    }

    [Fact]
    public void DiskQuery_QueryBusTypeIoctl_InvalidDisk_ReturnsEmptyAndCaches()
    {
        MethodInfo? method = typeof(DiskQuery).GetMethod("QueryBusTypeIoctl", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        method.Invoke(null, [999999]).Should().Be("");
        method.Invoke(null, [999999]).Should().Be("");
    }

    [Fact]
    public void DiskQuery_FormatCommercialCapacity_CorrectlyIdentifiesCommercialStepping()
    {
        // 0 or negative
        DiskQuery.FormatCommercialCapacity(0).Should().BeEmpty();
        DiskQuery.FormatCommercialCapacity(-100).Should().BeEmpty();

        // 120 GB vs 128 GB
        DiskQuery.FormatCommercialCapacity(120_034_123_776L).Should().Be("120 GB");
        DiskQuery.FormatCommercialCapacity(128_035_676_160L).Should().Be("128 GB");

        // 240 GB vs 250 GB vs 256 GB
        DiskQuery.FormatCommercialCapacity(240_057_409_536L).Should().Be("240 GB");
        DiskQuery.FormatCommercialCapacity(250_059_350_016L).Should().Be("250 GB");
        DiskQuery.FormatCommercialCapacity(256_060_514_304L).Should().Be("256 GB");

        // 480 GB vs 500 GB vs 512 GB
        DiskQuery.FormatCommercialCapacity(480_103_981_056L).Should().Be("480 GB");
        DiskQuery.FormatCommercialCapacity(500_107_862_016L).Should().Be("500 GB");
        DiskQuery.FormatCommercialCapacity(512_110_190_592L).Should().Be("512 GB");

        // 960 GB SSD
        DiskQuery.FormatCommercialCapacity(960_197_124_096L).Should().Be("960 GB");

        // 1 TB and 2 TB
        DiskQuery.FormatCommercialCapacity(1_000_204_886_016L).Should().Be("1 TB");
        DiskQuery.FormatCommercialCapacity(1_024_203_640_320L).Should().Be("1 TB");
        DiskQuery.FormatCommercialCapacity(2_000_398_934_016L).Should().Be("2 TB");

        // Larger TB sizes (3, 4, 8, 16, 20 TB)
        DiskQuery.FormatCommercialCapacity(3_000_592_982_016L).Should().Be("3 TB");
        DiskQuery.FormatCommercialCapacity(4_000_787_030_016L).Should().Be("4 TB");
        DiskQuery.FormatCommercialCapacity(8_001_563_222_016L).Should().Be("8 TB");
        DiskQuery.FormatCommercialCapacity(16_000_900_000_000L).Should().Be("16 TB");
        DiskQuery.FormatCommercialCapacity(20_000_000_000_000L).Should().Be("20 TB");

        // Enterprise fractional SSD steps (1.92, 3.84, 7.68, 15.36 TB)
        DiskQuery.FormatCommercialCapacity(1_920_000_000_000L).Should().Be("1.92 TB");
        DiskQuery.FormatCommercialCapacity(3_840_000_000_000L).Should().Be("3.84 TB");
        DiskQuery.FormatCommercialCapacity(7_680_000_000_000L).Should().Be("7.68 TB");
        DiskQuery.FormatCommercialCapacity(15_360_000_000_000L).Should().Be("15.36 TB");

        // Fallback / unlisted sizes
        DiskQuery.FormatCommercialCapacity(300_000_000_000L).Should().Be("300 GB");
        DiskQuery.FormatCommercialCapacity(1_500_000_000_000L).Should().Be("1.5 TB");
        DiskQuery.FormatCommercialCapacity(36_000_000_000_000L).Should().Be("36 TB");
    }

    [Fact]
    public void DiskQuery_DetermineDisplayType_And_DetermineMediaType_Coverage()
    {
        MethodInfo? displayMethod = typeof(DiskQuery).GetMethod("DetermineDisplayType", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo? mediaMethod = typeof(DiskQuery).GetMethod("DetermineMediaType", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo? excludedMethod = typeof(DiskQuery).GetMethod("IsExcludedDrive", BindingFlags.NonPublic | BindingFlags.Static);

        displayMethod.Should().NotBeNull();
        mediaMethod.Should().NotBeNull();
        excludedMethod.Should().NotBeNull();

        // DetermineDisplayType branches
        ((string)displayMethod.Invoke(null, ["NVMe", "SSD"])!).Should().Be("NVMe SSD");
        ((string)displayMethod.Invoke(null, ["SATA", "HDD"])!).Should().Be("SATA HDD");
        ((string)displayMethod.Invoke(null, ["SATA", "SSD"])!).Should().Be("SATA SSD");
        ((string)displayMethod.Invoke(null, ["SCSI", "HDD"])!).Should().Be("HDD");
        ((string)displayMethod.Invoke(null, ["SCSI", "SSD"])!).Should().Be("SSD");
        ((string)displayMethod.Invoke(null, ["CUSTOM", "UNKNOWN"])!).Should().Be("CUSTOM");

        // DetermineMediaType branches
        Dictionary<string, string> msftDict = new() { ["0"] = "HDD" };
        ((string)mediaMethod.Invoke(null, [msftDict, 0, "SATA", "Model"])!).Should().Be("HDD");
        ((string)mediaMethod.Invoke(null, [msftDict, 1, "NVMe", "Model"])!).Should().Be("SSD");
        ((string)mediaMethod.Invoke(null, [msftDict, 1, "SATA", "Samsung SSD 870"])!).Should().Be("SSD");
        ((string)mediaMethod.Invoke(null, [msftDict, 1, "SATA", "WDC WD10EZEX HDD"])!).Should().Be("HDD");
        ((string)mediaMethod.Invoke(null, [msftDict, 1, "SATA", "ST2000DM008"])!).Should().Be("HDD");
        ((string)mediaMethod.Invoke(null, [msftDict, 1, "SATA", "Generic Harddisk"])!).Should().Be("HDD");
        ((string)mediaMethod.Invoke(null, [msftDict, 1, "SATA", "Generic Drive"])!).Should().Be("SSD");

        // IsExcludedDrive branches
        object[] argsUsb = ["USB", "", "", 0, ""];
        ((bool)excludedMethod.Invoke(null, argsUsb)!).Should().BeTrue();

        object[] argsUsbStor = ["SCSI", "USBSTOR\\DISK", "", 0, ""];
        ((bool)excludedMethod.Invoke(null, argsUsbStor)!).Should().BeTrue();

        object[] argsRemovable = ["SCSI", "", "Removable Media", 0, ""];
        ((bool)excludedMethod.Invoke(null, argsRemovable)!).Should().BeTrue();

        // DiskInfo properties & FormattedSize
        DiskInfo diskInfo = new()
        {
            Model = "Samsung 980",
            Vendor = "Samsung",
            BusType = "NVMe",
            MediaType = "SSD",
            DisplayType = "NVMe SSD",
            SizeBytes = null,
            DiskIndex = 0,
            IsBootDrive = true
        };
        diskInfo.FormattedSize.Should().BeEmpty();

        DiskInfo diskInfoWithSize = diskInfo with { SizeBytes = 1_000_000_000_000L };
        diskInfoWithSize.FormattedSize.Should().Be("1 TB");
    }

    [Fact]
    public void DiskQuery_IsExcludedDrive_And_Cache_Branches()
    {
        MethodInfo? excludedMethod = typeof(DiskQuery).GetMethod("IsExcludedDrive", BindingFlags.NonPublic | BindingFlags.Static);
        excludedMethod.Should().NotBeNull();

        FieldInfo? cacheField = typeof(DiskQuery).GetField("_busTypeIoctlCache", BindingFlags.NonPublic | BindingFlags.Static);
        cacheField.Should().NotBeNull();
        Lazy<ConcurrentDictionary<int, string>> cache = (Lazy<ConcurrentDictionary<int, string>>)cacheField.GetValue(null)!;
        ConcurrentDictionary<int, string> dict = cache.Value;

        // Virtual, SD, MMC, USB in ioctl cache
        dict[101] = "Virtual";
        object[] argsVirtual = ["", "PCI\\VEN_1234", "", 101, ""];
        ((bool)excludedMethod.Invoke(null, argsVirtual)!).Should().BeTrue();
        argsVirtual[4].Should().Be("Virtual");

        dict[102] = "SD";
        object[] argsSd = ["", "PCI\\VEN_1234", "", 102, ""];
        ((bool)excludedMethod.Invoke(null, argsSd)!).Should().BeTrue();

        dict[103] = "MMC";
        object[] argsMmc = ["", "PCI\\VEN_1234", "", 103, ""];
        ((bool)excludedMethod.Invoke(null, argsMmc)!).Should().BeTrue();

        dict[104] = "USB";
        object[] argsIoctlUsb = ["", "PCI\\VEN_1234", "", 104, ""];
        ((bool)excludedMethod.Invoke(null, argsIoctlUsb)!).Should().BeTrue();

        // Fallback to iface switch when bus type is empty
        dict[105] = "";
        object[] argsScsi = ["SCSI", "PCI\\VEN_1234", "", 105, ""];
        ((bool)excludedMethod.Invoke(null, argsScsi)!).Should().BeFalse();
        argsScsi[4].Should().Be("SSD");

        object[] argsIde = ["IDE", "PCI\\VEN_1234", "", 105, ""];
        ((bool)excludedMethod.Invoke(null, argsIde)!).Should().BeFalse();
        argsIde[4].Should().Be("SATA");

        object[] argsEmpty = ["", "PCI\\VEN_1234", "", 105, ""];
        ((bool)excludedMethod.Invoke(null, argsEmpty)!).Should().BeFalse();
        argsEmpty[4].Should().Be("DISK");

        object[] argsCustom = ["CUSTOM_BUS", "PCI\\VEN_1234", "", 105, ""];
        ((bool)excludedMethod.Invoke(null, argsCustom)!).Should().BeFalse();
        argsCustom[4].Should().Be("CUSTOM_BUS");

        // Public API calls
        DiskQuery.RefreshDiskCache();
        _ = DiskQuery.QueryPhysicalDrive0();
    }

    [Fact]
    public void DiskQuery_BusTypeFromPnpId_FullKeywordCoverage()
    {
        MethodInfo? method = typeof(DiskQuery).GetMethod("BusTypeFromPnpId", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        ((string)method.Invoke(null, ["SCSI\\DISK&VEN_NVME_EX"])!).Should().Be("NVMe");
        ((string)method.Invoke(null, ["PCI\\VEN_1234_SATA_DRIVE"])!).Should().Be("SATA");
        ((string)method.Invoke(null, ["PCI\\VEN_1234_ATA_DRIVE"])!).Should().Be("SATA");
        ((string)method.Invoke(null, ["PCI\\VEN_1234_AHCI_DRIVE"])!).Should().Be("SATA");
        ((string)method.Invoke(null, ["USBSTOR\\GENERIC_FLASH"])!).Should().Be("USB");
        ((string)method.Invoke(null, ["SAS\\DISK_CONTROLLER"])!).Should().Be("SAS");
        ((string)method.Invoke(null, ["IDE\\UNKNOWN_DRIVE"])!).Should().BeEmpty();
        ((string)method.Invoke(null, [""])!).Should().BeEmpty();
    }

    [Fact]
    public void DiskQuery_DetermineDisplayType_FullBranchCoverage()
    {
        MethodInfo? method = typeof(DiskQuery).GetMethod("DetermineDisplayType", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        ((string)method.Invoke(null, ["NVMe", "SSD"])!).Should().Be("NVMe SSD");
        ((string)method.Invoke(null, ["SATA", "SSD"])!).Should().Be("SATA SSD");
        ((string)method.Invoke(null, ["SATA", "HDD"])!).Should().Be("SATA HDD");
        ((string)method.Invoke(null, ["", "SSD"])!).Should().Be("SSD");
        ((string)method.Invoke(null, ["", "HDD"])!).Should().Be("HDD");
        ((string)method.Invoke(null, ["CUSTOM", ""])!).Should().Be("CUSTOM");
        ((string)method.Invoke(null, ["", ""])!).Should().Be("");
    }


    [Fact]
    public void DiskQuery_GetBootDriveIndex_ExecutesSafely()
    {
        MethodInfo? method = typeof(DiskQuery).GetMethod("GetBootDriveIndex", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        int? bootIndex = (int?)method.Invoke(null, null);
        // On Windows host with admin or standard rights, either succeeds (returning disk index >= 0) or returns fallback/null gracefully
        if (bootIndex.HasValue)
        {
            bootIndex.Value.Should().BeGreaterThanOrEqualTo(0);
        }
    }

    [Fact]
    public void DiskQuery_QueryBusTypeIoctl_Drive0_And_BytesToStruct_Coverage()
    {
        // 1. QueryBusTypeIoctl for Drive 0 (physical drive 0)
        MethodInfo? ioctlMethod = typeof(DiskQuery).GetMethod("QueryBusTypeIoctl", BindingFlags.NonPublic | BindingFlags.Static);
        ioctlMethod.Should().NotBeNull();
        string? busType = (string?)ioctlMethod.Invoke(null, [0]);
        busType.Should().NotBeNull();

        // 2. BytesToStruct with invalid buffer length triggers exception
        MethodInfo? bytesMethod = typeof(DiskQuery).GetMethod("BytesToStruct", BindingFlags.NonPublic | BindingFlags.Static);
        bytesMethod.Should().NotBeNull();
        MethodInfo genericMethod = bytesMethod.MakeGenericMethod(typeof(Guid));
        Action act = () => genericMethod.Invoke(null, [new byte[2]]);
        act.Should().Throw<TargetInvocationException>();
    }

    [Fact]
    public void DiskQuery_IsExcludedDrive_And_DetermineMediaType_FullBranchCoverage()
    {
        // 1. FormatCommercialCapacity edge cases
        DiskQuery.FormatCommercialCapacity(0).Should().BeEmpty();
        DiskQuery.FormatCommercialCapacity(-100).Should().BeEmpty();

        // 3. IsExcludedDrive all branches
        MethodInfo? isExcluded = typeof(DiskQuery).GetMethod("IsExcludedDrive", BindingFlags.NonPublic | BindingFlags.Static);
        isExcluded.Should().NotBeNull();

        object?[] argsUsb = ["USB", "", "", 0, ""];
        ((bool)isExcluded.Invoke(null, argsUsb)!).Should().BeTrue();

        object?[] argsUsbStor = ["SCSI", "USBSTOR_DEV", "", 0, ""];
        ((bool)isExcluded.Invoke(null, argsUsbStor)!).Should().BeTrue();

        object?[] argsUasp = ["SCSI", "UASP_DEV", "", 0, ""];
        ((bool)isExcluded.Invoke(null, argsUasp)!).Should().BeTrue();

        object?[] argsRemovable = ["SCSI", "", "Removable Media", 0, ""];
        ((bool)isExcluded.Invoke(null, argsRemovable)!).Should().BeTrue();

        object?[] argsScsi = ["SCSI", "", "Fixed", 999999, ""];
        isExcluded.Invoke(null, argsScsi);
        ((string)argsScsi[4]!).Should().Be("SSD");

        object?[] argsIde = ["IDE", "", "Fixed", 999999, ""];
        isExcluded.Invoke(null, argsIde);
        ((string)argsIde[4]!).Should().Be("SATA");

        object?[] argsCustom = ["PCIe", "", "Fixed", 999999, ""];
        isExcluded.Invoke(null, argsCustom);
        ((string)argsCustom[4]!).Should().Be("PCIe");

        object?[] argsEmpty = ["", "", "Fixed", 999999, ""];
        isExcluded.Invoke(null, argsEmpty);
        ((string)argsEmpty[4]!).Should().Be("DISK");

        // 4. DetermineMediaType branches
        MethodInfo? detMedia = typeof(DiskQuery).GetMethod("DetermineMediaType", BindingFlags.NonPublic | BindingFlags.Static);
        detMedia.Should().NotBeNull();

        Dictionary<string, string> dict = new() { ["0"] = "SSD" };
        ((string)detMedia.Invoke(null, [dict, 0, "SATA", "Drive"])!).Should().Be("SSD");
        ((string)detMedia.Invoke(null, [dict, 1, "NVMe", "Drive"])!).Should().Be("SSD");
        ((string)detMedia.Invoke(null, [dict, 1, "SATA", "Samsung SSD 870"])!).Should().Be("SSD");
        ((string)detMedia.Invoke(null, [dict, 1, "SATA", "Samsung NVMe 980"])!).Should().Be("SSD");
        ((string)detMedia.Invoke(null, [dict, 1, "SATA", "Seagate HDD 2TB"])!).Should().Be("HDD");
        ((string)detMedia.Invoke(null, [dict, 1, "SATA", "Toshiba Harddisk"])!).Should().Be("HDD");
        ((string)detMedia.Invoke(null, [dict, 1, "SATA", "ST2000DM008"])!).Should().Be("HDD");
        ((string)detMedia.Invoke(null, [dict, 1, "SATA", "Generic Flash"])!).Should().Be("SSD");
    }

    [Fact]
    public void DiskQuery_BusType_And_MediaType_EdgeCases()
    {
        // 1. StorageAdapterDescriptor bus types
        Type? descType = typeof(DiskQuery).Assembly.GetType("LocalTelemetry.Core.Hardware.DiskQuery+StorageAdapterDescriptor");
        descType.Should().NotBeNull();

        // 2. QueryBusTypeIoctl with out of range index
        MethodInfo? queryBusMethod = typeof(DiskQuery).GetMethod("QueryBusTypeIoctl", BindingFlags.NonPublic | BindingFlags.Static);
        queryBusMethod.Should().NotBeNull();
        ((string)queryBusMethod.Invoke(null, [9999])!).Should().BeEmpty();

        // 3. DetermineDisplayType mapping
        MethodInfo? detDisplay = typeof(DiskQuery).GetMethod("DetermineDisplayType", BindingFlags.NonPublic | BindingFlags.Static);
        detDisplay.Should().NotBeNull();

        ((string)detDisplay.Invoke(null, ["NVMe", "SSD"])!).Should().Be("NVMe SSD");
        ((string)detDisplay.Invoke(null, ["SATA", "SSD"])!).Should().Be("SATA SSD");
        ((string)detDisplay.Invoke(null, ["SATA", "HDD"])!).Should().Be("SATA HDD");
        ((string)detDisplay.Invoke(null, ["Virtual", "SSD"])!).Should().Be("SSD");
        ((string)detDisplay.Invoke(null, ["Virtual", "HDD"])!).Should().Be("HDD");
        ((string)detDisplay.Invoke(null, ["Virtual", ""])!).Should().Be("Virtual");
        ((string)detDisplay.Invoke(null, ["", ""])!).Should().BeEmpty();
    }

    [Fact]
    public void DiskQuery_BytesToStruct_HandlesBuffers()
    {
        MethodInfo? method = typeof(DiskQuery).GetMethod("BytesToStruct", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();
        Type targetType = typeof(DiskQuery).GetNestedType("StoragePropertyQuery", BindingFlags.NonPublic)!;
        MethodInfo generic = method.MakeGenericMethod(targetType);

        int size = System.Runtime.InteropServices.Marshal.SizeOf(targetType);
        byte[] buf = new byte[size];
        buf[0] = 1;
        object? result = generic.Invoke(null, [buf]);
        result.Should().NotBeNull();
    }

    [Fact]
    public void DiskQuery_FormatBusType_ReturnsExpectedLabels()
    {
        DiskQuery.FormatBusType(17).Should().Be("NVMe");
        DiskQuery.FormatBusType(11).Should().Be("SATA");
        DiskQuery.FormatBusType(10).Should().Be("SAS");
        DiskQuery.FormatBusType(7).Should().Be("USB");
        DiskQuery.FormatBusType(14).Should().Be("Virtual");
        DiskQuery.FormatBusType(3).Should().Be("ATA");
        DiskQuery.FormatBusType(8).Should().Be("RAID");
        DiskQuery.FormatBusType(4).Should().Be("1394");
        DiskQuery.FormatBusType(12).Should().Be("SD");
        DiskQuery.FormatBusType(13).Should().Be("MMC");
        DiskQuery.FormatBusType(19).Should().Be("UFS");
        DiskQuery.FormatBusType(99).Should().Be("BusType99");
    }

    [Fact]
    public void DiskQuery_BootDrive_And_CapacityFormatting_Coverage()
    {
        // 1. FormatCommercialCapacity for non-stepping TB values
        DiskQuery.FormatCommercialCapacity((long)(7.36 * 1000 * 1_000_000_000L)).Should().Be("7.4 TB");

        // 2. GetBootDriveIndex reflection
        MethodInfo? detBoot = typeof(DiskQuery).GetMethod("GetBootDriveIndex", BindingFlags.NonPublic | BindingFlags.Static);
        detBoot.Should().NotBeNull();
        object? bootIdx = detBoot.Invoke(null, null);
        if (bootIdx is int idx)
        {
            idx.Should().BeGreaterThanOrEqualTo(0);
        }
    }

    [Fact]
    public void DiskQuery_BusType_And_MediaTypes_Coverage()
    {
        // 1. QueryMsftMediaTypes
        MethodInfo msftMethod = typeof(DiskQuery).GetMethod("QueryMsftMediaTypes", BindingFlags.NonPublic | BindingFlags.Static)!;
        Dictionary<string, string> mediaDict = (Dictionary<string, string>)msftMethod.Invoke(null, null)!;
        mediaDict.Should().NotBeNull();

        // 2. QueryBusTypeIoctl with non-existent drive index (e.g. 9999)
        MethodInfo adapterMethod = typeof(DiskQuery).GetMethod("QueryBusTypeIoctl", BindingFlags.NonPublic | BindingFlags.Static)!;
        string busType = (string)adapterMethod.Invoke(null, [9999])!;
        busType.Should().BeEmpty();

        // 3. QueryBusTypeIoctl on disk 0
        Func<object?> actBus0 = () => adapterMethod.Invoke(null, [0]);
        actBus0.Should().NotThrow();

        // 4. FormatBusType coverage
        MethodInfo formatMethod = typeof(DiskQuery).GetMethod("FormatBusType", BindingFlags.NonPublic | BindingFlags.Static)!;
        ((string)formatMethod.Invoke(null, [17u])!).Should().Be("NVMe");
        ((string)formatMethod.Invoke(null, [11u])!).Should().Be("SATA");
        ((string)formatMethod.Invoke(null, [10u])!).Should().Be("SAS");
        ((string)formatMethod.Invoke(null, [7u])!).Should().Be("USB");
        ((string)formatMethod.Invoke(null, [14u])!).Should().Be("Virtual");
        ((string)formatMethod.Invoke(null, [3u])!).Should().Be("ATA");
        ((string)formatMethod.Invoke(null, [8u])!).Should().Be("RAID");
        ((string)formatMethod.Invoke(null, [4u])!).Should().Be("1394");
        ((string)formatMethod.Invoke(null, [12u])!).Should().Be("SD");
        ((string)formatMethod.Invoke(null, [13u])!).Should().Be("MMC");
        ((string)formatMethod.Invoke(null, [19u])!).Should().Be("UFS");
        ((string)formatMethod.Invoke(null, [1u])!).Should().Be("BusType1");
        ((string)formatMethod.Invoke(null, [999u])!).Should().Be("BusType999");

        // 5. IsExcludedDrive reflection coverage
        MethodInfo isExcludedMethod = typeof(DiskQuery).GetMethod("IsExcludedDrive", BindingFlags.NonPublic | BindingFlags.Static)!;
        object[] argsUsb = ["USB", "SCSI\\DISK", "Fixed hard disk media", 0, ""];
        ((bool)isExcludedMethod.Invoke(null, argsUsb)!).Should().BeTrue();

        object[] argsRemovable = ["SCSI", "SCSI\\DISK", "Removable Media", 0, ""];
        ((bool)isExcludedMethod.Invoke(null, argsRemovable)!).Should().BeTrue();

        object[] argsUsbStor = ["SCSI", "USBSTOR\\DISK", "Fixed hard disk media", 0, ""];
        ((bool)isExcludedMethod.Invoke(null, argsUsbStor)!).Should().BeTrue();

        object[] argsUasp = ["SCSI", "UASP\\DISK", "Fixed hard disk media", 0, ""];
        ((bool)isExcludedMethod.Invoke(null, argsUasp)!).Should().BeTrue();

        object[] argsNvme = ["SCSI", "SCSI\\DISK&VEN_NVME", "Fixed hard disk media", 0, ""];
        ((bool)isExcludedMethod.Invoke(null, argsNvme)!).Should().BeFalse();
        ((string)argsNvme[4]).Should().Be("NVMe");
    }

    [Fact]
    public void DiskQuery_BootDrive_WmiFallback_Coverage()
    {
        try
        {
            DiskQuery.SystemVolumePathOverride = @"\\.\NonExistentVolume_DiskQueryTest";
            MethodInfo detBoot = typeof(DiskQuery).GetMethod("GetBootDriveIndex", BindingFlags.NonPublic | BindingFlags.Static)!;
            object? bootIdx = detBoot.Invoke(null, null);
            // On Windows 11 with WMI Win32_DiskPartition, this exercises the fallback searcher cleanly
            if (bootIdx is int idx)
            {
                idx.Should().BeGreaterThanOrEqualTo(0);
            }
        }
        finally
        {
            DiskQuery.SystemVolumePathOverride = null;
        }

        // Test QueryMsftMediaTypes directly
        MethodInfo? getMsftMethod = typeof(DiskQuery).GetMethod("QueryMsftMediaTypes", BindingFlags.NonPublic | BindingFlags.Static);
        if (getMsftMethod is not null)
        {
            object? res = getMsftMethod.Invoke(null, null);
            res.Should().NotBeNull();
        }

        // Test QueryBusTypeFromStorageQuery with an invalid handle
        MethodInfo? queryBusMethod = typeof(DiskQuery).GetMethod("QueryBusTypeFromStorageQuery", BindingFlags.NonPublic | BindingFlags.Static);
        if (queryBusMethod is not null)
        {
            using SafeFileHandle invalidHandle = new(new IntPtr(-1), false);
            ConcurrentDictionary<int, string> cache = new();
            string busRes = (string)queryBusMethod.Invoke(null, [invalidHandle, 999, cache])!;
            busRes.Should().BeEmpty();
            cache.Should().ContainKey(999);
        }
    }

    [Fact]
    public void DiskQuery_ParseMsftMediaType_CoversAllBranches()
    {
        DiskQuery.ParseMsftMediaType(3).Should().Be("HDD");
        DiskQuery.ParseMsftMediaType((ushort)3).Should().Be("HDD");
        DiskQuery.ParseMsftMediaType(4).Should().Be("SSD");
        DiskQuery.ParseMsftMediaType((ushort)4).Should().Be("SSD");
        DiskQuery.ParseMsftMediaType(5).Should().Be("SCM");
        DiskQuery.ParseMsftMediaType(0).Should().Be("");
        DiskQuery.ParseMsftMediaType(99).Should().Be("");
        DiskQuery.ParseMsftMediaType(null).Should().Be("");
        DiskQuery.ParseMsftMediaType("invalid").Should().Be("");
    }

    [Fact]
    public void DiskQuery_DeviceIoControlOverride_Coverage()
    {
        MethodInfo queryBusMethod = typeof(DiskQuery).GetMethod("QueryBusTypeIoctl", BindingFlags.NonPublic | BindingFlags.Static)!;

        try
        {
            DiskQuery.CreateFileOverride = _ => new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(1234), false);

            // Case 1: NVMe (BusType = 17)
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                if (outBuf.Length >= 28)
                {
                    BitConverter.GetBytes((uint)17).CopyTo(outBuf, 24); // BusType uint at offset 24
                }
                return true;
            };

            string busRes = (string)queryBusMethod.Invoke(null, [10101])!;
            busRes.Should().Be("NVMe");

            // Case 2: BusType = 0 (Unknown)
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                Array.Clear(outBuf, 0, outBuf.Length);
                return true;
            };
            busRes = (string)queryBusMethod.Invoke(null, [10102])!;
            busRes.Should().BeEmpty();

            // Case 3: BusType = 99 (> 32 garbage)
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                if (outBuf.Length >= 28)
                {
                    BitConverter.GetBytes((uint)99).CopyTo(outBuf, 24);
                }
                return true;
            };
            busRes = (string)queryBusMethod.Invoke(null, [10103])!;
            busRes.Should().BeEmpty();

            // Case 4: Exception during parsing
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                throw new InvalidOperationException("Simulated IOCTL error");
            };
            busRes = (string)queryBusMethod.Invoke(null, [10104])!;
            busRes.Should().BeEmpty();

            // Case 5: Boot drive extents via IOCTL
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                if (outBuf.Length >= 12)
                {
                    BitConverter.GetBytes(3).CopyTo(outBuf, 8); // diskNumber = 3
                    return true;
                }
                return false;
            };

            MethodInfo getBootMethod = typeof(DiskQuery).GetMethod("GetBootDriveIndex", BindingFlags.NonPublic | BindingFlags.Static)!;
            object? bootResult = getBootMethod.Invoke(null, null);
            bootResult.Should().Be(3);

            // Case 6: Boot drive extents IOCTL returns false
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) => false;
            _ = getBootMethod.Invoke(null, null);
        }
        finally
        {
            DiskQuery.CreateFileOverride = null;
            DiskQuery.DeviceIoControlOverride = null;
        }
    }

    [Fact]
    public void DiskQuery_ParseMsftHealthStatus_ParsesCorrectly()
    {
        DiskQuery.ParseMsftHealthStatus(0).Should().Be("Healthy");
        DiskQuery.ParseMsftHealthStatus(1).Should().Be("Warning");
        DiskQuery.ParseMsftHealthStatus(2).Should().Be("Unhealthy");
        DiskQuery.ParseMsftHealthStatus((ushort)0).Should().Be("Healthy");
        DiskQuery.ParseMsftHealthStatus((byte)1).Should().Be("Warning");
        DiskQuery.ParseMsftHealthStatus("unknown").Should().Be("Healthy");
        DiskQuery.ParseMsftHealthStatus(null).Should().Be("Healthy");
    }

    [Fact]
    public void DiskQuery_QueryNvmeSmart_ParsesTelemetryCorrectly()
    {
        try
        {
            List<uint> ioctlsCalled = [];
            DiskQuery.CreateFileOverride = path => new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(100), true);
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                ioctlsCalled.Add(ioctl);
                if (ioctl == 0x002D1400 && outBuf.Length >= 560)
                {
                    int payload = 48;
                    outBuf[payload] = 0; // critWarn = 0 (Healthy)
                    BitConverter.GetBytes((ushort)323).CopyTo(outBuf, payload + 1); // 323 K = 50 C
                    outBuf[payload + 5] = 1; // 1% used = 99% life
                    BitConverter.GetBytes(28515625UL).CopyTo(outBuf, payload + 32); // Total read
                    BitConverter.GetBytes(32226562UL).CopyTo(outBuf, payload + 48); // Total written
                    return true;
                }
                return false;
            };

            DiskQuery.SmartTelemetry smart = DiskQuery.QuerySmartTelemetry(0, "Healthy", "NVMe");
            smart.HealthStatus.Should().Be("Healthy");
            smart.TemperatureC.Should().Be(50);
            smart.RemainingLifePercent.Should().Be(99);
            smart.TotalWrittenTb.Should().BeApproximately(15.4, 0.5);
            smart.TotalReadTb.Should().BeApproximately(13.6, 0.5);
            ioctlsCalled.Should().NotContain(0x0004D02Cu);
            ioctlsCalled.Should().NotContain(0x0007C088u);
        }
        finally
        {
            DiskQuery.CreateFileOverride = null;
            DiskQuery.DeviceIoControlOverride = null;
        }
    }

    [Fact]
    public void DiskQuery_QueryAtaSmart_ParsesTelemetryCorrectly()
    {
        try
        {
            List<uint> ioctlsCalled = [];
            DiskQuery.CreateFileOverride = path => new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(101), true);
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                ioctlsCalled.Add(ioctl);
                if (ioctl == 0x0004D02C)
                {
                    int payload = BitConverter.ToUInt16(inBuf, 0);
                    inBuf[payload - 8].Should().Be(0xD0); // SMART_READ_DATA
                    inBuf[payload - 2].Should().Be(0xB0); // SMART_CMD

                    // Attribute 194 at payload + 2: Temp = 36C
                    outBuf[payload + 2] = 194;
                    outBuf[payload + 2 + 3] = 100;
                    outBuf[payload + 2 + 5] = 36;

                    // Attribute 231 at payload + 14: Life = 98%
                    outBuf[payload + 14] = 231;
                    outBuf[payload + 14 + 3] = 98;

                    // Attribute 241 at payload + 26: Total LBAs written = 20,000,000,000 (~9.3 TB)
                    outBuf[payload + 26] = 241;
                    ulong lbas = 20000000000UL;
                    for (int b = 0; b < 6; b++)
                    {
                        outBuf[payload + 26 + 5 + b] = (byte)((lbas >> (b * 8)) & 0xFF);
                    }

                    return true;
                }
                return false;
            };

            DiskQuery.SmartTelemetry smart = DiskQuery.QuerySmartTelemetry(1, "Healthy", "SATA");
            smart.HealthStatus.Should().Be("Healthy");
            smart.TemperatureC.Should().Be(36);
            smart.RemainingLifePercent.Should().Be(98);
            smart.TotalWrittenTb.Should().BeApproximately(9.3, 0.1);
            ioctlsCalled.Should().ContainSingle().Which.Should().Be(0x0004D02Cu);
        }
        finally
        {
            DiskQuery.CreateFileOverride = null;
            DiskQuery.DeviceIoControlOverride = null;
        }
    }

    [Fact]
    public void DiskQuery_QuerySmartTelemetry_ReturnsDefaultHealthWhenHandleInvalid()
    {
        try
        {
            DiskQuery.CreateFileOverride = path => new Microsoft.Win32.SafeHandles.SafeFileHandle(IntPtr.Zero, true);
            DiskQuery.SmartTelemetry smart = DiskQuery.QuerySmartTelemetry(99, "Warning");
            smart.HealthStatus.Should().Be("Warning");
            smart.TemperatureC.Should().BeNull();
            smart.RemainingLifePercent.Should().BeNull();
            smart.TotalWrittenTb.Should().BeNull();
            smart.TotalReadTb.Should().BeNull();
        }
        finally
        {
            DiskQuery.CreateFileOverride = null;
        }
    }

    [Theory]
    [InlineData(0, "Healthy")]
    [InlineData(1, "Warning")]
    [InlineData(2, "Unhealthy")]
    [InlineData(99, "Healthy")]
    [InlineData(null, "Healthy")]
    public void DiskQuery_ParseMsftHealthStatus_ReturnsExpectedStatus(object? raw, string expected)
    {
        DiskQuery.ParseMsftHealthStatus(raw).Should().Be(expected);
        if (raw is int i)
        {
            DiskQuery.ParseMsftHealthStatus((ushort)i).Should().Be(expected);
            DiskQuery.ParseMsftHealthStatus((byte)i).Should().Be(expected);
        }
    }

    [Theory]
    [InlineData(3, "HDD")]
    [InlineData(4, "SSD")]
    [InlineData(5, "SCM")]
    [InlineData(0, "")]
    [InlineData(99, "")]
    [InlineData(null, "")]
    public void DiskQuery_ParseMsftMediaType_ReturnsExpectedType(object? raw, string expected)
    {
        DiskQuery.ParseMsftMediaType(raw).Should().Be(expected);
        if (raw is int i)
        {
            DiskQuery.ParseMsftMediaType((ushort)i).Should().Be(expected);
        }
    }

    [Fact]
    public void DiskQuery_QuerySmartTelemetry_AtaAttribute242AndAttribute5Warning()
    {
        try
        {
            DiskQuery.CreateFileOverride = path => new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(102), true);
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                if (ioctl == 0x0004D02C)
                {
                    int payload = BitConverter.ToUInt16(inBuf, 0);
                    // Attribute 5 (Reallocated Sectors Count) at payload + 2: raw = 25 > 10, sets Warning
                    outBuf[payload + 2] = 5;
                    outBuf[payload + 2 + 3] = 90;
                    outBuf[payload + 2 + 5] = 25;

                    // Attribute 242 (Total LBAs Read) at payload + 14
                    outBuf[payload + 14] = 242;
                    ulong readLbas = 10000000000UL;
                    for (int b = 0; b < 6; b++)
                    {
                        outBuf[payload + 14 + 5 + b] = (byte)((readLbas >> (b * 8)) & 0xFF);
                    }

                    return true;
                }
                return false;
            };

            DiskQuery.SmartTelemetry smart = DiskQuery.QuerySmartTelemetry(2, "Healthy", "SATA");
            smart.HealthStatus.Should().Be("Warning");
            smart.TotalReadTb.Should().BeApproximately(4.7, 0.1);
        }
        finally
        {
            DiskQuery.CreateFileOverride = null;
            DiskQuery.DeviceIoControlOverride = null;
        }
    }

    [Fact]
    public void DiskQuery_QuerySataTelemetry_FallsBackToSmartRcvDriveData()
    {
        try
        {
            DiskQuery.CreateFileOverride = path => new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(103), true);
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                if (ioctl == 0x0007C088 && outBuf.Length >= 528)
                {
                    int payload = 16;
                    outBuf[payload + 2] = 190; // Airflow temp
                    outBuf[payload + 2 + 3] = 60;
                    outBuf[payload + 2 + 5] = 41;
                    return true;
                }
                return false;
            };

            DiskQuery.SmartTelemetry smart = DiskQuery.QuerySmartTelemetry(1, "Healthy", "SATA");
            smart.TemperatureC.Should().Be(41);
            smart.HealthStatus.Should().Be("Healthy");
        }
        finally
        {
            DiskQuery.CreateFileOverride = null;
            DiskQuery.DeviceIoControlOverride = null;
        }
    }

    [Fact]
    public void DiskQuery_QuerySataTelemetry_FallsBackToStorageDeviceTemperatureProperty()
    {
        try
        {
            DiskQuery.CreateFileOverride = path => new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(104), true);
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                if (ioctl == 0x002D1400 && BitConverter.ToUInt32(inBuf, 0) == 53 && outBuf.Length >= 28)
                {
                    BitConverter.GetBytes((ushort)1).CopyTo(outBuf, 12); // InfoCount = 1
                    BitConverter.GetBytes((short)39).CopyTo(outBuf, 26); // Temperature = 39C
                    return true;
                }
                return false;
            };

            DiskQuery.SmartTelemetry smart = DiskQuery.QuerySmartTelemetry(1, "Healthy", "SATA");
            smart.TemperatureC.Should().Be(39);
            smart.HealthStatus.Should().Be("Healthy");
        }
        finally
        {
            DiskQuery.CreateFileOverride = null;
            DiskQuery.DeviceIoControlOverride = null;
        }
    }

    [Fact]
    public void DiskQuery_QuerySataTelemetry_FallsBackToSatScsiPassThrough()
    {
        try
        {
            DiskQuery.CreateFileOverride = path => new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(105), true);
            DiskQuery.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                if (ioctl == 0x0004D004)
                {
                    int payload = BitConverter.ToUInt16(inBuf, 0);
                    int cdbOffset = payload == 56 ? 36 : 28;
                    inBuf[cdbOffset].Should().Be(0x85);     // ATA PASS-THROUGH (16)
                    inBuf[cdbOffset + 14].Should().Be(0xB0); // SMART_CMD

                    outBuf[payload + 2] = 194;
                    outBuf[payload + 2 + 3] = 100;
                    outBuf[payload + 2 + 5] = 43;
                    return true;
                }
                return false;
            };

            DiskQuery.SmartTelemetry smart = DiskQuery.QuerySmartTelemetry(1, "Healthy", "SATA");
            smart.TemperatureC.Should().Be(43);
            smart.HealthStatus.Should().Be("Healthy");
        }
        finally
        {
            DiskQuery.CreateFileOverride = null;
            DiskQuery.DeviceIoControlOverride = null;
        }
    }

    [Fact]
    public void DiskQuery_QuerySataTelemetry_FallsBackToWmiReliabilityCounter()
    {
        try
        {
            DiskQuery.CreateFileOverride = path => new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(106), true);
            DiskQuery.DeviceIoControlOverride = (_, _, _, _) => false;
            DiskQuery.WmiAtaSmartOverride = _ => null;
            DiskQuery.WmiReliabilityTempOverride = _ => 38;

            DiskQuery.SmartTelemetry smart = DiskQuery.QuerySmartTelemetry(1, "Healthy", "SATA");
            smart.TemperatureC.Should().Be(38);
            smart.HealthStatus.Should().Be("Healthy");
        }
        finally
        {
            DiskQuery.CreateFileOverride = null;
            DiskQuery.DeviceIoControlOverride = null;
            DiskQuery.WmiAtaSmartOverride = null;
            DiskQuery.WmiReliabilityTempOverride = null;
        }
    }
}