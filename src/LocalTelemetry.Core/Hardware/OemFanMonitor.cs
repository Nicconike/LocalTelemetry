using System.Management;
using System.Runtime.Versioning;
using LocalTelemetry.Core.Diagnostics;

namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Reads laptop CPU and GPU fan speeds (RPM) via OEM WMI firmware interfaces
/// (Lenovo <c>LENOVO_OTHER_METHOD</c> and ASUS <c>AsusAtkWmi_WMNB</c>) when available.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class OemFanMonitor : IDisposable
{
    private const uint LenovoCpuFanFeatureId = 0x04030001;
    private const uint LenovoGpuFanFeatureId = 0x04030002;
    private const uint AsusCpuFanDeviceId = 0x00110013;
    private const uint AsusGpuFanDeviceId = 0x00110014;

    private ManagementObject? _lenovoOtherMethod;
    private ManagementObject? _asusWmi;
    private bool _disposed;

    /// <summary>Gets whether an OEM fan telemetry interface was detected.</summary>
    public bool IsAvailable { get; private set; }

    /// <summary>Initializes OEM WMI fan detection.</summary>
    public OemFanMonitor()
    {
        TryInitLenovo();
        if (!IsAvailable)
        {
            TryInitAsus();
        }
    }

    private void TryInitLenovo()
    {
        try
        {
            using ManagementObjectSearcher searcher = new(@"root\wmi", "SELECT * FROM LENOVO_OTHER_METHOD");
            foreach (ManagementBaseObject obj in searcher.Get())
            {
                if (obj is ManagementObject mo)
                {
                    _lenovoOtherMethod = mo;
                    IsAvailable = true;
                    Log.Info("OEM fan telemetry initialized via LENOVO_OTHER_METHOD");
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Lenovo WMI fan interface not available");
        }
    }

    private void TryInitAsus()
    {
        try
        {
            using ManagementObjectSearcher searcher = new(@"root\wmi", "SELECT * FROM AsusAtkWmi_WMNB");
            foreach (ManagementBaseObject obj in searcher.Get())
            {
                if (obj is ManagementObject mo)
                {
                    _asusWmi = mo;
                    IsAvailable = true;
                    Log.Info("OEM fan telemetry initialized via AsusAtkWmi_WMNB");
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "ASUS WMI fan interface not available");
        }
    }

    /// <summary>
    /// Reads CPU and GPU fan speeds in RPM from the OEM firmware interface.
    /// </summary>
    /// <returns>Tuple of (cpuFanRpm, gpuFanRpm), or (0, 0) if unavailable.</returns>
    public (int cpuFanRpm, int gpuFanRpm) GetFanSpeeds()
    {
        if (!IsAvailable || _disposed)
        {
            return (0, 0);
        }

        if (_lenovoOtherMethod is not null)
        {
            return (InvokeLenovoGetFeature(LenovoCpuFanFeatureId), InvokeLenovoGetFeature(LenovoGpuFanFeatureId));
        }

        if (_asusWmi is not null)
        {
            return (InvokeAsusDsts(AsusCpuFanDeviceId), InvokeAsusDsts(AsusGpuFanDeviceId));
        }

        return (0, 0);
    }

    private int InvokeAsusDsts(uint deviceId)
    {
        if (_asusWmi is null)
        {
            return 0;
        }

        try
        {
            using ManagementBaseObject inParams = _asusWmi.GetMethodParameters("DSTS");
            inParams["Device_ID"] = deviceId;
            using ManagementBaseObject outParams = _asusWmi.InvokeMethod("DSTS", inParams, null);
            if (outParams?["device_status"] is uint status)
            {
                return ParseAsusDeviceStatus(status);
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, $"Failed to query ASUS fan device 0x{deviceId:X8}");
            IsAvailable = false;
        }

        return 0;
    }

    private int InvokeLenovoGetFeature(uint featureId)
    {
        if (_lenovoOtherMethod is null)
        {
            return 0;
        }

        try
        {
            using ManagementBaseObject inParams = _lenovoOtherMethod.GetMethodParameters("GetFeatureValue");
            inParams["IDs"] = featureId;
            using ManagementBaseObject outParams = _lenovoOtherMethod.InvokeMethod("GetFeatureValue", inParams, null);
            return ParseLenovoFeatureValue(outParams?["value"]);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, $"Failed to query Lenovo fan feature 0x{featureId:X8}");
            IsAvailable = false;
        }

        return 0;
    }

    internal static int ParseAsusDeviceStatus(uint status)
    {
        if ((status & 0x00010000u) == 0)
        {
            return 0;
        }

        int rpm = (int)(status & 0xFFFFu);
        if (rpm is > 0 and < 100)
        {
            rpm *= 100;
        }

        return rpm is > 0 and <= 20000 ? rpm : 0;
    }

    internal static int ParseLenovoFeatureValue(object? raw)
    {
        if (raw is uint val && val is > 0 and <= 20000)
        {
            return (int)val;
        }

        if (raw is int intVal && intVal is > 0 and <= 20000)
        {
            return intVal;
        }

        return 0;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lenovoOtherMethod?.Dispose();
        _lenovoOtherMethod = null;
        _asusWmi?.Dispose();
        _asusWmi = null;
        IsAvailable = false;
    }
}