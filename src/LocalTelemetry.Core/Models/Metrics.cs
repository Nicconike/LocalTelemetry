namespace LocalTelemetry.Core.Models;

/// <summary>
/// Central registry of all available telemetry metrics and their display formatting.
/// Defines metric ID constants, the AllMetrics registry and formatting helpers.
/// </summary>
public static class Metrics
{
    /// <summary>CPU usage percentage.</summary>
    public const string CpuPct = "cpu_pct";
    /// <summary>CPU temperature in Celsius.</summary>
    public const string CpuTemp = "cpu_temp";
    /// <summary>CPU effective frequency in GHz.</summary>
    public const string CpuFreq = "cpu_freq";
    /// <summary>CPU package power in watts.</summary>
    public const string CpuPower = "cpu_power";
    /// <summary>CPU fan speed in RPM.</summary>
    public const string CpuFan = "cpu_fan";
    /// <summary>RAM usage percentage.</summary>
    public const string RamPct = "ram_pct";
    /// <summary>RAM used in gigabytes.</summary>
    public const string RamUsed = "ram_used";
    /// <summary>GPU usage percentage.</summary>
    public const string GpuPct = "gpu_pct";
    /// <summary>GPU temperature in Celsius.</summary>
    public const string GpuTemp = "gpu_temp";
    /// <summary>GPU VRAM usage in megabytes.</summary>
    public const string GpuVram = "gpu_vram";
    /// <summary>GPU core clock in MHz.</summary>
    public const string GpuFreq = "gpu_freq";
    /// <summary>GPU power in watts.</summary>
    public const string GpuPower = "gpu_power";
    /// <summary>GPU fan speed in RPM or percentage.</summary>
    public const string GpuFan = "gpu_fan";
    /// <summary>Network download speed.</summary>
    public const string NetDown = "net_down";
    /// <summary>Network upload speed.</summary>
    public const string NetUp = "net_up";
    /// <summary>Cumulative total bytes transferred (down+up) since app start.</summary>
    public const string NetTotal = "net_total";
    /// <summary>Battery charge percentage.</summary>
    public const string BatteryPct = "battery_pct";
    /// <summary>Battery charge/discharge rate in watts.</summary>
    public const string BatteryRate = "battery_rate";

    /// <summary>Master list of all registered metric descriptors.</summary>
    public static readonly List<MetricDescriptor> AllMetrics =
    [
        new(CpuPct,   "CPU",  "CPU Usage",        "%",    "cpu"),
        new(CpuTemp,  "CPU",  "CPU Temp",          "°C",   "cpu"),
        new(CpuFreq,  "CPU",  "CPU Frequency",     "GHz",  "cpu"),
        new(CpuPower, "CPU",  "CPU Package Power", "W",    "cpu"),
        new(CpuFan,   "CPU",  "CPU Fan",           "RPM",  "cpu"),
        new(RamPct,   "RAM",  "RAM Usage",         "%",    "ram"),
        new(RamUsed,  "RAM",  "RAM Used",          "GB",   "ram"),
        new(GpuPct,   "GPU",  "GPU Usage",         "%",    "gpu"),
        new(GpuTemp,  "GPU",  "GPU Temp",          "°C",   "gpu"),
        new(GpuVram,  "GPU",  "GPU VRAM Usage",     "MB",   "gpu"),
        new(GpuFreq, "GPU",  "GPU Frequency",     "MHz",  "gpu"),
        new(GpuPower, "GPU",  "GPU Power",         "W",    "gpu"),
        new(GpuFan,   "GPU",  "GPU Fan",           "RPM",  "gpu"),
        new(NetDown,  "DOWN\u2193", "Download",             "",     "net"),
        new(NetUp,    "UP\u2191",   "Upload",               "",     "net"),
        new(NetTotal, "Total",     "Total Transferred",    "",     "net"),
        new(BatteryPct, "BAT", "Battery",      "%",    "battery"),
        new(BatteryRate, "BAT", "Charge Rate", "W",    "battery"),
    ];

    private static readonly Dictionary<string, MetricDescriptor> _allMetricsById = AllMetrics.ToDictionary(m => m.Id);

    /// <summary>Lookup dictionary by metric ID for fast O(1) access in render hot paths.</summary>
    public static IReadOnlyDictionary<string, MetricDescriptor> AllMetricsById => _allMetricsById;

