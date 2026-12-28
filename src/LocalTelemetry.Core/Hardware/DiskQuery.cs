using System.Collections.Concurrent;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Runtime.Versioning;

namespace LocalTelemetry.Core.Hardware;

/// <summary>Information about a single physical disk drive.</summary>
[SupportedOSPlatform("windows")]
public record DiskInfo
{
    /// <summary>Drive model name from WMI.</summary>
    public string Model { get; init; } = string.Empty;
    /// <summary>Vendor name, if detectable.</summary>
    public string Vendor { get; init; } = string.Empty;
    /// <summary>Bus type label ("NVMe", "SATA", "SSD", "HDD", "USB", etc.).</summary>
    public string BusType { get; init; } = "DISK";
    /// <summary>Media type label ("SSD", "HDD", etc.).</summary>
    public string MediaType { get; init; } = string.Empty;
    /// <summary>Display-friendly type string combining bus and media (e.g. "NVMe SSD", "SATA HDD").</summary>
    public string DisplayType { get; init; } = string.Empty;
    /// <summary>Total capacity in bytes or null if unavailable.</summary>
    public long? SizeBytes { get; init; }
    /// <summary>Physical drive index (0-based).</summary>
    public int DiskIndex { get; init; }
    /// <summary>Whether this drive contains the boot/system partition.</summary>
    public bool IsBootDrive { get; init; }
    /// <summary>Display-ready commercial capacity string (e.g. "1 TB", "512 GB").</summary>
    public string FormattedSize => SizeBytes.HasValue ? DiskQuery.FormatCommercialCapacity(SizeBytes.Value) : string.Empty;
    /// <summary>Drive health status ("Healthy", "Warning", "Unhealthy").</summary>
    public string HealthStatus { get; init; } = "Healthy";
    /// <summary>Drive temperature in degrees Celsius, or null if unavailable.</summary>
    public int? TemperatureC { get; init; }
    /// <summary>Remaining drive life percentage (0-100), or null if unavailable.</summary>
    public int? RemainingLifePercent { get; init; }
    /// <summary>Total lifetime terabytes written, or null if unavailable.</summary>
    public double? TotalWrittenTb { get; init; }
    /// <summary>Total lifetime terabytes read, or null if unavailable.</summary>
    public double? TotalReadTb { get; init; }
}

/// <summary>Queries physical disk information via WMI and IOCTL.</summary>
[SupportedOSPlatform("windows")]
public static class DiskQuery
{
    private const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 0x00560000;
    private const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    private const uint IOCTL_ATA_PASS_THROUGH = 0x0004D02C;
    private const uint IOCTL_SCSI_PASS_THROUGH = 0x0004D004;
    private const uint SMART_RCV_DRIVE_DATA = 0x0007C088;

    private const uint StorageAdapterProtocolSpecificProperty = 49;
    private const uint StorageDeviceTemperatureProperty = 53;
    private const uint ProtocolTypeNvme = 3;
    private const uint NvmeDataTypeLogPage = 2;
    private const uint NvmeLogPageHealthInfo = 2;

    private const ushort AtaFlagsDataIn = 0x02;
    private const byte ScsiIoctlDataIn = 0x01;
    private const byte AtaSmartCmd = 0xB0;
    private const byte AtaSmartReadData = 0xD0;
    private const byte AtaSmartCylLow = 0x4F;
    private const byte AtaSmartCylHigh = 0xC2;

    private static readonly Lazy<ConcurrentDictionary<int, string>> _busTypeIoctlCache = new(() => new());

    private static List<DiskInfo>? _cachedDrives;
    internal static Func<DiskInfo?>? QueryDrive0Override { get; set; }
    internal static Func<List<DiskInfo>>? QueryAllDrivesOverride { get; set; }

    /// <summary>Returns all physical drives (cached after first call).</summary>
    public static List<DiskInfo> QueryAllDrives()
    {
        if (QueryAllDrivesOverride is not null)
        {
            return QueryAllDrivesOverride();
        }

        if (_cachedDrives is not null)
        {
            return _cachedDrives;
        }

        _cachedDrives = EnumerateAllDrives();
        return _cachedDrives;
    }

    /// <summary>Invalidates the drive cache and re-queries from WMI.</summary>
    public static void RefreshDiskCache()
    {
        _cachedDrives = null;
        QueryAllDrives();
    }

    /// <summary>Returns the first physical drive (usually the boot drive) or null.</summary>
    public static DiskInfo? QueryPhysicalDrive0()
    {
        return QueryDrive0Override is not null ? QueryDrive0Override() : QueryAllDrives().FirstOrDefault();
    }

