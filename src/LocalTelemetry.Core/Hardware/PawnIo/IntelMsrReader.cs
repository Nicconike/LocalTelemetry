using System.Runtime.Versioning;

namespace LocalTelemetry.Core.Hardware.PawnIo;

/// <summary>
/// Reads Intel CPU temperature via the PawnIo driver using MSR
/// <c>IA32_TEMPERATURE_TARGET</c> (0x1A2) and <c>IA32_PACKAGE_THERM_STATUS</c> (0x1B1).
/// </summary>
/// <remarks>
/// Initializes a new instance of <see cref="IntelMsrReader"/> with a PawnIo transport.
/// </remarks>
/// <param name="device">The PawnIo transport to use for driver communication.</param>
[SupportedOSPlatform("windows")]
public sealed class IntelMsrReader(IPawnIoTransport device) : IDisposable
{
    private const ulong MSR_IA32_TEMPERATURE_TARGET = 0x1A2;
    private const ulong MSR_IA32_PACKAGE_THERM_STATUS = 0x1B1;

    private IPawnIoTransport? _device = device;
    private float _cachedTjMaxC;
    private bool _disposed;

    /// <summary>Gets whether the PawnIo transport is available for Intel MSR reads.</summary>
    public bool IsAvailable => _device is not null;

    /// <summary>
    /// Reads the current Intel CPU package temperature via MSR.
    /// </summary>
    /// <returns>Temperature in °C or 0 if unavailable.</returns>
    public float ReadTemperature()
    {
        if (_device is null)
        {
            return 0f;
        }

        ulong[] result = _device.Execute("ioctl_read_msr", [MSR_IA32_TEMPERATURE_TARGET], 1);
        if (result.Length < 1)
        {
            return 0f;
        }

        ulong tjTarget = result[0];
        int tjMax = (int)((tjTarget >> 16) & 0xFF);
        if (tjMax == 0)
        {
            return 0f;
        }

        result = _device.Execute("ioctl_read_msr", [MSR_IA32_PACKAGE_THERM_STATUS], 1);
        if (result.Length < 1)
        {
            return 0f;
        }

        ulong thermStatus = result[0];
        int digitalReadout = (int)((thermStatus >> 16) & 0xFF);

        return tjMax - digitalReadout;
    }

    /// <summary>
    /// Reads the CPU's hardware TjMax temperature from <c>MSR_IA32_TEMPERATURE_TARGET</c>.
    /// </summary>
    /// <returns>TjMax in °C, or 0 if unavailable.</returns>
    public float ReadTjMaxC()
    {
        if (_cachedTjMaxC > 0f)
        {
            return _cachedTjMaxC;
        }

        if (_device is null)
        {
            return 0f;
        }

        ulong[] result = _device.Execute("ioctl_read_msr", [MSR_IA32_TEMPERATURE_TARGET], 1);
        if (result.Length < 1)
        {
            return 0f;
        }

        int tjMax = (int)((result[0] >> 16) & 0xFF);
        if (tjMax is >= 70 and <= 125)
        {
            _cachedTjMaxC = tjMax;
        }
        return _cachedTjMaxC;
    }

    /// <summary>
    /// Reads active CPU thermal or power limit flags from <c>IA32_PACKAGE_THERM_STATUS</c>.
    /// </summary>
    public string ReadPackageLimitReason()
    {
        if (_device is null)
        {
            return string.Empty;
        }

        ulong[] result = _device.Execute("ioctl_read_msr", [MSR_IA32_PACKAGE_THERM_STATUS], 1);
        if (result.Length < 1)
        {
            return string.Empty;
        }

        ulong status = result[0];
        bool thermal = (status & 0x1UL) != 0;
        bool power = (status & (1UL << 10)) != 0;
        return (thermal, power) switch
        {
            (true, true) => "THRM PWR",
            (true, false) => "THRM",
            (false, true) => "PWR",
            _ => string.Empty,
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