    /// <summary>Registers or updates per-disk metric descriptors for a given disk index.</summary>
    /// <param name="id">Disk identifier (e.g. "disk0").</param>
    /// <param name="label">Display label (e.g. "NVMe 1" or "DISK0").</param>
    public static void RegisterDisk(string id, string label)
    {
        MetricDescriptor[] list =
        [
            new($"disk_{id}_read", label, $"{label} Read", "MB/s", "disk"),
            new($"disk_{id}_write", label, $"{label} Write", "MB/s", "disk"),
            new($"disk_{id}_temp", label, $"{label} Temp", "°C", "disk"),
        ];
        foreach (MetricDescriptor m in list)
        {
            if (_allMetricsById.TryGetValue(m.Id, out MetricDescriptor? existing))
            {
                int idx = AllMetrics.IndexOf(existing);
                if (idx >= 0)
                {
                    AllMetrics[idx] = m;
                }
            }
            else
            {
                AllMetrics.Add(m);
            }
            _allMetricsById[m.Id] = m;
        }
    }

    private static string FormatGpu(string id, TelemetrySnapshot s, bool useFahrenheit)
    {
        return id switch
        {
            GpuPct => $"{s.GpuUsagePct:F0}%",
            GpuTemp => Temp(s.GpuTempC, useFahrenheit),
            GpuVram => $"{s.GpuVramUsedMb:F0}MB",
            GpuFreq => s.GpuFreqMHz > 0 ? $"{s.GpuFreqMHz:F0}MHz" : "--",
            GpuPower => s.GpuPowerW > 0 ? $"{s.GpuPowerW:F0}W" : "--",
            GpuFan => FormatGpuFan(s),
            _ => "--",
        };
    }

    private static string FormatGpuFan(TelemetrySnapshot s)
    {
        return (s.GpuFanRpm > 0, s.GpuFanPct > 0) switch
        {
            (true, _) => $"{s.GpuFanRpm}RPM",
            (false, true) => $"{s.GpuFanPct}%",
            _ => "--",
        };
    }

    /// <summary>Formats a snapshot value for display based on metric ID.</summary>
    /// <param name="id">Metric identifier constant.</param>
    /// <param name="s">Telemetry snapshot to read values from.</param>
    /// <param name="useBits">If true, display network speeds in bits; otherwise bytes.</param>
    /// <param name="useFahrenheit">If true, display temperatures in Fahrenheit.</param>
    /// <returns>Formatted display string (e.g. "45%", "3.5GHz", "1.2GB/s").</returns>
    public static string Format(
        string id, TelemetrySnapshot s, bool useBits, bool useFahrenheit)
    {
        return id switch
        {
            CpuPct => $"{s.CpuUsagePct:F0}%",
            CpuTemp => Temp(s.CpuTempPackageC, useFahrenheit),
            CpuFreq => s.CpuFreqGhz > 0 ? $"{s.CpuFreqGhz:F2}GHz" : "--",
            CpuPower => s.CpuPackagePowerW > 0 ? $"{s.CpuPackagePowerW:F0}W" : "--",
            CpuFan => s.CpuFanRpm > 0 ? $"{s.CpuFanRpm}RPM" : "--",
            RamPct => $"{s.RamUsagePct:F0}%",
            RamUsed => $"{s.RamUsedGb:F1}GB",
            GpuPct or GpuTemp or GpuVram or GpuFreq or GpuPower or GpuFan => FormatGpu(id, s, useFahrenheit),
            NetDown => string.IsNullOrEmpty(s.NetInterfaceName) && s.NetDownBps == 0 ? "--" : Net(s.NetDownBps, useBits),
            NetUp => string.IsNullOrEmpty(s.NetInterfaceName) && s.NetUpBps == 0 ? "--" : Net(s.NetUpBps, useBits),
            NetTotal => FormatTotalBytes(s.NetTotalBytes),
            BatteryPct => s.BatteryPct > 0 ? $"{s.BatteryPct:F0}%" : "--",
            BatteryRate => FormatBatteryRate(s.BatteryPct, s.BatteryChargeRateW),
            _ => DiskValue(id, s, useFahrenheit),
        };
    }

    private static string FormatBatteryRate(float pct, float rateW)
    {
        if (pct <= 0)
        {
            return "--";
        }

        if (rateW == 0)
        {
            return "Full";
        }

        string sign = rateW > 0 ? "+" : "";
        return $"{sign}{rateW:F1}W";
    }

    private static string Temp(float c, bool f)
    {
        return TempString(c, f);
    }

