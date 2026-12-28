using System.Runtime.Versioning;

namespace LocalTelemetry.Core.Hardware.PawnIo;

/// <summary>
/// Reads AMD CPU temperature via the PawnIo driver by resolving and iterating
/// the power management table.
/// </summary>
/// <remarks>
/// Initializes a new instance of <see cref="AmdMsrReader"/> with a PawnIo transport.
/// </remarks>
/// <param name="device">The PawnIo transport to use for driver communication.</param>
[SupportedOSPlatform("windows")]
public sealed class AmdMsrReader(IPawnIoTransport device) : IDisposable
{
    private const int PM_TABLE_ENTRY_COUNT = 128;
    private const uint SMN_THM_TCON_CUR_TMP = 0x00059800;
    private const uint SMN_THM_TCON_HTC = 0x00059804;
    private static readonly ulong[] SmnCurTmpInput = [SMN_THM_TCON_CUR_TMP];
    private static readonly ulong[] SmnHtcInput = [SMN_THM_TCON_HTC];

    private IPawnIoTransport? _device = device;
    private bool _disposed;

    /// <summary>Gets whether the PawnIo transport is available for AMD MSR reads.</summary>
    public bool IsAvailable => _device is not null;

    /// <summary>
    /// Reads AMD CPU temperature via SMN register on Zen architectures, falling back
    /// to walking the power management table on legacy Ryzen platforms.
    /// </summary>
    /// <returns>Temperature in °C or 0 if unavailable.</returns>
    public float ReadTemperature()
    {
        if (_device is null)
        {
            return 0f;
        }

        // Primary: SMN register 0x00059800 (THM_TCON_CUR_TMP) across Zen 1-5
        float smnTemp = ReadTemperatureSmn();
        if (smnTemp > 0)
        {
            return smnTemp;
        }

        // Fallback: SMU PM table walking
        return ReadTemperaturePmTable();
    }

    /// <summary>
    /// Reads active AMD Hardware Thermal Control (<c>HTC_ACTIVE</c>) status from <c>THM_TCON_HTC</c> via SMN.
    /// </summary>
    /// <returns><c>THRM</c> when thermally throttling, or empty string.</returns>
    public string ReadPackageLimitReason()
    {
        if (_device is null)
        {
            return string.Empty;
        }

        ulong[] result = _device.Execute("ioctl_read_smn", SmnHtcInput, 1);
        if (result.Length < 1)
        {
            return string.Empty;
        }

        uint raw = (uint)(result[0] & 0xFFFFFFFF);
        return FormatHtcStatus(raw);
    }

    internal static string FormatHtcStatus(uint raw)
    {
        if (raw is 0 or 0xFFFFFFFF)
        {
            return string.Empty;
        }

        return (raw & (1u << 4)) != 0 ? "THRM" : string.Empty; // HTC_ACTIVE (bit 4)
    }

    private float ReadTemperatureSmn()
    {
        if (_device is null)
        {
            return 0f;
        }

        ulong[] result = _device.Execute("ioctl_read_smn", SmnCurTmpInput, 1);
        if (result.Length < 1 || result[0] == 0)
        {
            return 0f;
        }

        uint raw = (uint)(result[0] & 0xFFFFFFFF);
        uint curTemp = (raw >> 21) & 0x7FF;
        float temp = curTemp * 0.125f;

        return temp is >= 10f and <= 125f ? temp : 0f;
    }

    private float ReadTemperaturePmTable()
    {
        if (_device is null)
        {
            return 0f;
        }

        ulong[] result = _device.Execute("ioctl_resolve_pm_table", null, 2);
        if (result.Length < 2)
        {
            return 0f;
        }

        if (_device.Execute("ioctl_update_pm_table", null, 0).Length == 0)
        {
            return 0f;
        }

        result = _device.Execute("ioctl_read_pm_table", null, PM_TABLE_ENTRY_COUNT);
        if (result.Length == 0)
        {
            return 0f;
        }

        int actualEntries = Math.Min(result.Length, PM_TABLE_ENTRY_COUNT);
        float bestTemp = 0f;

        for (int i = 0; i < actualEntries; i++)
        {
            ulong entry = result[i];
            uint lo = (uint)(entry & 0xFFFFFFFF);
            float t = TryDecodeTemperature(lo);
            if (t > bestTemp)
            {
                bestTemp = t;
            }

            uint hi = (uint)((entry >> 32) & 0xFFFFFFFF);
            if (hi == lo)
            {
                continue;
            }

            t = TryDecodeTemperature(hi);
            if (t > bestTemp)
            {
                bestTemp = t;
            }
        }

        return bestTemp;
    }

    /// <summary>
    /// Reads AMD Ryzen sustained (STAPM / PPT) and fast boost (PPT Fast) power limits in watts
    /// from the SMU power management table when available.
    /// </summary>
    /// <returns>Tuple of (baseWatts, boostWatts); either element may be null if unavailable.</returns>
    public (int? baseWatts, int? boostWatts) ReadPowerLimits()
    {
        if (_device is null)
        {
            return (null, null);
        }

        ulong[] resolve = _device.Execute("ioctl_resolve_pm_table", null, 2);
        if (resolve.Length < 2)
        {
            return (null, null);
        }

        if (_device.Execute("ioctl_update_pm_table", null, 0).Length == 0)
        {
            return (null, null);
        }

        ulong[] table = _device.Execute("ioctl_read_pm_table", null, PM_TABLE_ENTRY_COUNT);
        if (table.Length < 2)
        {
            return (null, null);
        }

        uint tableVersion = (uint)(resolve[0] & 0xFFFFFFFF);
        float baseRaw = DecodeFloat((uint)(table[0] & 0xFFFFFFFF));
        int? baseWatts = baseRaw is >= 10f and <= 500f ? (int)Math.Round(baseRaw) : null;

        int? boostWatts = null;
        if (IsMobileApuPmTable(tableVersion))
        {
            float fastRaw = DecodeFloat((uint)(table[1] & 0xFFFFFFFF));
            if (fastRaw is >= 10f and <= 500f && (!baseWatts.HasValue || fastRaw >= baseWatts.Value))
            {
                boostWatts = (int)Math.Round(fastRaw);
            }
        }

        return (baseWatts, boostWatts);
    }

    private static bool IsMobileApuPmTable(uint tableVersion)
    {
        return tableVersion is 0x00370005 or 0x00400005 or 0x00450005 or 0x004C0008 or 0x004C0009;
    }

    private static float DecodeFloat(uint bits)
    {
        float value = BitConverter.Int32BitsToSingle(unchecked((int)bits));
        return float.IsFinite(value) ? value : 0f;
    }

    private static float TryDecodeTemperature(uint raw)
    {
        return raw switch
        {
            0 or 0xFFFFFFFF => 0f,
            > 10000 and < 200000 => raw / 1000f,
            > 40 and < 500 => raw * 0.25f,
            _ => 0f,
        };
    }

    /// <summary>Releases the PawnIo transport reference.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _device = null;
    }
}