    /// <summary>
    /// Formats raw byte count into standard commercial drive capacity notation
    /// (e.g. 500107862016 bytes -> "500 GB", 1000204886016 bytes -> "1 TB").
    /// </summary>
    public static string FormatCommercialCapacity(long bytes)
    {
        if (bytes <= 0)
        {
            return string.Empty;
        }

        double gb = bytes / 1_000_000_000.0;

        // Check common commercial GB stepping by closest distance.
        // IDEMA drive capacities are within 0.1% of nominal rating; 2.5% tolerance safely
        // distinguishes close steps (e.g. 120 vs 128, 240 vs 250 vs 256, 480 vs 500 vs 512).
        int[] commonSteps = [16, 32, 64, 120, 128, 240, 250, 256, 480, 500, 512, 960];
        int? bestStep = commonSteps
            .Select(step => (Step: step, Diff: Math.Abs(gb - step)))
            .Where(x => x.Diff <= x.Step * 0.025)
            .OrderBy(x => x.Diff)
            .Select(x => (int?)x.Step)
            .FirstOrDefault();

        if (bestStep.HasValue)
        {
            return $"{bestStep.Value} GB";
        }

        if (gb >= 980.0)
        {
            double tb = gb / 1000.0;

            // Common consumer, NAS/enterprise HDD & SSD stepping in TB
            double[] commonTbSteps =
            [
                1.0, 1.5, 1.92, 2.0, 3.0, 3.84, 4.0, 5.0, 6.0, 7.68, 8.0, 10.0,
                12.0, 14.0, 15.36, 16.0, 18.0, 20.0, 22.0, 24.0, 26.0, 28.0, 30.0, 30.72, 32.0, 61.44
            ];

            double? bestTbStep = commonTbSteps
                .Select(step => (Step: step, Diff: Math.Abs(tb - step)))
                .Where(x => x.Diff <= x.Step * 0.02)
                .OrderBy(x => x.Diff)
                .Select(x => (double?)x.Step)
                .FirstOrDefault();

            if (bestTbStep.HasValue)
            {
                double stepVal = bestTbStep.Value;
                return Math.Abs(stepVal - Math.Round(stepVal)) < 0.001 ? $"{Math.Round(stepVal):F0} TB" : $"{stepVal} TB";
            }

            double roundedTb = Math.Round(tb);
            return Math.Abs(tb - roundedTb) < 0.05 ? $"{roundedTb:F0} TB" : $"{tb:F1} TB";
        }

        return $"{Math.Round(gb):F0} GB";
    }

    /// <summary>Queries bus type via IOCTL_STORAGE_QUERY_PROPERTY (authoritative).</summary>
    private static string QueryBusTypeIoctl(int diskIndex)
    {
        ConcurrentDictionary<int, string> cache = _busTypeIoctlCache.Value;
        if (cache.TryGetValue(diskIndex, out string? cached))
        {
            return cached;
        }

        string path = $@"\\.\PhysicalDrive{diskIndex}";
        using SafeFileHandle? handle = CreateFileOverride != null
            ? CreateFileOverride(path)
            : NativeMethods.CreateFile(path, 0,
                NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                IntPtr.Zero, NativeMethods.OPEN_EXISTING, 0, IntPtr.Zero);

        if (handle is null || handle.IsInvalid)
        {
            return cache[diskIndex] = string.Empty;
        }

        StoragePropertyQuery query = new()
        {
            PropertyId = 1, // StorageAdapterProperty
            QueryType = 0,  // PropertyStandardQuery
            AdditionalParameters = [0]
        };
        byte[] queryBytes = StructToBytes(query);

        StorageAdapterDescriptor desc;
        byte[] descBytes = new byte[Marshal.SizeOf<StorageAdapterDescriptor>()];

        try
        {
            bool ioctlSuccess = DeviceIoControlOverride != null
                ? DeviceIoControlOverride(handle, IOCTL_STORAGE_QUERY_PROPERTY, queryBytes, descBytes)
                : NativeMethods.DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY,
                    queryBytes, (uint)queryBytes.Length,
                    descBytes, (uint)descBytes.Length, out uint _, IntPtr.Zero);

            if (ioctlSuccess)
            {
                desc = BytesToStruct<StorageAdapterDescriptor>(descBytes);

                // 0 = BusTypeUnknown, >32 = garbage (driver returned wrong struct) - let fallback chain handle it
                if (desc.BusType is 0 or > 32)
                {
                    return cache[diskIndex] = string.Empty;
                }

                string busType = FormatBusType(desc.BusType);
                return cache[diskIndex] = busType;
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Error(ex, $"Failed to parse storage adapter descriptor for disk {diskIndex}");
            return cache[diskIndex] = string.Empty;
        }

        return cache[diskIndex] = string.Empty;
    }

    internal static string FormatBusType(uint busType)
    {
        return busType switch
        {
            17 => "NVMe",
            11 => "SATA",
            10 => "SAS",
            7 => "USB",
            14 => "Virtual",
            3 => "ATA",
            8 => "RAID",
            4 => "1394",
            12 => "SD",
            13 => "MMC",
            19 => "UFS",
            _ => $"BusType{busType}"
        };
    }

    /// <summary>Best-effort bus type from PNPDeviceID keywords.</summary>
    private static string BusTypeFromPnpId(string pnpId)
    {
        return pnpId switch
        {
            _ when pnpId.Contains("NVMe", StringComparison.OrdinalIgnoreCase)
                || pnpId.Contains("NVM Express", StringComparison.OrdinalIgnoreCase)
                || pnpId.Contains("NVMEx", StringComparison.OrdinalIgnoreCase) => "NVMe",
            _ when pnpId.Contains("SATA", StringComparison.OrdinalIgnoreCase)
                || pnpId.Contains("ATA", StringComparison.OrdinalIgnoreCase)
                || pnpId.Contains("AHCI", StringComparison.OrdinalIgnoreCase) => "SATA",
            _ when pnpId.Contains("SAS", StringComparison.OrdinalIgnoreCase) => "SAS",
            _ when pnpId.Contains("USBSTOR", StringComparison.OrdinalIgnoreCase) => "USB",
            _ => "",
        };
    }