    private static string Net(double bps, bool bits)
    {
        if (bits)
        {
            bps *= 8;
        }

        string u = bits ? "b" : "B";
        return bps switch
        {
            >= 1_000_000_000 => $"{bps / 1_000_000_000.0:F1}G{u}/s",
            >= 1_000_000 => $"{bps / 1_000_000.0:F1}M{u}/s",
            >= 1_000 => $"{bps / 1_000.0:F1}K{u}/s",
            _ => $"{bps:F0}{u}/s",
        };
    }

    private static string FormatTotalBytes(long bytes)
    {
        return bytes switch
        {
            >= 1_000_000_000_000 => $"{bytes / 1_000_000_000_000.0:F2}TB",
            >= 1_000_000_000 => $"{bytes / 1_000_000_000.0:F2}GB",
            >= 1_000_000 => $"{bytes / 1_000_000.0:F2}MB",
            >= 1_000 => $"{bytes / 1_000.0:F2}KB",
            _ => $"{bytes}B",
        };
    }

    private static string DiskValue(string id, TelemetrySnapshot s, bool useFahrenheit)
    {
        int last = id.LastIndexOf('_');
        if (last is < 0 or < 5)
        {
            return "--";
        }

        string aspect = id[(last + 1)..];
        string rawId = id[5..last];
        DiskSnapshot? disk = null;
        for (int i = 0; i < s.Disks.Count; i++)
        {
            if (s.Disks[i].Id == rawId) { disk = s.Disks[i]; break; }
        }
        if (disk is null)
        {
            return "--";
        }

        if (aspect == "temp")
        {
            return disk.TemperatureC.HasValue ? Temp(disk.TemperatureC.Value, useFahrenheit) : "--";
        }
        float mbps = aspect switch
        {
            "read" => disk.ReadMBps,
            "write" => disk.WriteMBps,
            _ => 0,
        };
        return FormatRate(mbps);
    }

    private static string FormatRate(float mbps)
    {
        return mbps switch
        {
            >= 1000 => $"{mbps / 1000.0:F1}GB/s",
            >= 1 => $"{mbps:F1}MB/s",
            _ => $"{mbps * 1000.0:F0}KB/s",
        };
    }

    /// <summary>
    /// Returns the widest string <see cref="Format"/> can ever emit for a metric ID,
    /// so callers can reserve exact layout space (no ad-hoc padding needed).
    /// Mirrors every <see cref="Format"/> branch, including the <c>useBits</c>/<c>useFahrenheit</c>
    /// variants.
    /// </summary>
    /// <param name="id">Metric identifier constant or <c>disk_*</c> ID.</param>
    /// <param name="useBits">If true, reserve for network speeds in bits; otherwise bytes.</param>
    /// <param name="useFahrenheit">If true, reserve for Fahrenheit temperatures; otherwise Celsius.</param>
    /// <returns>The maximum-width formatted string for the metric.</returns>
    public static string WidestValueString(string id, bool useBits, bool useFahrenheit)
    {
        return id switch
        {
            CpuPct or RamPct or GpuPct or BatteryPct => "100%",
            CpuTemp or GpuTemp => useFahrenheit ? "212°F" : "100°C",
            CpuFreq => "9.99GHz",
            CpuPower or GpuPower => "999W",
            RamUsed => "999.9GB",
            GpuVram => "65535MB",
            GpuFreq => "9999MHz",
            NetDown or NetUp => useBits ? "9999.9Gb/s" : "999.9GB/s",
            NetTotal => "999.99TB",
            BatteryRate => "+999.9W",
            _ when id.StartsWith("disk_", StringComparison.Ordinal) && id.EndsWith("_temp", StringComparison.Ordinal) => useFahrenheit ? "212°F" : "100°C",
            _ when id.StartsWith("disk_", StringComparison.Ordinal) => "999.9GB/s",
            _ => "9999",
        };
    }

    /// <summary>Formats a temperature value for display.</summary>
    /// <param name="c">Temperature in Celsius.</param>
    /// <param name="f">If true, convert to Fahrenheit.</param>
    /// <returns>Formatted string (e.g. "45°C" or "113°F") or "--" if unavailable.</returns>
    public static string TempString(float c, bool f)
    {
        return (c <= 0, f) switch
        {
            (true, _) => "--",
            (false, true) => $"{c * 1.8f + 32f:F0}°F",
            (false, false) => $"{c:F0}°C",
        };
    }
}