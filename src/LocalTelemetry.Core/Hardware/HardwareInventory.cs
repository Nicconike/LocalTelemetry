using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Diagnostics;

namespace LocalTelemetry.Core.Hardware;

/// <summary>Cached static disk specification stored in <c>hardware_state.json</c>.</summary>
public sealed record CachedDiskSpec(
    string Model,
    string Vendor,
    string BusType,
    string MediaType,
    string DisplayType,
    string FormattedSize,
    long? SizeBytes,
    int DiskIndex,
    bool IsBootDrive);

/// <summary>Cached GPU specification and power limit stored in <c>hardware_state.json</c>.</summary>
public sealed record CachedGpuSpec(
    string Name,
    string Vendor,
    bool Dedicated,
    string? VramGb,
    string? Driver,
    string? TdpW);

/// <summary>
/// Persisted hardware configuration model stored in <c>hardware_state.json</c>.
/// </summary>
public sealed class HardwareState
{
    /// <summary>Deterministic hash of detected hardware components.</summary>
    public string Fingerprint { get; set; } = string.Empty;
    /// <summary>UTC timestamp of the last hardware inventory scan.</summary>
    public DateTime LastDetectedUtc { get; set; }
    /// <summary>System manufacturer and model name.</summary>
    public string SystemModel { get; set; } = string.Empty;
    /// <summary>Raw system product/model label.</summary>
    public string? SystemModelName { get; set; }
    /// <summary>Windows OS edition and build version.</summary>
    public string OsVersion { get; set; } = string.Empty;
    /// <summary>Detected chassis form factor (e.g., Desktop or Laptop).</summary>
    public string FormFactor { get; set; } = string.Empty;
    /// <summary>Motherboard manufacturer and product name.</summary>
    public string Motherboard { get; set; } = string.Empty;
    /// <summary>Motherboard manufacturer name.</summary>
    public string? MotherboardMfr { get; set; }
    /// <summary>Motherboard product model name.</summary>
    public string? MotherboardModel { get; set; }
    /// <summary>Motherboard hardware revision.</summary>
    public string? MotherboardVersion { get; set; }
    /// <summary>Motherboard serial number.</summary>
    public string? MotherboardSerial { get; set; }
    /// <summary>BIOS/UEFI firmware version string.</summary>
    public string? BiosVersion { get; set; }
    /// <summary>Whether the system booted in UEFI mode.</summary>
    public bool? BiosUefi { get; set; }
    /// <summary>CPU model and topology summary.</summary>
    public string Processor { get; set; } = string.Empty;
    /// <summary>CPU display name.</summary>
    public string? CpuName { get; set; }
    /// <summary>CPU vendor identifier.</summary>
    public string? CpuVendor { get; set; }
    /// <summary>Physical CPU core count.</summary>
    public int? CpuCores { get; set; }
    /// <summary>Logical CPU thread count.</summary>
    public int? CpuThreads { get; set; }
    /// <summary>CPU base clock in MHz.</summary>
    public int? CpuBaseSpeedMhz { get; set; }
    /// <summary>CPU max boost clock in MHz.</summary>
    public int? CpuMaxSpeedMhz { get; set; }
    /// <summary>CPU socket designation.</summary>
    public string? CpuSocket { get; set; }
    /// <summary>List of detected GPU adapter descriptions.</summary>
    public List<string> Graphics { get; set; } = [];
    /// <summary>Structured GPU details including cached TGP/Max TGP.</summary>
    public List<CachedGpuSpec>? GpuDetails { get; set; }
    /// <summary>List of detected storage drive descriptions.</summary>
    public List<string> Storage { get; set; } = [];
    /// <summary>Cached static disk metadata.</summary>
    public List<CachedDiskSpec>? StaticDisks { get; set; }
    /// <summary>Installed physical memory summary.</summary>
    public string Memory { get; set; } = string.Empty;
    /// <summary>Installed physical RAM in GB.</summary>
    public double? InstalledRamGb { get; set; }
    /// <summary>Total physical RAM in bytes.</summary>
    public long? RamTotalBytes { get; set; }
    /// <summary>Memory type label (e.g., DDR5).</summary>
    public string? RamType { get; set; }
    /// <summary>Memory module manufacturer.</summary>
    public string? RamMfr { get; set; }
    /// <summary>Configured memory speed label.</summary>
    public string? RamSpeed { get; set; }
    /// <summary>Number of populated memory DIMM slots.</summary>
    public int? RamSlots { get; set; }
    /// <summary>Detailed per-slot RAM module metadata.</summary>
    public List<Dictionary<string, object?>>? RamModules { get; set; }
    /// <summary>Detected network adapter names.</summary>
    public List<string>? Nics { get; set; }
    /// <summary>Detected battery summary, if present.</summary>
    public string Battery { get; set; } = string.Empty;
    /// <summary>Cached CPU TDP in watts, persisted once on first detection.</summary>
    public int? CpuTdpWatts { get; set; }
    /// <summary>Cached CPU Max Turbo Power (PL2) in watts, persisted once on first detection.</summary>
    public int? CpuPl2Watts { get; set; }
    /// <summary>Cached discrete GPU base TGP/TDP in watts, persisted once on first detection.</summary>
    public float? GpuTdpWatts { get; set; }
    /// <summary>Cached discrete GPU maximum graphics power (with Dynamic Boost) in watts.</summary>
    public float? GpuMaxTdpWatts { get; set; }
}