    private const string SkHynixVendor = "SK Hynix";

    private static readonly (string Keyword, string Vendor)[] VendorPatterns =
    [
        ("Samsung", "Samsung"),
        ("WDC", "WDC"),
        ("Western Digital", "Western Digital"),
        ("WD", "WD"),
        ("HGST", "HGST"),
        ("HP", "HP"),
        ("Seagate", "Seagate"),
        ("ST", "Seagate"),
        ("Crucial", "Crucial"),
        ("CT", "Crucial"),
        ("Kingston", "Kingston"),
        ("ADATA", "ADATA"),
        ("Kioxia", "Kioxia"),
        ("KXG", "Kioxia"),
        ("Toshiba", "Toshiba"),
        ("LITEON", "LITEON"),
        ("SanDisk", "SanDisk"),
        ("Micron", "Micron"),
        ("Intel", "Intel"),
        ("PNY", "PNY"),
        ("Corsair", "Corsair"),
        ("SK Hynix", SkHynixVendor),
        ("SKHynix", SkHynixVendor),
        ("HFS", SkHynixVendor),
    ];

    /// <summary>Extracts vendor name from a disk model string by matching known patterns.</summary>
    /// <remarks>Keywords ≤3 characters use StartsWith only to avoid substring false matches (e.g. "ST").</remarks>
    private static string ExtractVendorFromModel(string model)
    {
        if (string.IsNullOrEmpty(model))
        {
            return "";
        }

        foreach ((string? keyword, string? vendor) in VendorPatterns)
        {
            if (model.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) ||
                (keyword.Length > 3 && model.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            {
                return vendor;
            }
        }

        return "";
    }

    private static List<DiskInfo> EnumerateAllDrives()
    {
        List<DiskInfo> results = [];
        int? bootIdx = GetBootDriveIndex();
        Dictionary<string, string> msftMediaTypes = QueryMsftMediaTypes();
        Dictionary<string, string> msftHealthStatuses = QueryMsftHealthStatuses();

        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Index, Model, InterfaceType, PNPDeviceID, Size, MediaType FROM Win32_DiskDrive");
            using ManagementObjectCollection coll = searcher.Get();

            foreach (ManagementBaseObject mo in coll)
            {
                using (mo)
                {
                    int idx = Convert.ToInt32(mo["Index"], System.Globalization.CultureInfo.InvariantCulture);
                    string model = mo["Model"]?.ToString()?.Trim() ?? "";
                    string iface = mo["InterfaceType"]?.ToString()?.Trim() ?? "";
                    string pnpId = mo["PNPDeviceID"]?.ToString() ?? "";
                    string win32Media = mo["MediaType"]?.ToString() ?? "";
                    ulong? size = mo["Size"] as ulong?;

                    if (IsExcludedDrive(iface, pnpId, win32Media, idx, out string busType))
                    {
                        continue;
                    }

                    string mediaType = DetermineMediaType(msftMediaTypes, idx, busType, model);
                    string displayType = DetermineDisplayType(busType, mediaType);
                    bool isBoot = bootIdx.HasValue && bootIdx.Value == idx;
                    string vendor = ExtractVendorFromModel(model);

                    msftHealthStatuses.TryGetValue(idx.ToString(System.Globalization.CultureInfo.InvariantCulture), out string? defaultHealth);
                    defaultHealth ??= "Healthy";

                    SmartTelemetry smart = QuerySmartTelemetry(idx, defaultHealth, busType);

                    results.Add(new DiskInfo
                    {
                        DiskIndex = idx,
                        Model = model,
                        Vendor = vendor,
                        BusType = busType,
                        MediaType = mediaType,
                        DisplayType = displayType,
                        SizeBytes = (long?)size,
                        IsBootDrive = isBoot,
                        HealthStatus = smart.HealthStatus,
                        TemperatureC = smart.TemperatureC,
                        RemainingLifePercent = smart.RemainingLifePercent,
                        TotalWrittenTb = smart.TotalWrittenTb,
                        TotalReadTb = smart.TotalReadTb,
                    });
                }
            }
        }
        catch (Exception ex) { Diagnostics.Log.Error(ex, "Failed to query physical drives"); }

        return [.. results.OrderBy(d => d.DiskIndex)];
    }

