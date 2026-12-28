using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LocalTelemetry.Core.Diagnostics;

namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Monitors Intel GPU metrics via the IGCL (Intel Graphics Control Library)
/// using <c>ControlLib.dll</c>. Returns zero/defaults when no Intel GPU is present.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class IntelGpuMonitor : IDisposable
{
    private const int CtlResultSuccess = 0;

    /// <summary>Gets whether the IGCL interface was initialized successfully.</summary>
    public bool IsAvailable { get; private set; }

    /// <summary>Gets the name of the detected Intel GPU or empty if unavailable.</summary>
    public string GpuName { get; private set; } = string.Empty;

    private readonly IIntelGpuNative _native;
    private IntPtr _apiHandle = IntPtr.Zero;
    private IntPtr _deviceHandle = IntPtr.Zero;
    private IntPtr _tempHandle = IntPtr.Zero;
    private IntPtr _freqHandle = IntPtr.Zero;
    private IntPtr _memFreqHandle = IntPtr.Zero;
    private IntPtr _memHandle = IntPtr.Zero;
    private IntPtr _powerHandle = IntPtr.Zero;
    private IntPtr _fanHandle = IntPtr.Zero;
    private ulong _lastEnergyUj;
    private ulong _lastEnergyTimestampUs;

    /// <summary>
    /// Initializes a new instance of <see cref="IntelGpuMonitor"/> and attempts
    /// to connect to the IGCL interface.
    /// </summary>
    public IntelGpuMonitor() : this(null) { }

    internal IntelGpuMonitor(IIntelGpuNative? native)
    {
        _native = native ?? IntelGpuNativePInvoke.Instance;
        try { Init(); }
        catch (Exception ex) { Log.Error(ex, "Failed to initialize Intel graphics monitor"); IsAvailable = false; }
    }

    private void Init()
    {
        int ret = _native.Init(out _apiHandle);
        if (ret != CtlResultSuccess || _apiHandle == IntPtr.Zero)
        {
            Log.Debug($"Intel IGCL initialization failed (code 0x{ret:X8})");
            return;
        }

        ret = _native.EnumerateDevices(_apiHandle, out nint[]? devices);
        if (ret != CtlResultSuccess || devices.Length == 0)
        {
            Log.Debug($"Intel IGCL device enumeration returned code 0x{ret:X8} (devices: {devices?.Length ?? 0})");
            return;
        }

        _deviceHandle = devices[0];

        if (_native.GetDeviceName(_deviceHandle, out string? name) == CtlResultSuccess)
        {
            GpuName = name ?? string.Empty;
        }

        // Temperature
        if (_native.GetTempSensor(_deviceHandle, out nint tempH) == CtlResultSuccess)
        {
            _tempHandle = tempH;
        }

        // Frequency
        if (_native.GetFreqDomain(_deviceHandle, out nint freqH) == CtlResultSuccess)
        {
            _freqHandle = freqH;
        }
        if (_native.GetMemoryFreqDomain(_deviceHandle, out nint memFreqH) == CtlResultSuccess)
        {
            _memFreqHandle = memFreqH;
        }

        // Memory
        if (_native.GetMemModule(_deviceHandle, out nint memH) == CtlResultSuccess)
        {
            _memHandle = memH;
        }

        // Power
        if (_native.GetPowerDomain(_deviceHandle, out nint powerH) == CtlResultSuccess)
        {
            _powerHandle = powerH;
        }

        // Fan (discrete Intel Arc GPUs)
        if (_native.GetFanDomain(_deviceHandle, out nint fanH) == CtlResultSuccess)
        {
            _fanHandle = fanH;
        }

        IsAvailable = true;
    }

    /// <summary>Reads the GPU temperature in degrees Celsius.</summary>
    /// <returns>Temperature in °C or 0 if unavailable.</returns>
    public float GetTempC()
    {
        if (!IsAvailable || _tempHandle == IntPtr.Zero)
        {
            return 0;
        }

        int ret = _native.GetTempC(_tempHandle, out double t);
        return ret == CtlResultSuccess ? (float)t : 0;
    }

    /// <summary>Reads the GPU core clock frequency in MHz.</summary>
    /// <returns>Core clock in MHz or 0 if unavailable.</returns>
    public float GetClockMHz()
    {
        if (!IsAvailable || _freqHandle == IntPtr.Zero)
        {
            return 0;
        }

        int ret = _native.GetClockMHz(_freqHandle, out double clock);
        return ret == CtlResultSuccess ? (float)clock : 0;
    }

    /// <summary>Reads the GPU memory clock frequency in MHz.</summary>
    /// <returns>Memory clock in MHz or 0 if unavailable.</returns>
    public float GetMemoryClockMHz()
    {
        if (!IsAvailable || _memFreqHandle == IntPtr.Zero)
        {
            return 0;
        }

        int ret = _native.GetClockMHz(_memFreqHandle, out double clock);
        return ret == CtlResultSuccess ? (float)clock : 0;
    }

    /// <summary>Reads GPU VRAM usage in megabytes.</summary>
    /// <returns>A tuple of (usedMb, totalMb) or (0, 0) if unavailable.</returns>
    public (float usedMb, float totalMb) GetVram()
    {
        if (!IsAvailable || _memHandle == IntPtr.Zero)
        {
            return (0, 0);
        }

        int ret = _native.GetVram(_memHandle, out ulong totalBytes, out ulong freeBytes);
        if (ret != CtlResultSuccess || totalBytes == 0 || freeBytes > totalBytes)
        {
            return (0, 0);
        }

        float totalMb = (float)(totalBytes / (1024.0 * 1024.0));
        float usedMb = (float)((totalBytes - freeBytes) / (1024.0 * 1024.0));
        return (usedMb, totalMb);
    }

    /// <summary>Reads the sustained (PL1) and burst (PL2) GPU power limits in watts.</summary>
    /// <returns>Tuple of (sustainedW, burstW) or (0, 0) if unavailable.</returns>
    public (float sustainedW, float burstW) GetPowerLimitsW()
    {
        if (!IsAvailable || _powerHandle == IntPtr.Zero)
        {
            return (0f, 0f);
        }

        int ret = _native.GetPowerLimits(_powerHandle, out float sustainedW, out float burstW);
        return ret == CtlResultSuccess ? (sustainedW, burstW) : (0f, 0f);
    }

    /// <summary>Reads the GPU thermal slowdown limit in degrees Celsius, or 0 if unavailable.</summary>
    public float GetThermalLimitC()
    {
        if (!IsAvailable || _tempHandle == IntPtr.Zero)
        {
            return 0f;
        }

        int ret = _native.GetThermalLimitC(_tempHandle, out double limitC);
        return ret == CtlResultSuccess && limitC is >= 65.0 and <= 125.0 ? (float)limitC : 0f;
    }

    /// <summary>Reads instantaneous GPU power draw in watts from the IGCL energy counter.</summary>
    public float GetPowerDrawW()
    {
        if (!IsAvailable || _powerHandle == IntPtr.Zero)
        {
            return 0f;
        }

        int ret = _native.GetEnergyCounter(_powerHandle, out ulong energyUj, out ulong timestampUs);
        if (ret != CtlResultSuccess || timestampUs == 0)
        {
            return 0f;
        }

        ulong prevEnergy = _lastEnergyUj;
        ulong prevTs = _lastEnergyTimestampUs;
        _lastEnergyUj = energyUj;
        _lastEnergyTimestampUs = timestampUs;

        if (prevTs == 0 || timestampUs <= prevTs || energyUj < prevEnergy)
        {
            return 0f;
        }

        double watts = (double)(energyUj - prevEnergy) / (timestampUs - prevTs);
        return watts is > 0.0 and < 1000.0 ? (float)watts : 0f;
    }

    /// <summary>Reads the GPU fan speed in RPM and/or percentage for discrete Intel GPUs.</summary>
    public (int rpm, int pct) GetFanSpeed()
    {
        if (!IsAvailable || _fanHandle == IntPtr.Zero)
        {
            return (0, 0);
        }

        int ret = _native.GetFanSpeed(_fanHandle, out int rpm, out int pct);
        return ret == CtlResultSuccess ? (rpm, pct) : (0, 0);
    }

    /// <summary>
    /// Reads active GPU thermal or power throttle indicators from IGCL frequency state.
    /// </summary>
    /// <returns>Space-separated flags (<c>THRM</c>, <c>PWR</c>) or empty string.</returns>
    public string GetLimitReason()
    {
        if (!IsAvailable || _freqHandle == IntPtr.Zero)
        {
            return string.Empty;
        }

        int ret = _native.GetThrottleReasons(_freqHandle, out uint reasons);
        return ret == CtlResultSuccess ? FormatThrottleReason(reasons) : string.Empty;
    }

    internal static string FormatThrottleReason(uint reasons)
    {
        if (reasons == 0)
        {
            return string.Empty;
        }

        List<string> flags = [];
        if ((reasons & 0x00000008u) != 0) // CTL_FREQ_THROTTLE_REASON_FLAG_THERMAL_LIMIT
        {
            flags.Add("THRM");
        }
        if ((reasons & 0x00000017u) != 0) // AVE_PWR_CAP | BURST_PWR_CAP | CURRENT_LIMIT | PSU_ALERT
        {
            flags.Add("PWR");
        }
        return flags.Count > 0 ? string.Join(" ", flags) : string.Empty;
    }

    /// <summary>
    /// Resets the Intel IGCL connection and reacquires device handles.
    /// Safe to call following display driver updates or waking from sleep.
    /// </summary>
    public void Reset()
    {
        try
        {
            if (_apiHandle != IntPtr.Zero)
            {
                _native.Close(_apiHandle);
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to close Intel IGCL handle during reset");
        }
        finally
        {
            _apiHandle = IntPtr.Zero;
            _deviceHandle = IntPtr.Zero;
            _tempHandle = IntPtr.Zero;
            _freqHandle = IntPtr.Zero;
            _memHandle = IntPtr.Zero;
            _powerHandle = IntPtr.Zero;
            IsAvailable = false;
        }

        try
        {
            Init();
            if (IsAvailable)
            {
                Log.Debug("Intel GPU monitor successfully re-initialized after reset");
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to reset Intel graphics monitor");
            IsAvailable = false;
        }
    }

    /// <summary>Releases the IGCL API handle and resets availability.</summary>
    public void Dispose()
    {
        if (_apiHandle != IntPtr.Zero)
        {
            _native.Close(_apiHandle);
            _apiHandle = IntPtr.Zero;
        }
        IsAvailable = false;
        GC.SuppressFinalize(this);
    }
}

internal interface IIntelGpuNative
{
    int Init(out IntPtr apiHandle);
    int Close(IntPtr apiHandle);
    int EnumerateDevices(IntPtr apiHandle, out IntPtr[] devices);
    int GetDeviceName(IntPtr deviceHandle, out string gpuName);
    int GetTempSensor(IntPtr deviceHandle, out IntPtr tempHandle);
    int GetTempC(IntPtr tempHandle, out double tempC);
    int GetFreqDomain(IntPtr deviceHandle, out IntPtr freqHandle);
    int GetMemoryFreqDomain(IntPtr deviceHandle, out IntPtr memFreqHandle) { memFreqHandle = IntPtr.Zero; return -1; }
    int GetClockMHz(IntPtr freqHandle, out double clockMHz);
    int GetThrottleReasons(IntPtr freqHandle, out uint throttleReasons) { throttleReasons = 0; return -1; }
    int GetMemModule(IntPtr deviceHandle, out IntPtr memHandle);
    int GetVram(IntPtr memHandle, out ulong totalBytes, out ulong freeBytes);
    int GetPowerDomain(IntPtr deviceHandle, out IntPtr powerHandle) { powerHandle = IntPtr.Zero; return -1; }
    int GetPowerLimits(IntPtr powerHandle, out float sustainedW, out float burstW) { sustainedW = 0f; burstW = 0f; return -1; }
    int GetThermalLimitC(IntPtr tempHandle, out double limitC) { limitC = 0; return -1; }
    int GetEnergyCounter(IntPtr powerHandle, out ulong energyUj, out ulong timestampUs) { energyUj = 0; timestampUs = 0; return -1; }
    int GetFanDomain(IntPtr deviceHandle, out IntPtr fanHandle) { fanHandle = IntPtr.Zero; return -1; }
    int GetFanSpeed(IntPtr fanHandle, out int rpm, out int pct) { rpm = 0; pct = 0; return -1; }
}

internal sealed class IntelGpuNativePInvoke : IIntelGpuNative
{
    public static readonly IntelGpuNativePInvoke Instance = new();
    private const int CtlResultSuccess = 0;
    private const CallingConvention Cdecl = CallingConvention.Cdecl;

    internal delegate int InitDelegate(ref CtlInitArgs pInitDesc, out IntPtr phAPIHandle);
    internal InitDelegate InitFunc { get; set; } = ctlInit;
    internal Func<IntPtr, int> CloseFunc { get; set; } = ctlClose;
    internal delegate int EnumerateDevicesDelegate(IntPtr hAPIHandle, ref uint pCount, IntPtr[]? phDevices);
    internal EnumerateDevicesDelegate EnumerateDevicesFunc { get; set; } = ctlEnumerateDevices;
    internal delegate int GetDevicePropertiesDelegate(IntPtr hDAhandle, ref CtlDeviceAdapterProperties pProperties);
    internal GetDevicePropertiesDelegate GetDevicePropertiesFunc { get; set; } = ctlGetDeviceProperties;
    internal delegate int EnumTemperatureSensorsDelegate(IntPtr hDAhandle, ref uint pCount, IntPtr[]? phTemperature);
    internal EnumTemperatureSensorsDelegate EnumTemperatureSensorsFunc { get; set; } = ctlEnumTemperatureSensors;
    internal delegate int TemperatureGetStateDelegate(IntPtr hTemperature, ref double pTemperature);
    internal TemperatureGetStateDelegate TemperatureGetStateFunc { get; set; } = ctlTemperatureGetState;
    internal delegate int EnumFrequencyDomainsDelegate(IntPtr hDAhandle, ref uint pCount, IntPtr[]? phFrequency);
    internal EnumFrequencyDomainsDelegate EnumFrequencyDomainsFunc { get; set; } = ctlEnumFrequencyDomains;
    internal delegate int FrequencyGetStateDelegate(IntPtr hFrequency, ref CtlFreqState pState);
    internal FrequencyGetStateDelegate FrequencyGetStateFunc { get; set; } = ctlFrequencyGetState;
    internal delegate int EnumMemoryModulesDelegate(IntPtr hDAhandle, ref uint pCount, IntPtr[]? phMemory);
    internal EnumMemoryModulesDelegate EnumMemoryModulesFunc { get; set; } = ctlEnumMemoryModules;
    internal delegate int MemoryGetStateDelegate(IntPtr hMemory, ref CtlMemState pState);
    internal MemoryGetStateDelegate MemoryGetStateFunc { get; set; } = ctlMemoryGetState;
    internal delegate int EnumPowerDomainsDelegate(IntPtr hDAhandle, ref uint pCount, IntPtr[]? phPower);
    internal EnumPowerDomainsDelegate EnumPowerDomainsFunc { get; set; } = ctlEnumPowerDomains;
    internal delegate int PowerGetLimitsDelegate(IntPtr hPower, ref CtlPowerLimits pPowerLimits);
    internal PowerGetLimitsDelegate PowerGetLimitsFunc { get; set; } = ctlPowerGetLimits;

    internal void ResetHooks()
    {
        InitFunc = ctlInit;
        CloseFunc = ctlClose;
        EnumerateDevicesFunc = ctlEnumerateDevices;
        GetDevicePropertiesFunc = ctlGetDeviceProperties;
        EnumTemperatureSensorsFunc = ctlEnumTemperatureSensors;
        TemperatureGetStateFunc = ctlTemperatureGetState;
        EnumFrequencyDomainsFunc = ctlEnumFrequencyDomains;
        FrequencyGetStateFunc = ctlFrequencyGetState;
        EnumMemoryModulesFunc = ctlEnumMemoryModules;
        MemoryGetStateFunc = ctlMemoryGetState;
        EnumPowerDomainsFunc = ctlEnumPowerDomains;
        PowerGetLimitsFunc = ctlPowerGetLimits;
    }

    public int Init(out IntPtr apiHandle)
    {
        apiHandle = IntPtr.Zero;
        try
        {
            CtlInitArgs initArgs = default;
            initArgs.Size = (uint)Marshal.SizeOf<CtlInitArgs>();
            initArgs.Version = 0;
            initArgs.AppVersion = 1 << 16;
            initArgs.flags = 1; // CTL_INIT_FLAG_USE_LEVEL_ZERO
            int ret = InitFunc(ref initArgs, out apiHandle);
            if (ret != 0 || apiHandle == IntPtr.Zero)
            {
                // Fallback to standard IGCL initialization without Level Zero for older/OEM UHD drivers
                initArgs.flags = 0;
                ret = InitFunc(ref initArgs, out apiHandle);
            }
            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to initialize Intel graphics control library (ctlInit)");
            return -1;
        }
    }

    public int Close(IntPtr apiHandle)
    {
        try { return CloseFunc(apiHandle); }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to close Intel graphics control library handle (ctlClose)");
            return -1;
        }
    }

    public int EnumerateDevices(IntPtr apiHandle, out IntPtr[] devices)
    {
        devices = [];
        try
        {
            uint count = 0;
            int ret = EnumerateDevicesFunc(apiHandle, ref count, null);
            if (ret == CtlResultSuccess && count > 0)
            {
                devices = new IntPtr[count];
                ret = EnumerateDevicesFunc(apiHandle, ref count, devices);
                return ret;
            }
            return ret != CtlResultSuccess ? ret : -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to enumerate Intel graphics devices");
            return -1;
        }
    }

    public int GetDeviceName(IntPtr deviceHandle, out string gpuName)
    {
        gpuName = string.Empty;
        try
        {
            CtlDeviceAdapterProperties props = default;
            props.Size = (uint)Marshal.SizeOf<CtlDeviceAdapterProperties>();
            int ret = GetDevicePropertiesFunc(deviceHandle, ref props);
            if (ret == CtlResultSuccess)
            {
                gpuName = props.name ?? string.Empty;
            }

            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to get Intel graphics device properties");
            return -1;
        }
    }

    public int GetTempSensor(IntPtr deviceHandle, out IntPtr tempHandle)
    {
        tempHandle = IntPtr.Zero;
        try
        {
            uint count = 0;
            int ret = EnumTemperatureSensorsFunc(deviceHandle, ref count, null);
            if (ret == CtlResultSuccess && count > 0)
            {
                nint[] temps = new IntPtr[count];
                ret = EnumTemperatureSensorsFunc(deviceHandle, ref count, temps);
                if (ret == CtlResultSuccess)
                {
                    tempHandle = temps[0];
                }

                return ret;
            }
            return ret != CtlResultSuccess ? ret : -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to enumerate Intel graphics temperature sensors");
            return -1;
        }
    }

    public int GetTempC(IntPtr tempHandle, out double tempC)
    {
        tempC = 0;
        try { return TemperatureGetStateFunc(tempHandle, ref tempC); }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read Intel graphics temperature sensor state");
            return -1;
        }
    }

    public int GetFreqDomain(IntPtr deviceHandle, out IntPtr freqHandle)
    {
        freqHandle = IntPtr.Zero;
        try
        {
            uint count = 0;
            int ret = EnumFrequencyDomainsFunc(deviceHandle, ref count, null);
            if (ret == CtlResultSuccess && count > 0)
            {
                nint[] freqs = new IntPtr[count];
                ret = EnumFrequencyDomainsFunc(deviceHandle, ref count, freqs);
                if (ret == CtlResultSuccess)
                {
                    freqHandle = freqs[0];
                }

                return ret;
            }
            return ret != CtlResultSuccess ? ret : -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to enumerate Intel graphics frequency domains");
            return -1;
        }
    }

    public int GetMemoryFreqDomain(IntPtr deviceHandle, out IntPtr memFreqHandle)
    {
        memFreqHandle = IntPtr.Zero;
        try
        {
            uint count = 0;
            int ret = EnumFrequencyDomainsFunc(deviceHandle, ref count, null);
            if (ret == CtlResultSuccess && count > 1)
            {
                nint[] freqs = new IntPtr[count];
                ret = EnumFrequencyDomainsFunc(deviceHandle, ref count, freqs);
                if (ret == CtlResultSuccess)
                {
                    for (int i = 0; i < freqs.Length; i++)
                    {
                        CtlFreqProperties props = default;
                        props.Size = (uint)Marshal.SizeOf<CtlFreqProperties>();
                        if (ctlFrequencyGetProperties(freqs[i], ref props) == CtlResultSuccess && props.type == 1)
                        {
                            memFreqHandle = freqs[i];
                            return CtlResultSuccess;
                        }
                    }
                }
            }
            return -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to enumerate Intel graphics memory frequency domain");
            return -1;
        }
    }

    public int GetClockMHz(IntPtr freqHandle, out double clockMHz)
    {
        clockMHz = 0;
        try
        {
            CtlFreqState state = default;
            state.Size = (uint)Marshal.SizeOf<CtlFreqState>();
            int ret = FrequencyGetStateFunc(freqHandle, ref state);
            if (ret == CtlResultSuccess)
            {
                clockMHz = state.actual;
            }

            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read Intel graphics frequency domain state");
            return -1;
        }
    }

    public int GetThrottleReasons(IntPtr freqHandle, out uint throttleReasons)
    {
        throttleReasons = 0;
        try
        {
            CtlFreqState state = default;
            state.Size = (uint)Marshal.SizeOf<CtlFreqState>();
            int ret = FrequencyGetStateFunc(freqHandle, ref state);
            if (ret == CtlResultSuccess)
            {
                throttleReasons = state.throttleReasons;
            }

            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read Intel graphics throttle reasons");
            return -1;
        }
    }

    public int GetMemModule(IntPtr deviceHandle, out IntPtr memHandle)
    {
        memHandle = IntPtr.Zero;
        try
        {
            uint count = 0;
            int ret = EnumMemoryModulesFunc(deviceHandle, ref count, null);
            if (ret == CtlResultSuccess && count > 0)
            {
                nint[] mems = new IntPtr[count];
                ret = EnumMemoryModulesFunc(deviceHandle, ref count, mems);
                if (ret == CtlResultSuccess)
                {
                    memHandle = mems[0];
                }

                return ret;
            }
            return ret != CtlResultSuccess ? ret : -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to enumerate Intel graphics memory modules");
            return -1;
        }
    }

    public int GetVram(IntPtr memHandle, out ulong totalBytes, out ulong freeBytes)
    {
        totalBytes = 0;
        freeBytes = 0;
        try
        {
            CtlMemState state = default;
            state.Size = (uint)Marshal.SizeOf<CtlMemState>();
            int ret = MemoryGetStateFunc(memHandle, ref state);
            if (ret == CtlResultSuccess)
            {
                totalBytes = state.size;
                freeBytes = state.free;
            }
            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read Intel graphics memory state");
            return -1;
        }
    }

    public int GetPowerDomain(IntPtr deviceHandle, out IntPtr powerHandle)
    {
        powerHandle = IntPtr.Zero;
        try
        {
            uint count = 0;
            int ret = EnumPowerDomainsFunc(deviceHandle, ref count, null);
            if (ret == CtlResultSuccess && count > 0)
            {
                IntPtr[] handles = new IntPtr[count];
                ret = EnumPowerDomainsFunc(deviceHandle, ref count, handles);
                if (ret == CtlResultSuccess)
                {
                    powerHandle = handles[0];
                }

                return ret;
            }
            return ret != CtlResultSuccess ? ret : -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to enumerate Intel graphics power domains");
            return -1;
        }
    }

    public int GetPowerLimits(IntPtr powerHandle, out float sustainedW, out float burstW)
    {
        sustainedW = 0f;
        burstW = 0f;
        try
        {
            CtlPowerLimits limits = default;
            limits.Size = (uint)Marshal.SizeOf<CtlPowerLimits>();
            int ret = PowerGetLimitsFunc(powerHandle, ref limits);
            if (ret == CtlResultSuccess)
            {
                if (limits.sustainedPowerLimit.enabled && limits.sustainedPowerLimit.power > 0)
                {
                    sustainedW = limits.sustainedPowerLimit.power / 1000f;
                }

                if (limits.burstPowerLimit.enabled && limits.burstPowerLimit.power > 0)
                {
                    burstW = limits.burstPowerLimit.power / 1000f;
                }
                else if (limits.peakPowerLimits.powerAC > 0)
                {
                    burstW = limits.peakPowerLimits.powerAC / 1000f;
                }
            }
            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read Intel graphics power limits");
            return -1;
        }
    }

    public int GetThermalLimitC(IntPtr tempHandle, out double limitC)
    {
        limitC = 0;
        try
        {
            CtlTempProperties props = default;
            props.Size = (uint)Marshal.SizeOf<CtlTempProperties>();
            int ret = ctlTemperatureGetProperties(tempHandle, ref props);
            if (ret == CtlResultSuccess && props.maxTemperature > 0)
            {
                limitC = props.maxTemperature;
            }

            return ret;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Debug(ex, "IGCL temperature properties API unavailable");
            return -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read Intel GPU thermal limit");
            return -1;
        }
    }

    public int GetEnergyCounter(IntPtr powerHandle, out ulong energyUj, out ulong timestampUs)
    {
        energyUj = 0;
        timestampUs = 0;
        try
        {
            CtlPowerEnergyCounter counter = default;
            counter.Size = (uint)Marshal.SizeOf<CtlPowerEnergyCounter>();
            int ret = ctlPowerGetEnergyCounter(powerHandle, ref counter);
            if (ret == CtlResultSuccess)
            {
                energyUj = counter.energy;
                timestampUs = counter.timestamp;
            }

            return ret;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Debug(ex, "IGCL energy counter API unavailable");
            return -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read Intel GPU energy counter");
            return -1;
        }
    }

    public int GetFanDomain(IntPtr deviceHandle, out IntPtr fanHandle)
    {
        fanHandle = IntPtr.Zero;
        try
        {
            uint count = 0;
            int ret = ctlEnumFans(deviceHandle, ref count, null);
            if (ret == CtlResultSuccess && count > 0)
            {
                nint[] fans = new IntPtr[count];
                ret = ctlEnumFans(deviceHandle, ref count, fans);
                if (ret == CtlResultSuccess)
                {
                    fanHandle = fans[0];
                }

                return ret;
            }

            return ret != CtlResultSuccess ? ret : -1;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Debug(ex, "IGCL fan enumeration API unavailable");
            return -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to enumerate Intel GPU fans");
            return -1;
        }
    }

    public int GetFanSpeed(IntPtr fanHandle, out int rpm, out int pct)
    {
        rpm = 0;
        pct = 0;
        try
        {
            CtlFanSpeed speed = default;
            speed.Size = (uint)Marshal.SizeOf<CtlFanSpeed>();
            int ret = ctlFanGetState(fanHandle, 0, ref speed);
            if (ret == CtlResultSuccess && speed.speed > 0)
            {
                if (speed.units == 0)
                {
                    rpm = speed.speed;
                }
                else if (speed.units == 1)
                {
                    pct = Math.Clamp(speed.speed, 0, 100);
                }
            }

            return ret;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Debug(ex, "IGCL fan state API unavailable");
            return -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read Intel GPU fan speed");
            return -1;
        }
    }

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlInit(ref CtlInitArgs pInitDesc, out IntPtr phAPIHandle);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlTemperatureGetProperties(IntPtr hTemperature, ref CtlTempProperties pProperties);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlPowerGetEnergyCounter(IntPtr hPower, ref CtlPowerEnergyCounter pEnergy);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlEnumFans(IntPtr hDAhandle, ref uint pCount, [In, Out] IntPtr[]? phFan);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlFanGetState(IntPtr hFan, int units, ref CtlFanSpeed pSpeed);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlClose(IntPtr hAPIHandle);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlEnumerateDevices(IntPtr hAPIHandle, ref uint pCount, [In, Out] IntPtr[]? phDevices);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlGetDeviceProperties(IntPtr hDAhandle, ref CtlDeviceAdapterProperties pProperties);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlEnumTemperatureSensors(IntPtr hDAhandle, ref uint pCount, [In, Out] IntPtr[]? phTemperature);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlTemperatureGetState(IntPtr hTemperature, ref double pTemperature);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlEnumFrequencyDomains(IntPtr hDAhandle, ref uint pCount, [In, Out] IntPtr[]? phFrequency);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlFrequencyGetState(IntPtr hFrequency, ref CtlFreqState pState);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlFrequencyGetProperties(IntPtr hFrequency, ref CtlFreqProperties pProperties);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlEnumMemoryModules(IntPtr hDAhandle, ref uint pCount, [In, Out] IntPtr[]? phMemory);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlMemoryGetState(IntPtr hMemory, ref CtlMemState pState);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlEnumPowerDomains(IntPtr hDAhandle, ref uint pCount, [In, Out] IntPtr[]? phPower);

    [DllImport("ControlLib.dll", CallingConvention = Cdecl)]
    private static extern int ctlPowerGetLimits(IntPtr hPower, ref CtlPowerLimits pPowerLimits);

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlInitArgs
    {
        public uint Size;
        public byte Version;
        public uint AppVersion;
        public uint flags;
        public uint SupportedVersion;
        public Guid ApplicationUID;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlDeviceAdapterProperties
    {
        public uint Size;
        public byte Version;
        public IntPtr pDeviceID;
        public uint device_id_size;
        public uint device_type;
        public uint flags;
        public uint rev_id;
        public uint subsys_id;
        public uint subsys_vendor_id;
        public uint graphics_vendor_id;
        public uint device_vendor_id;
        public ulong driver_version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 100)]
        public string? name;
        public CtlAdapterBdf address;
        public ulong max_mem_bandwidth;
        public ulong max_gpu_clock_freq;
        public uint num_eus_per_subslice;
        public uint num_subslices_per_slice;
        public uint num_slices;
        public ulong memory_size;
        public uint memory_type;
        public uint core_frequency;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlAdapterBdf
    {
        public uint bus;
        public uint device;
        public uint function;
        public uint domain;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlFreqProperties
    {
        public uint Size;
        public byte Version;
        public int type;
        public byte canControl;
        public byte isThrottleEventSupported;
        public double min;
        public double max;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlFreqState
    {
        public uint Size;
        public byte Version;
        public double actual;
        public double efficient;
        public double request;
        public double tdp;
        public uint throttleReasons;
        public double currentVoltage;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlMemState
    {
        public uint Size;
        public byte Version;
        public ulong size;
        public ulong free;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlPowerSustainedLimit
    {
        [MarshalAs(UnmanagedType.I1)]
        public bool enabled;
        public int power;
        public int interval;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlPowerBurstLimit
    {
        [MarshalAs(UnmanagedType.I1)]
        public bool enabled;
        public int power;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlPowerPeakLimit
    {
        public int powerAC;
        public int powerDC;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlTempProperties
    {
        public uint Size;
        public byte Version;
        public int type;
        public double maxTemperature;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlPowerEnergyCounter
    {
        public uint Size;
        public byte Version;
        public ulong energy;
        public ulong timestamp;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlFanSpeed
    {
        public uint Size;
        public byte Version;
        public int speed;
        public int units;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CtlPowerLimits
    {
        public uint Size;
        public byte Version;
        public CtlPowerSustainedLimit sustainedPowerLimit;
        public CtlPowerBurstLimit burstPowerLimit;
        public CtlPowerPeakLimit peakPowerLimits;
    }
}