/// <summary>
/// Discovers and logs system hardware components. Emits condensed summary logging when
/// the hardware fingerprint matches the cached state, or full component logging when
/// changes are detected or on first run.
/// </summary>
[SupportedOSPlatform("windows")]
public static class HardwareInventory
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Evaluates hardware configuration, compares against <see cref="AppSettings.HardwareStatePath"/>,
    /// logs the result (condensed if unchanged, delta if changed, full on first-run), and updates the cached state file.
    /// </summary>
    public static HardwareState LogHardwareConfiguration(
        ISystemInfo sysInfo,
        string? stateFilePath = null,
        bool forceFull = false)
    {
        stateFilePath ??= AppSettings.HardwareStatePath;
        HardwareState? previousState = ReadPreviousState(stateFilePath);

        (string? systemLine, string? osVersion, string? formFactor) = BuildSystemInfo(sysInfo);
        string motherboardLine = BuildMotherboardInfo(sysInfo);
        string processorLine = BuildProcessorInfo(sysInfo);
        List<string> gpuLines = BuildGpuInfo(sysInfo, previousState);
        (List<string>? diskLines, string? primaryDiskType, int diskCount) = BuildStorageInfo(sysInfo);
        string memoryLine = BuildMemoryInfo(sysInfo);
        (string? batteryLine, string? batteryFingerprint) = BuildBatteryInfo(sysInfo);

        // Deterministic fingerprint (uses static battery design identity so dynamic wear/recalibration does not cause spurious hardware re-detection)
        string rawFingerprintData = $"{systemLine}|{osVersion}|{formFactor}|{motherboardLine}|{processorLine}|{string.Join(";", gpuLines)}|{string.Join(";", diskLines)}|{memoryLine}|{batteryFingerprint}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawFingerprintData));
        string fingerprint = Convert.ToHexString(hash);

        HardwareState currentState = BuildCurrentState(
            sysInfo,
            previousState,
            fingerprint,
            systemLine,
            osVersion,
            formFactor,
            motherboardLine,
            processorLine,
            gpuLines,
            diskLines,
            memoryLine,
            batteryLine);

        bool unchanged = !forceFull
            && previousState is not null
            && string.Equals(previousState.Fingerprint, fingerprint, StringComparison.Ordinal);

        if (unchanged)
        {
            Log.Info("Hardware configuration unchanged");
            currentState.LastDetectedUtc = DateTime.UtcNow;
            SaveStateQuietly(stateFilePath, currentState);
            return currentState;
        }

        if (previousState is not null && !forceFull)
        {
            LogHardwareDelta(previousState, currentState, primaryDiskType, diskCount);
        }
        else
        {
            HardwareLogDetails logDetails = new(
                systemLine,
                osVersion,
                formFactor,
                motherboardLine,
                processorLine,
                gpuLines,
                diskLines,
                primaryDiskType,
                diskCount,
                memoryLine,
                batteryLine);
            LogFullHardwareDetails(logDetails);
        }

        SaveStateQuietly(stateFilePath, currentState);
        return currentState;
    }

    private static (string SystemLine, string OsVersion, string FormFactor) BuildSystemInfo(ISystemInfo sysInfo)
    {
        string sysModel = sysInfo.GetSystemModel();
        string sysModelStr = !string.IsNullOrWhiteSpace(sysModel) && sysModel != "System Product Name" ? $" ({sysModel})" : "";
        string osVersion = sysInfo.GetOsDisplayVersion();
        string formFactor = sysInfo.GetSystemTypeLabel();
        string systemLine = $"{Environment.MachineName}{sysModelStr}";
        return (systemLine, osVersion, formFactor);
    }

    private static string BuildMotherboardInfo(ISystemInfo sysInfo)
    {
        string mbMfr = sysInfo.GetMotherboardManufacturer();
        string mbProd = sysInfo.GetMotherboardProductName();
        string mbVer = sysInfo.GetMotherboardVersion();
        string biosVer = sysInfo.GetBiosVersion();
        bool isUefi = sysInfo.GetBiosIsUefi();
        List<string> mbParts = [];
        if (!string.IsNullOrWhiteSpace(mbVer) && mbVer != "Default string")
        {
            mbParts.Add($"version {mbVer}");
        }

        if (!string.IsNullOrWhiteSpace(biosVer))
        {
            mbParts.Add($"BIOS {biosVer}{(isUefi ? " [UEFI]" : "")}");
        }

        string mbDetails = mbParts.Count > 0 ? $" ({string.Join(", ", mbParts)})" : "";
        return $"{mbMfr} {mbProd}{mbDetails}".Trim();
    }

    private static string BuildProcessorInfo(ISystemInfo sysInfo)
    {
        string cpuName = sysInfo.GetCpuName();
        List<string> cpuParts =
        [
            $"{sysInfo.GetCpuCoreCount()} Cores",
            $"{sysInfo.GetCpuThreadCount()} Threads"
        ];
        int baseMhz = sysInfo.GetCpuBaseSpeedMhz();
        int maxMhz = sysInfo.GetCpuMaxSpeedMhz();
        if (baseMhz > 0)
        {
            cpuParts.Add($"base {baseMhz} MHz");
        }

        if (maxMhz > 0 && maxMhz > baseMhz)
        {
            cpuParts.Add($"max {maxMhz} MHz");
        }

        string socket = sysInfo.GetCpuSocket();
        if (!string.IsNullOrWhiteSpace(socket) && socket != "Unknown")
        {
            cpuParts.Add($"socket {socket}");
        }

        return $"{cpuName} ({string.Join(", ", cpuParts)})";
    }

    private static List<string> BuildGpuInfo(ISystemInfo sysInfo, HardwareState? previousState)
    {
        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[] gpuList = sysInfo.GetGpus();
        List<string> gpuLines = [];
        if (gpuList != null)
        {
            foreach ((string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion) g in gpuList)
            {
                gpuLines.Add(FormatGpuLine(g));
            }
        }

        AppendPreservedDedicatedGpus(gpuLines, previousState);
        return gpuLines;
    }

    private static string FormatGpuLine((string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion) g)
    {
        List<string> parts =
        [
            g.IsDedicated ? "Dedicated" : "Integrated"
        ];
        if (g.VramBytes is > 0)
        {
            double vramGb = g.VramBytes.Value / (1024.0 * 1024.0 * 1024.0);
            string vramStr = vramGb >= 1.0 ? $"{Math.Round(vramGb)} GB" : $"{Math.Round(g.VramBytes.Value / (1024.0 * 1024.0))} MB";
            parts.Add($"VRAM {vramStr}");
        }
        if (!string.IsNullOrWhiteSpace(g.DriverVersion))
        {
            parts.Add($"driver {g.DriverVersion}");
        }
        return $"{g.Name} ({string.Join(", ", parts)})";
    }

    private static void AppendPreservedDedicatedGpus(List<string> gpuLines, HardwareState? previousState)
    {
        // If no dedicated GPU was detected in current active enumeration, but a dedicated GPU was previously recorded,
        // preserve the dedicated GPU (e.g. laptop dGPU asleep in D3cold power state).
        if (gpuLines.Any(line => line.Contains("(Dedicated", StringComparison.OrdinalIgnoreCase))
            || previousState?.Graphics == null)
        {
            return;
        }

        gpuLines.AddRange(previousState.Graphics.Where(prevGpu =>
            prevGpu.Contains("(Dedicated", StringComparison.OrdinalIgnoreCase) && !gpuLines.Contains(prevGpu)));
    }

    private static (List<string> DiskLines, string PrimaryDiskType, int DiskCount) BuildStorageInfo(ISystemInfo sysInfo)
    {
        List<DiskInfo> diskInfos = sysInfo.GetAllDisks();
        List<string> diskLines = [];
        string primaryDiskType = diskInfos.Count > 0 ? (diskInfos[0].DisplayType ?? diskInfos[0].BusType ?? "DISK") : "DISK";
        for (int i = 0; i < diskInfos.Count; i++)
        {
            DiskInfo d = diskInfos[i];
            List<string> parts = [];
            string typeStr = !string.IsNullOrWhiteSpace(d.DisplayType) ? d.DisplayType : d.BusType;
            if (!string.IsNullOrWhiteSpace(typeStr))
            {
                parts.Add(typeStr);
            }

            if (!string.IsNullOrWhiteSpace(d.FormattedSize))
            {
                parts.Add(d.FormattedSize);
            }

            if (d.IsBootDrive)
            {
                parts.Add("Boot Drive");
            }

            string details = parts.Count > 0 ? $" ({string.Join(", ", parts)})" : "";
            diskLines.Add($"Drive {i + 1} - {d.Model}{details}");
        }
        return (diskLines, primaryDiskType, diskInfos.Count);
    }

    private static string BuildMemoryInfo(ISystemInfo sysInfo)
    {
        double installedGb = sysInfo.GetInstalledRamGb();
        string ramType = sysInfo.GetRamType();
        string ramSpeed = sysInfo.GetRamSpeed();
        int ramSlots = sysInfo.GetRamModuleCount();
        List<string> ramParts = [];
        if (!string.IsNullOrWhiteSpace(ramType) && ramType != "Unknown")
        {
            ramParts.Add($"type {ramType}");
        }

        if (!string.IsNullOrWhiteSpace(ramSpeed) && ramSpeed != "0" && ramSpeed != "Unknown")
        {
            string speedFormatted = (ramSpeed.Contains("MT/s", StringComparison.OrdinalIgnoreCase) || ramSpeed.Contains("MHz", StringComparison.OrdinalIgnoreCase))
                ? ramSpeed
                : $"{ramSpeed} MHz";
            ramParts.Add($"speed {speedFormatted}");
        }
        if (ramSlots > 0)
        {
            ramParts.Add($"{ramSlots} modules");
        }

        string ramDetails = ramParts.Count > 0 ? $" ({string.Join(", ", ramParts)})" : "";

        NativeMethods.MemoryStatusEx memStatus = new() { dwLength = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>() };
        if (NativeMethods.GlobalMemoryStatusEx(ref memStatus) && memStatus.ullTotalPhys > 0)
        {
            double usableGb = memStatus.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
            return $"{installedGb:F1} GB installed, {usableGb:F1} GB usable{ramDetails}";
        }
        return $"{installedGb:F1} GB installed{ramDetails}";
    }

    private static (string BatteryLine, string BatteryFingerprint) BuildBatteryInfo(ISystemInfo sysInfo)
    {
        if (!sysInfo.HasBattery())
        {
            const string none = "None (AC Mains / Desktop)";
            return (none, none);
        }

        List<string> bParts = [];
        string mfr = sysInfo.GetBatteryManufacturer();
        string name = sysInfo.GetBatteryDeviceName();
        string design = sysInfo.GetBatteryDesignCapacity();
        string full = sysInfo.GetBatteryFullChargedCapacity();
        string identity = $"{mfr} {name}".Trim();
        if (string.IsNullOrEmpty(identity))
        {
            identity = "Standard Battery";
        }

        if (!string.IsNullOrEmpty(design))
        {
            bParts.Add($"design capacity {design}");
        }

        if (!string.IsNullOrEmpty(full))
        {
            bParts.Add($"full charge {full}");
        }

        int cycles = sysInfo.GetBatteryCycleCount();
        if (cycles > 0)
        {
            bParts.Add($"{cycles} cycles");
        }

        double health = sysInfo.GetBatteryHealthPct();
        if (health > 0)
        {
            bParts.Add($"health {health:F1}%");
        }

        string capInfo = bParts.Count > 0 ? $" ({string.Join(", ", bParts)})" : "";
        string batteryLine = $"{identity}{capInfo}";
        string batteryFingerprint = !string.IsNullOrEmpty(design) ? $"{identity} (design capacity {design})" : identity;
        return (batteryLine, batteryFingerprint);
    }

    /// <summary>Reads the cached <see cref="HardwareState"/> from <c>hardware_state.json</c> if present.</summary>
    public static HardwareState? ReadPreviousState(string? stateFilePath = null)
    {
        stateFilePath ??= AppSettings.HardwareStatePath;
        if (string.IsNullOrEmpty(stateFilePath) || !File.Exists(stateFilePath))
        {
            return null;
        }

        try
        {
            string json = File.ReadAllText(stateFilePath);
            return JsonSerializer.Deserialize<HardwareState>(json, JsonOpts);
        }
        catch (Exception ex)
        {
            Log.Warn(ex, "Failed to read cached hardware state");
            return null;
        }
    }

    private sealed record HardwareLogDetails(
        string SystemLine,
        string OsVersion,
        string FormFactor,
        string MotherboardLine,
        string ProcessorLine,
        List<string> GpuLines,
        List<string> DiskLines,
        string PrimaryDiskType,
        int DiskCount,
        string MemoryLine,
        string BatteryLine);

    private static void LogHardwareDelta(HardwareState prev, HardwareState curr, string primaryDiskType, int diskCount)
    {
        StringBuilder sb = new();
        sb.AppendLine("Hardware change detected:");

        if (!string.Equals(prev.SystemModel, curr.SystemModel, StringComparison.Ordinal)
            || !string.Equals(prev.OsVersion, curr.OsVersion, StringComparison.Ordinal)
            || !string.Equals(prev.FormFactor, curr.FormFactor, StringComparison.Ordinal))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  System: {curr.SystemModel}, OS {curr.OsVersion}, form factor {curr.FormFactor}");
        }

        if (!string.Equals(prev.Motherboard, curr.Motherboard, StringComparison.Ordinal))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Motherboard: {curr.Motherboard}");
        }

        if (!string.Equals(prev.Processor, curr.Processor, StringComparison.Ordinal))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Processor: {curr.Processor}");
        }

        if (!prev.Graphics.SequenceEqual(curr.Graphics))
        {
            foreach (string gpu in curr.Graphics)
            {
                sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Graphics: {gpu}");
            }
        }

        if (!prev.Storage.SequenceEqual(curr.Storage))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Storage: {diskCount} physical drive(s), primary {primaryDiskType}");
            foreach (string disk in curr.Storage)
            {
                sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"    {disk}");
            }
        }

        if (!string.Equals(prev.Memory, curr.Memory, StringComparison.Ordinal))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Memory: {curr.Memory}");
        }

        if (!string.Equals(prev.Battery, curr.Battery, StringComparison.Ordinal)
            && !curr.Battery.StartsWith("None", StringComparison.OrdinalIgnoreCase))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Battery: {curr.Battery}");
        }

        Log.Info(sb.ToString().TrimEnd());
    }

    private static void LogFullHardwareDetails(HardwareLogDetails details)
    {
        StringBuilder sb = new();
        sb.AppendLine("Hardware configuration detected:");
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  System: {details.SystemLine}, OS {details.OsVersion}, form factor {details.FormFactor}");
        if (!string.IsNullOrWhiteSpace(details.MotherboardLine))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Motherboard: {details.MotherboardLine}");
        }
        if (!string.IsNullOrWhiteSpace(details.ProcessorLine))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Processor: {details.ProcessorLine}");
        }
        foreach (string gpu in details.GpuLines)
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Graphics: {gpu}");
        }
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Storage: {details.DiskCount} physical drive(s), primary {details.PrimaryDiskType}");
        foreach (string disk in details.DiskLines)
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"    {disk}");
        }
        if (!string.IsNullOrWhiteSpace(details.MemoryLine))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Memory: {details.MemoryLine}");
        }
        if (!string.IsNullOrWhiteSpace(details.BatteryLine) && !details.BatteryLine.StartsWith("None", StringComparison.OrdinalIgnoreCase))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  Battery: {details.BatteryLine}");
        }

        Log.Info(sb.ToString().TrimEnd());
    }

    /// <summary>Loads cached CPU TDP/PL2 and GPU TGP/Max limits from <c>hardware_state.json</c>.</summary>
    public static (int? CpuTdpWatts, int? CpuPl2Watts, float? GpuTdpWatts, float? GpuMaxTdpWatts) LoadCachedPowerLimits(string stateFilePath)
    {
        HardwareState? state = ReadPreviousState(stateFilePath);
        return (state?.CpuTdpWatts, state?.CpuPl2Watts, state?.GpuTdpWatts, state?.GpuMaxTdpWatts);
    }

    /// <summary>Persists CPU TDP/PL2 and GPU TGP/Max limits into <c>hardware_state.json</c> once when not yet cached.</summary>
    public static void SaveCachedPowerLimitsIfMissing(
        string stateFilePath,
        int? cpuTdpWatts,
        int? cpuPl2Watts,
        float? gpuTdpWatts,
        float? gpuMaxTdpWatts)
    {
        if (string.IsNullOrEmpty(stateFilePath))
        {
            return;
        }

        HardwareState? state = ReadPreviousState(stateFilePath);
        if (state is null)
        {
            return;
        }

        bool changed = false;
        if ((!state.CpuTdpWatts.HasValue || state.CpuTdpWatts.Value <= 0) && cpuTdpWatts > 0)
        {
            state.CpuTdpWatts = cpuTdpWatts;
            changed = true;
        }

        if ((!state.CpuPl2Watts.HasValue || state.CpuPl2Watts.Value <= 0) && cpuPl2Watts > 0)
        {
            state.CpuPl2Watts = cpuPl2Watts;
            changed = true;
        }

        if ((!state.GpuTdpWatts.HasValue || state.GpuTdpWatts.Value <= 0) && gpuTdpWatts > 0)
        {
            state.GpuTdpWatts = gpuTdpWatts;
            changed = true;
        }

        if ((!state.GpuMaxTdpWatts.HasValue || state.GpuMaxTdpWatts.Value <= 0) && gpuMaxTdpWatts > 0)
        {
            state.GpuMaxTdpWatts = gpuMaxTdpWatts;
            changed = true;
        }

        if (changed)
        {
            SaveStateQuietly(stateFilePath, state);
        }
    }

    /// <summary>Persists structured GPU details (including TGP) into <c>hardware_state.json</c> when missing.</summary>
    public static void SaveCachedGpuDetailsIfMissing(string stateFilePath, List<CachedGpuSpec> gpuDetails)
    {
        if (string.IsNullOrEmpty(stateFilePath) || gpuDetails.Count == 0)
        {
            return;
        }

        HardwareState? state = ReadPreviousState(stateFilePath);
        if (state is null)
        {
            return;
        }

        bool needsSave = state.GpuDetails is null || state.GpuDetails.Count == 0
            || state.GpuDetails.Any(existing => string.IsNullOrEmpty(existing.TdpW)
                && gpuDetails.Any(g => g.Name.Equals(existing.Name, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(g.TdpW)));

        if (!needsSave)
        {
            return;
        }

        state.GpuDetails = gpuDetails;
        SaveStateQuietly(stateFilePath, state);
    }

    private static HardwareState BuildCurrentState(
        ISystemInfo sysInfo,
        HardwareState? previousState,
        string fingerprint,
        string systemLine,
        string osVersion,
        string formFactor,
        string motherboardLine,
        string processorLine,
        List<string> gpuLines,
        List<string> diskLines,
        string memoryLine,
        string batteryLine)
    {
        List<DiskInfo>? rawDisks = sysInfo.GetAllDisks();
        List<CachedDiskSpec>? staticDisks = rawDisks?.Select(static d => new CachedDiskSpec(
            d.Model,
            d.Vendor,
            d.BusType,
            d.MediaType,
            d.DisplayType,
            d.FormattedSize,
            d.SizeBytes,
            d.DiskIndex,
            d.IsBootDrive)).ToList();

        (string Name, string Manufacturer)[]? rawNics = sysInfo.GetNics();
        List<string>? nics = rawNics?.Select(static n => n.Name).ToList();

        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[]? rawGpus = sysInfo.GetGpus();
        List<CachedGpuSpec>? gpuDetails = rawGpus?.Select(g =>
        {
            string? vramGb = g.VramBytes is > 0 ? $"{g.VramBytes.Value / (1024.0 * 1024.0 * 1024.0):F1}" : null;
            string? cachedTdp = previousState?.GpuDetails?
                .FirstOrDefault(p => p.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase))?.TdpW;
            return new CachedGpuSpec(g.Name, g.Vendor, g.IsDedicated, vramGb, g.DriverVersion, cachedTdp);
        }).ToList();

        return new HardwareState
        {
            Fingerprint = fingerprint,
            LastDetectedUtc = DateTime.UtcNow,
            SystemModel = systemLine,
            SystemModelName = sysInfo.GetSystemModel(),
            OsVersion = osVersion,
            FormFactor = formFactor,
            Motherboard = motherboardLine,
            MotherboardMfr = sysInfo.GetMotherboardManufacturer(),
            MotherboardModel = sysInfo.GetMotherboardProductName(),
            MotherboardVersion = sysInfo.GetMotherboardVersion(),
            MotherboardSerial = sysInfo.GetMotherboardSerial(),
            BiosVersion = sysInfo.GetBiosVersion(),
            BiosUefi = sysInfo.GetBiosIsUefi(),
            Processor = processorLine,
            CpuName = sysInfo.GetCpuName(),
            CpuVendor = sysInfo.GetCpuVendor(),
            CpuCores = sysInfo.GetCpuCoreCount(),
            CpuThreads = sysInfo.GetCpuThreadCount(),
            CpuBaseSpeedMhz = sysInfo.GetCpuBaseSpeedMhz(),
            CpuMaxSpeedMhz = sysInfo.GetCpuMaxSpeedMhz(),
            CpuSocket = sysInfo.GetCpuSocket(),
            Graphics = gpuLines,
            GpuDetails = gpuDetails,
            Storage = diskLines,
            StaticDisks = staticDisks,
            Memory = memoryLine,
            InstalledRamGb = sysInfo.GetInstalledRamGb(),
            RamTotalBytes = sysInfo.GetTotalRamBytes(),
            RamType = sysInfo.GetRamType(),
            RamMfr = sysInfo.GetRamManufacturer(),
            RamSpeed = sysInfo.GetRamSpeed(),
            RamSlots = sysInfo.GetRamModuleCount(),
            RamModules = sysInfo.GetRamModules(),
            Nics = nics,
            Battery = batteryLine,
            CpuTdpWatts = previousState?.CpuTdpWatts,
            CpuPl2Watts = previousState?.CpuPl2Watts,
            GpuTdpWatts = previousState?.GpuTdpWatts,
            GpuMaxTdpWatts = previousState?.GpuMaxTdpWatts,
        };
    }

    private static void SaveStateQuietly(string? path, HardwareState state)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(state, JsonOpts);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            Log.Warn(ex, "Failed to save hardware state");
        }
    }
}