    private static Dictionary<string, string> QueryMsftHealthStatuses()
    {
        Dictionary<string, string> dict = [with(StringComparer.OrdinalIgnoreCase)];
        try
        {
            using ManagementObjectSearcher searcher = new(
                @"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, HealthStatus FROM MSFT_PhysicalDisk");
            using ManagementObjectCollection coll = searcher.Get();
            foreach (ManagementBaseObject mo in coll)
            {
                using (mo)
                {
                    string devId = mo["DeviceId"]?.ToString() ?? "";
                    string health = ParseMsftHealthStatus(mo["HealthStatus"]);
                    if (!string.IsNullOrEmpty(devId))
                    {
                        dict[devId] = health;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, "WMI query for MSFT_PhysicalDisk HealthStatus failed; defaulting to Healthy");
        }
        return dict;
    }

    internal static string ParseMsftHealthStatus(object? rawHealth)
    {
        int h = rawHealth switch
        {
            int i => i,
            ushort u => (int)u,
            byte b => (int)b,
            _ => 0
        };
        return h switch
        {
            0 => "Healthy",
            1 => "Warning",
            2 => "Unhealthy",
            _ => "Healthy"
        };
    }

    private static Dictionary<string, string> QueryMsftMediaTypes()
    {
        Dictionary<string, string> msftMediaTypes = [with(StringComparer.OrdinalIgnoreCase)];
        try
        {
            using ManagementObjectSearcher searcher = new(
                @"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, MediaType, FriendlyName FROM MSFT_PhysicalDisk");
            using ManagementObjectCollection coll = searcher.Get();
            foreach (ManagementBaseObject mo in coll)
            {
                using (mo)
                {
                    string devId = mo["DeviceId"]?.ToString() ?? "";
                    string mType = ParseMsftMediaType(mo["MediaType"]);
                    if (!string.IsNullOrEmpty(devId) && !string.IsNullOrEmpty(mType))
                    {
                        msftMediaTypes[devId] = mType;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, "WMI query for MSFT_PhysicalDisk failed; falling back to heuristic detection");
        }
        return msftMediaTypes;
    }

    internal static string ParseMsftMediaType(object? rawMediaType)
    {
        int mt = rawMediaType switch
        {
            int i => i,
            ushort u => (int)u,
            _ => 0
        };
        return mt switch
        {
            3 => "HDD",
            4 => "SSD",
            5 => "SCM",
            _ => ""
        };
    }

    private static bool IsExcludedDrive(string iface, string pnpId, string win32Media, int idx, out string resolvedBusType)
    {
        resolvedBusType = "";
        if (iface.Equals("USB", StringComparison.OrdinalIgnoreCase) ||
            pnpId.Contains("USBSTOR", StringComparison.OrdinalIgnoreCase) ||
            pnpId.Contains("UASP", StringComparison.OrdinalIgnoreCase) ||
            win32Media.Contains("Removable", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        resolvedBusType = QueryBusTypeIoctl(idx);
        if (resolvedBusType.Equals("USB", StringComparison.OrdinalIgnoreCase) ||
            resolvedBusType.Equals("Virtual", StringComparison.OrdinalIgnoreCase) ||
            resolvedBusType.Equals("SD", StringComparison.OrdinalIgnoreCase) ||
            resolvedBusType.Equals("MMC", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.IsNullOrEmpty(resolvedBusType))
        {
            resolvedBusType = BusTypeFromPnpId(pnpId);
        }

        if (string.IsNullOrEmpty(resolvedBusType))
        {
            resolvedBusType = iface switch
            {
                "SCSI" => "SSD",
                "IDE" => "SATA",
                _ => iface.Length > 0 ? iface : "DISK",
            };
        }

        return false;
    }

    private static string DetermineMediaType(Dictionary<string, string> msftMediaTypes, int idx, string busType, string model)
    {
        return msftMediaTypes.TryGetValue(idx.ToString(System.Globalization.CultureInfo.InvariantCulture), out string? knownMedia)
            ? knownMedia
            : busType switch
            {
                _ when busType.Equals("NVMe", StringComparison.OrdinalIgnoreCase)
                    || model.Contains("SSD", StringComparison.OrdinalIgnoreCase)
                    || model.Contains("NVMe", StringComparison.OrdinalIgnoreCase) => "SSD",
                _ when model.Contains("HDD", StringComparison.OrdinalIgnoreCase)
                    || model.Contains("Harddisk", StringComparison.OrdinalIgnoreCase)
                    || (model.StartsWith("ST", StringComparison.OrdinalIgnoreCase) && model.Length > 4 && char.IsDigit(model[2])) => "HDD",
                _ => "SSD",
            };
    }

    private static string DetermineDisplayType(string busType, string mediaType)
    {
        return busType switch
        {
            "NVMe" => "NVMe SSD",
            "SATA" when mediaType == "HDD" => "SATA HDD",
            "SATA" when mediaType == "SSD" => "SATA SSD",
            _ when mediaType == "HDD" => "HDD",
            _ when mediaType == "SSD" => "SSD",
            _ => busType
        };
    }

    internal record struct SmartTelemetry(
        string HealthStatus,
        int? TemperatureC,
        int? RemainingLifePercent,
        double? TotalWrittenTb,
        double? TotalReadTb);

    internal static SmartTelemetry QuerySmartTelemetry(int diskIndex, string defaultHealth, string busType = "")
    {
        if (busType.Contains("NVMe", StringComparison.OrdinalIgnoreCase))
        {
            return QueryNvmeTelemetry(diskIndex, defaultHealth)
                ?? new SmartTelemetry(defaultHealth, null, null, null, null);
        }

        SmartTelemetry? result = busType.Contains("SATA", StringComparison.OrdinalIgnoreCase)
            || busType.Equals("ATA", StringComparison.OrdinalIgnoreCase)
            || busType.Equals("IDE", StringComparison.OrdinalIgnoreCase)
            ? QuerySataTelemetry(diskIndex, defaultHealth)
            : QueryNvmeTelemetry(diskIndex, defaultHealth) ?? QuerySataTelemetry(diskIndex, defaultHealth);

        return result ?? new SmartTelemetry(defaultHealth, null, null, null, null);
    }

    private static SafeFileHandle? OpenDiskHandle(int diskIndex, uint desiredAccess)
    {
        string path = $@"\\.\PhysicalDrive{diskIndex}";
        return CreateFileOverride != null
            ? CreateFileOverride(path)
            : NativeMethods.CreateFile(path, desiredAccess,
                NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                IntPtr.Zero, NativeMethods.OPEN_EXISTING, 0, IntPtr.Zero);
    }

    private static SmartTelemetry? QueryNvmeTelemetry(int diskIndex, string defaultHealth)
    {
        using SafeFileHandle? handle = OpenDiskHandle(diskIndex, 0);
        return handle is null || handle.IsInvalid ? null : QueryNvmeSmart(handle, defaultHealth);
    }

    private static SmartTelemetry? QuerySataTelemetry(int diskIndex, string defaultHealth)
    {
        using (SafeFileHandle? rwHandle = OpenDiskHandle(diskIndex, NativeMethods.GENERIC_READ | NativeMethods.GENERIC_WRITE))
        {
            if (rwHandle is not null && !rwHandle.IsInvalid)
            {
                SmartTelemetry? ataPassThrough = QueryAtaPassThroughSmart(rwHandle, defaultHealth);
                if (ataPassThrough.HasValue)
                {
                    return ataPassThrough.Value;
                }

                SmartTelemetry? smartRcv = QuerySmartRcvDriveData(rwHandle, diskIndex, defaultHealth);
                if (smartRcv.HasValue)
                {
                    return smartRcv.Value;
                }

                SmartTelemetry? sat = QuerySatScsiPassThroughSmart(rwHandle, defaultHealth);
                if (sat.HasValue)
                {
                    return sat.Value;
                }
            }
        }

        using (SafeFileHandle? queryHandle = OpenDiskHandle(diskIndex, 0))
        {
            if (queryHandle is not null && !queryHandle.IsInvalid)
            {
                SmartTelemetry? devTemp = QueryStorageDeviceTemperature(queryHandle, defaultHealth);
                if (devTemp.HasValue)
                {
                    return devTemp.Value;
                }
            }
        }

        return QueryWmiAtaSmart(diskIndex, defaultHealth)
            ?? QueryMsftStorageReliabilityTemperature(diskIndex, defaultHealth);
    }

    internal static SmartTelemetry? QueryNvmeSmart(SafeFileHandle handle, string defaultHealth)
    {
        int queryHeaderSize = 8;
        int protocolDataSize = 40;
        int payloadSize = 512;
        int totalBufferSize = queryHeaderSize + protocolDataSize + payloadSize;

        byte[] inBuffer = new byte[totalBufferSize];
        byte[] outBuffer = new byte[totalBufferSize];

        BitConverter.GetBytes(StorageAdapterProtocolSpecificProperty).CopyTo(inBuffer, 0);
        BitConverter.GetBytes(0u).CopyTo(inBuffer, 4);

        BitConverter.GetBytes(ProtocolTypeNvme).CopyTo(inBuffer, 8);
        BitConverter.GetBytes(NvmeDataTypeLogPage).CopyTo(inBuffer, 12);
        BitConverter.GetBytes(NvmeLogPageHealthInfo).CopyTo(inBuffer, 16);
        BitConverter.GetBytes((uint)protocolDataSize).CopyTo(inBuffer, 24);
        BitConverter.GetBytes((uint)payloadSize).CopyTo(inBuffer, 28);

        bool success = DeviceIoControlOverride != null
            ? DeviceIoControlOverride(handle, IOCTL_STORAGE_QUERY_PROPERTY, inBuffer, outBuffer)
            : NativeMethods.DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY,
                inBuffer, (uint)totalBufferSize, outBuffer, (uint)totalBufferSize, out uint _, IntPtr.Zero);

        if (!success)
        {
            return null;
        }

        int payload = queryHeaderSize + protocolDataSize;
        if (payload + payloadSize > outBuffer.Length)
        {
            return null;
        }

        byte critWarn = outBuffer[payload];
        ushort tempK = BitConverter.ToUInt16(outBuffer, payload + 1);
        int? tempC = tempK > 273 ? tempK - 273 : null;
        byte percentUsed = outBuffer[payload + 5];
        int remainingLife = Math.Clamp(100 - (int)percentUsed, 0, 100);

        ulong readUnits = BitConverter.ToUInt64(outBuffer, payload + 32);
        double totalReadTb = Math.Round(readUnits * 1000.0 * 512.0 / (1024.0 * 1024.0 * 1024.0 * 1024.0), 1);

        ulong writeUnits = BitConverter.ToUInt64(outBuffer, payload + 48);
        double totalWrittenTb = Math.Round(writeUnits * 1000.0 * 512.0 / (1024.0 * 1024.0 * 1024.0 * 1024.0), 1);

        string health = critWarn == 0 ? defaultHealth : "Warning";

        return new SmartTelemetry(health, tempC, remainingLife, totalWrittenTb, totalReadTb);
    }

    internal static SmartTelemetry? QueryAtaPassThroughSmart(SafeFileHandle handle, string defaultHealth)
    {
        const int payloadSize = 512;
        int headerSize = Marshal.SizeOf<AtaPassThroughEx>();
        int totalBufferSize = headerSize + payloadSize;

        AtaPassThroughEx header = new()
        {
            Length = (ushort)headerSize,
            AtaFlags = AtaFlagsDataIn,
            DataTransferLength = payloadSize,
            TimeOutValue = 5,
            DataBufferOffset = (nuint)headerSize,
            PreviousTaskFile = new byte[8],
            CurrentTaskFile =
            [
                AtaSmartReadData,
                1,
                1,
                AtaSmartCylLow,
                AtaSmartCylHigh,
                0xA0,
                AtaSmartCmd,
                0,
            ],
        };

        byte[] buffer = new byte[totalBufferSize];
        StructToBytes(header).CopyTo(buffer, 0);

        bool success = DeviceIoControlOverride != null
            ? DeviceIoControlOverride(handle, IOCTL_ATA_PASS_THROUGH, buffer, buffer)
            : NativeMethods.DeviceIoControl(handle, IOCTL_ATA_PASS_THROUGH,
                buffer, (uint)totalBufferSize, buffer, (uint)totalBufferSize, out uint _, IntPtr.Zero);

        return !success || headerSize + payloadSize > buffer.Length
            ? null
            : ParseAtaSmartPayload(buffer, headerSize, payloadSize, defaultHealth);
    }

    internal static SmartTelemetry? QuerySmartRcvDriveData(SafeFileHandle handle, int diskIndex, string defaultHealth)
    {
        const int payloadSize = 512;
        const int outHeaderSize = 16; // cBufferSize (4) + DRIVERSTATUS (12)
        int inSize = Marshal.SizeOf<SendCmdInParams>();
        byte[] inBuffer = new byte[inSize];
        byte[] outBuffer = new byte[outHeaderSize + payloadSize];

        SendCmdInParams cmdIn = new()
        {
            cBufferSize = payloadSize,
            bFeaturesReg = AtaSmartReadData,
            bSectorCountReg = 1,
            bSectorNumberReg = 1,
            bCylLowReg = AtaSmartCylLow,
            bCylHighReg = AtaSmartCylHigh,
            bDriveHeadReg = 0xA0,
            bCommandReg = AtaSmartCmd,
            bDriveNumber = (byte)diskIndex,
            bReserved = new byte[3],
            dwReserved = new uint[4],
            bBuffer = new byte[1],
        };
        StructToBytes(cmdIn).CopyTo(inBuffer, 0);

        bool success = DeviceIoControlOverride != null
            ? DeviceIoControlOverride(handle, SMART_RCV_DRIVE_DATA, inBuffer, outBuffer)
            : NativeMethods.DeviceIoControl(handle, SMART_RCV_DRIVE_DATA,
                inBuffer, (uint)inBuffer.Length, outBuffer, (uint)outBuffer.Length, out uint _, IntPtr.Zero);

        return !success || outHeaderSize + payloadSize > outBuffer.Length
            ? null
            : ParseAtaSmartPayload(outBuffer, outHeaderSize, payloadSize, defaultHealth);
    }

    internal static SmartTelemetry? QuerySatScsiPassThroughSmart(SafeFileHandle handle, string defaultHealth)
    {
        const int payloadSize = 512;
        int headerSize = Marshal.SizeOf<ScsiPassThrough>();
        int totalBufferSize = headerSize + payloadSize;

        byte[] cdb = new byte[16];
        cdb[0] = 0x85; // ATA PASS-THROUGH (16)
        cdb[1] = 0x08; // PIO Data-In
        cdb[2] = 0x0E; // T_DIR=1 (from device), BYT_BLOK=1, T_LENGTH=2 (sector count)
        cdb[4] = AtaSmartReadData;
        cdb[6] = 1;
        cdb[8] = 1;
        cdb[10] = AtaSmartCylLow;
        cdb[12] = AtaSmartCylHigh;
        cdb[13] = 0xA0;
        cdb[14] = AtaSmartCmd;

        ScsiPassThrough header = new()
        {
            Length = (ushort)headerSize,
            CdbLength = 16,
            DataIn = ScsiIoctlDataIn,
            DataTransferLength = payloadSize,
            TimeOutValue = 5,
            DataBufferOffset = (nuint)headerSize,
            Cdb = cdb,
        };

        byte[] buffer = new byte[totalBufferSize];
        StructToBytes(header).CopyTo(buffer, 0);

        bool success = DeviceIoControlOverride != null
            ? DeviceIoControlOverride(handle, IOCTL_SCSI_PASS_THROUGH, buffer, buffer)
            : NativeMethods.DeviceIoControl(handle, IOCTL_SCSI_PASS_THROUGH,
                buffer, (uint)totalBufferSize, buffer, (uint)totalBufferSize, out uint _, IntPtr.Zero);

        return !success || headerSize + payloadSize > buffer.Length
            ? null
            : ParseAtaSmartPayload(buffer, headerSize, payloadSize, defaultHealth);
    }

    internal static SmartTelemetry? QueryStorageDeviceTemperature(SafeFileHandle handle, string defaultHealth)
    {
        StoragePropertyQuery query = new()
        {
            PropertyId = StorageDeviceTemperatureProperty,
            QueryType = 0,
            AdditionalParameters = [0],
        };
        byte[] inBuffer = StructToBytes(query);
        byte[] outBuffer = new byte[128];

        bool success = DeviceIoControlOverride != null
            ? DeviceIoControlOverride(handle, IOCTL_STORAGE_QUERY_PROPERTY, inBuffer, outBuffer)
            : NativeMethods.DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY,
                inBuffer, (uint)inBuffer.Length, outBuffer, (uint)outBuffer.Length, out uint _, IntPtr.Zero);

        if (!success || outBuffer.Length < 28)
        {
            return null;
        }

        ushort infoCount = BitConverter.ToUInt16(outBuffer, 12);
        if (infoCount == 0)
        {
            return null;
        }

        short tempC = BitConverter.ToInt16(outBuffer, 26);
        return tempC is > 0 and < 120
            ? new SmartTelemetry(defaultHealth, tempC, null, null, null)
            : null;
    }

    internal static Func<int, byte[]?>? WmiAtaSmartOverride { get; set; }

    internal static SmartTelemetry? QueryWmiAtaSmart(int diskIndex, string defaultHealth)
    {
        if (WmiAtaSmartOverride is not null)
        {
            byte[]? overridden = WmiAtaSmartOverride(diskIndex);
            return overridden is { Length: >= 362 }
                ? ParseAtaSmartPayload(overridden, 0, overridden.Length, defaultHealth)
                : null;
        }

        try
        {
            string? pnpPrefix = null;
            using (ManagementObjectSearcher diskSearcher = new(
                $"SELECT PNPDeviceID FROM Win32_DiskDrive WHERE Index = {diskIndex}"))
            {
                using ManagementObjectCollection diskColl = diskSearcher.Get();
                using ManagementBaseObject? firstDisk = diskColl.Cast<ManagementBaseObject>().FirstOrDefault();
                pnpPrefix = firstDisk?["PNPDeviceID"]?.ToString();
            }

            if (string.IsNullOrEmpty(pnpPrefix))
            {
                return null;
            }

            using ManagementObjectSearcher smartSearcher = new(
                @"root\wmi",
                "SELECT InstanceName, VendorSpecific FROM MSStorageDriver_ATAPISmartData");
            using ManagementObjectCollection smartColl = smartSearcher.Get();
            foreach (ManagementBaseObject mo in smartColl)
            {
                using (mo)
                {
                    string instanceName = mo["InstanceName"]?.ToString() ?? string.Empty;
                    if (!instanceName.StartsWith(pnpPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (mo["VendorSpecific"] is byte[] vendorSpecific && vendorSpecific.Length >= 362)
                    {
                        return ParseAtaSmartPayload(vendorSpecific, 0, vendorSpecific.Length, defaultHealth);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, $"WMI MSStorageDriver_ATAPISmartData query failed for disk {diskIndex}");
        }

        return null;
    }

    internal static Func<int, int?>? WmiReliabilityTempOverride { get; set; }

    internal static SmartTelemetry? QueryMsftStorageReliabilityTemperature(int diskIndex, string defaultHealth)
    {
        if (WmiReliabilityTempOverride is not null)
        {
            int? overriddenTemp = WmiReliabilityTempOverride(diskIndex);
            return overriddenTemp is > 0 and < 120
                ? new SmartTelemetry(defaultHealth, overriddenTemp, null, null, null)
                : null;
        }

        try
        {
            string devIdStr = diskIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
            using ManagementObjectSearcher searcher = new(
                @"root\Microsoft\Windows\Storage",
                $"SELECT DeviceId, Temperature FROM MSFT_StorageReliabilityCounter WHERE DeviceId = '{devIdStr}'");
            using ManagementObjectCollection coll = searcher.Get();
            using ManagementBaseObject? first = coll.Cast<ManagementBaseObject>().FirstOrDefault();
            if (first?["Temperature"] is { } rawTemp)
            {
                int tempC = Convert.ToInt32(rawTemp, System.Globalization.CultureInfo.InvariantCulture);
                if (tempC is > 0 and < 120)
                {
                    return new SmartTelemetry(defaultHealth, tempC, null, null, null);
                }
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, $"WMI MSFT_StorageReliabilityCounter query failed for disk {diskIndex}");
        }

        return null;
    }

    private struct AtaSmartAccumulator(string health)
    {
        public int? TempC;
        public int? Life;
        public double? WrittenTb;
        public double? ReadTb;
        public string Health = health;
    }

    private static SmartTelemetry? ParseAtaSmartPayload(byte[] outBuffer, int payload, int payloadSize, string defaultHealth)
    {
        AtaSmartAccumulator acc = new(defaultHealth);

        for (int i = payload + 2; i + 12 <= payload + payloadSize && i < payload + 362; i += 12)
        {
            byte id = outBuffer[i];
            if (id == 0)
            {
                continue;
            }

            byte normValue = outBuffer[i + 3];
            ulong raw = ReadAtaRawValue(outBuffer, i + 5);
            ApplyAtaSmartAttribute(id, normValue, raw, ref acc);
        }

        return acc.TempC != null || acc.Life != null || acc.WrittenTb != null || acc.ReadTb != null
            ? new SmartTelemetry(acc.Health, acc.TempC, acc.Life, acc.WrittenTb, acc.ReadTb)
            : null;
    }

    private static ulong ReadAtaRawValue(byte[] outBuffer, int offset)
    {
        ulong raw = 0;
        for (int b = 0; b < 6; b++)
        {
            raw |= ((ulong)outBuffer[offset + b]) << (b * 8);
        }
        return raw;
    }

    private static void ApplyAtaSmartAttribute(byte id, byte normValue, ulong raw, ref AtaSmartAccumulator acc)
    {
        switch (id)
        {
            case 194 or 190 when acc.TempC == null:
                int t = (int)(raw & 0xFF);
                if (t is > 0 and < 120)
                {
                    acc.TempC = t;
                }

                break;
            case 231 or 202 or 232 when acc.Life == null:
                acc.Life = Math.Clamp((int)normValue, 0, 100);
                break;
            case 241 when acc.WrittenTb == null:
                acc.WrittenTb = Math.Round(raw * 512.0 / (1024.0 * 1024.0 * 1024.0 * 1024.0), 1);
                break;
            case 242 when acc.ReadTb == null:
                acc.ReadTb = Math.Round(raw * 512.0 / (1024.0 * 1024.0 * 1024.0 * 1024.0), 1);
                break;
            case 5 when raw > 10:
                acc.Health = "Warning";
                break;
        }
    }

    // Marshal helpers
    private static byte[] StructToBytes<T>(T obj) where T : struct
    {
        int size = Marshal.SizeOf<T>();
        byte[] buf = new byte[size];
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(obj, ptr, false);
            Marshal.Copy(ptr, buf, 0, size);
            return buf;
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    private static T BytesToStruct<T>(byte[] buf) where T : struct
    {
        int size = Marshal.SizeOf<T>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(buf, 0, ptr, size);
            return Marshal.PtrToStructure<T>(ptr);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    // IOCTL structs
    [StructLayout(LayoutKind.Sequential)]
    private struct StoragePropertyQuery
    {
        public uint PropertyId;
        public uint QueryType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 1)]
        public byte[] AdditionalParameters;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StorageAdapterDescriptor
    {
        public uint Version;
        public uint Size;
        public uint MaximumTransferLength;
        public uint MaximumPhysicalPages;
        public uint AlignmentMask;
        public byte AdapterUsesPio;
        public byte AdapterScansDown;
        public byte CommandQueueing;
        public byte AccelatedTransfer;
        public uint BusType;
        public uint BusMajorVersion;
        public uint BusMinorVersion;
        public uint SrbType;
        public uint AddressType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AtaPassThroughEx
    {
        public ushort Length;
        public ushort AtaFlags;
        public byte PathId;
        public byte TargetId;
        public byte Lun;
        public byte ReservedAsUchar;
        public uint DataTransferLength;
        public uint TimeOutValue;
        public uint ReservedAsUlong;
        public nuint DataBufferOffset;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] PreviousTaskFile;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] CurrentTaskFile;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct SendCmdInParams
    {
        public uint cBufferSize;
        public byte bFeaturesReg;
        public byte bSectorCountReg;
        public byte bSectorNumberReg;
        public byte bCylLowReg;
        public byte bCylHighReg;
        public byte bDriveHeadReg;
        public byte bCommandReg;
        public byte bReservedCommand;
        public byte bDriveNumber;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public byte[] bReserved;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public uint[] dwReserved;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 1)]
        public byte[] bBuffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScsiPassThrough
    {
        public ushort Length;
        public byte ScsiStatus;
        public byte PathId;
        public byte TargetId;
        public byte Lun;
        public byte CdbLength;
        public byte SenseInfoLength;
        public byte DataIn;
        public uint DataTransferLength;
        public uint TimeOutValue;
        public nuint DataBufferOffset;
        public uint SenseInfoOffset;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] Cdb;
    }

    internal static string? SystemVolumePathOverride { get; set; }
    internal static Func<string, SafeFileHandle>? CreateFileOverride { get; set; }
    internal static Func<SafeFileHandle, uint, byte[], byte[], bool>? DeviceIoControlOverride { get; set; }

    private static int? GetBootDriveIndex()
    {
        try
        {
            string? systemDrive = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrEmpty(systemDrive))
            {
                return null;
            }

            string volumePath = SystemVolumePathOverride ?? (@"\\.\" + systemDrive.TrimEnd('\\'));
            using SafeFileHandle? hVolume = CreateFileOverride != null
                ? CreateFileOverride(volumePath)
                : NativeMethods.CreateFile(volumePath,
                    0, NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                    IntPtr.Zero, NativeMethods.OPEN_EXISTING, 0, IntPtr.Zero);
            if (hVolume is null || hVolume.IsInvalid)
            {
                Diagnostics.Log.Error("Could not open system volume to determine boot drive index");
            }
            else
            {
                byte[] extents = new byte[32];
                bool ioctlSuccess = DeviceIoControlOverride != null
                    ? DeviceIoControlOverride(hVolume, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, [], extents)
                    : NativeMethods.DeviceIoControl(hVolume, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS,
                        null, 0, extents, 32, out uint _, IntPtr.Zero);
                if (ioctlSuccess)
                {
                    int diskNumber = BitConverter.ToInt32(extents, 8);
                    return diskNumber;
                }
                else
                {
                    Diagnostics.Log.Error("Failed to query volume disk extents via IOCTL");
                }
            }
        }
        catch (Exception ex) { Diagnostics.Log.Error(ex, "Failed to determine boot drive index via volume extents"); }

        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT DiskIndex FROM Win32_DiskPartition WHERE Bootable = TRUE");
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject mo in results)
            {
                using (mo)
                {
                    object di = mo["DiskIndex"];
                    if (di is int idx)
                    {
                        return idx;
                    }
                }
            }
        }
        catch (Exception ex) { Diagnostics.Log.Error(ex, "Failed to determine boot drive index via WMI disk partition"); }
        return null;
    }
}