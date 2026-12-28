using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LocalTelemetry.Core.Diagnostics;

namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Monitors AMD GPU metrics via the ADL (AMD Display Library) interface
/// using <c>atiadlxx.dll</c>. Returns zero/defaults when no AMD GPU is present.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class AmdGpuMonitor : IDisposable
{
    /// <summary>Gets whether the AMD ADL interface was initialized successfully.</summary>
    public bool IsAvailable { get; private set; }

    /// <summary>Gets the name of the detected AMD GPU or empty if unavailable.</summary>
    public string GpuName { get; private set; } = string.Empty;

    private readonly IAmdAdlNative _native;
    private int _adapterIndex = -1;
    private bool _initialized;

    /// <summary>
    /// Initializes a new instance of <see cref="AmdGpuMonitor"/> and attempts
    /// to connect to the ADL interface.
    /// </summary>
    public AmdGpuMonitor() : this(null) { }

    internal AmdGpuMonitor(IAmdAdlNative? native)
    {
        _native = native ?? AmdAdlNativePInvoke.Instance;
        try { Init(); }
        catch (Exception ex) { Log.Error(ex, "Failed to initialize AMD graphics monitor"); IsAvailable = false; }
    }

    private void Init()
    {
        if (!_native.Create().IsOk())
        {
            return;
        }

        if (!_native.GetAdapterInfo(out _adapterIndex, out string? adapterName).IsOk())
        {
            _native.Destroy();
            return;
        }

        GpuName = adapterName ?? string.Empty;
        IsAvailable = true;
        _initialized = true;
    }

    /// <summary>
    /// Resets the AMD ADL connection and reacquires adapter handles.
    /// Safe to call following display driver updates or waking from sleep.
    /// </summary>
    public void Reset()
    {
        try
        {
            if (_initialized)
            {
                _ = _native.Destroy();
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to destroy AMD ADL connection during reset");
        }
        finally
        {
            _initialized = false;
            _adapterIndex = -1;
            IsAvailable = false;
        }

        try
        {
            Init();
            if (IsAvailable)
            {
                Log.Debug("AMD GPU monitor successfully re-initialized after reset");
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to reset AMD graphics monitor");
            IsAvailable = false;
        }
    }

    /// <summary>Reads the GPU temperature in degrees Celsius.</summary>
    /// <returns>Temperature in °C or 0 if unavailable.</returns>
    public float GetTempC()
    {
        if (!IsAvailable)
        {
            return 0;
        }

        int ret = _native.GetTemperature(_adapterIndex, out int tempMilliC);
        return ret.IsOk() ? tempMilliC / 1000f : 0;
    }

    /// <summary>Reads the GPU core usage percentage.</summary>
    /// <returns>Usage from 0-100 or 0 if unavailable.</returns>
    public float GetUsagePct()
    {
        if (!IsAvailable)
        {
            return 0;
        }

        int ret = _native.GetActivity(_adapterIndex, out int activityPct, out _);
        return ret.IsOk() ? activityPct : 0;
    }

    /// <summary>Reads the GPU core clock frequency in MHz.</summary>
    /// <returns>Core clock in MHz or 0 if unavailable.</returns>
    public float GetClockMHz()
    {
        if (!IsAvailable)
        {
            return 0;
        }

        int ret = _native.GetActivity(_adapterIndex, out _, out int coreClock100Hz);
        return ret.IsOk() ? coreClock100Hz / 100f : 0;
    }

    /// <summary>Reads the GPU memory clock frequency in MHz.</summary>
    /// <returns>Memory clock in MHz or 0 if unavailable.</returns>
    public float GetMemoryClockMHz()
    {
        if (!IsAvailable)
        {
            return 0;
        }

        int ret = _native.GetMemoryClockMHz(_adapterIndex, out float memClockMHz);
        return ret.IsOk() ? memClockMHz : 0;
    }

    /// <summary>Reads GPU VRAM usage in megabytes.</summary>
    /// <returns>A tuple of (usedMb, totalMb) or (0, 0) if unavailable.</returns>
    public (float usedMb, float totalMb) GetVram()
    {
        if (!IsAvailable)
        {
            return (0, 0);
        }

        int ret = _native.GetMemoryInfo(_adapterIndex, out long totalBytes, out long freeBytes);
        if (!ret.IsOk())
        {
            return (0, 0);
        }

        float totalMb = totalBytes / (1024f * 1024f);
        float usedMb = totalMb - freeBytes / (1024f * 1024f);
        return (usedMb, totalMb);
    }

    /// <summary>Reads the maximum power limit in watts.</summary>
    /// <returns>Power limit in W or 0 if unavailable.</returns>
    public float GetPowerLimitW()
    {
        if (!IsAvailable)
        {
            return 0;
        }

        int ret = _native.GetPowerLimit(_adapterIndex, out int maxMilliW, out _);
        return ret.IsOk() ? maxMilliW / 1000f : 0;
    }

    /// <summary>Reads the default (base) power limit in watts.</summary>
    /// <returns>Default power limit in W or 0 if unavailable.</returns>
    public float GetDefaultPowerLimitW()
    {
        if (!IsAvailable)
        {
            return 0;
        }

        int ret = _native.GetPowerLimit(_adapterIndex, out _, out int defaultMilliW);
        return ret.IsOk() ? defaultMilliW / 1000f : 0;
    }

    /// <summary>Reads both the default and maximum power limits in watts.</summary>
    /// <returns>Tuple of (defaultW, maxW), or (0, 0) if unavailable.</returns>
    public (float defaultW, float maxW) GetPowerLimitsW()
    {
        if (!IsAvailable)
        {
            return (0f, 0f);
        }

        int ret = _native.GetPowerLimit(_adapterIndex, out int maxMilliW, out int defaultMilliW);
        if (!ret.IsOk())
        {
            return (0f, 0f);
        }

        float defaultW = defaultMilliW > 0 ? defaultMilliW / 1000f : 0f;
        float maxW = maxMilliW > 0 ? maxMilliW / 1000f : 0f;
        return (defaultW, maxW);
    }

    /// <summary>Reads the current power draw in watts (default power limit).</summary>
    /// <returns>Power draw in W or 0 if unavailable.</returns>
    public float GetPowerDrawW()
    {
        return GetDefaultPowerLimitW();
    }

    /// <summary>Reads the GPU fan speed in RPM and percentage.</summary>
    /// <returns>Tuple of (rpm, pct), or (0, 0) if unavailable.</returns>
    public (int rpm, int pct) GetFanSpeed()
    {
        if (!IsAvailable)
        {
            return (0, 0);
        }

        int ret = _native.GetFanSpeed(_adapterIndex, out int rpm, out int pct);
        return ret.IsOk() ? (Math.Max(0, rpm), Math.Clamp(pct, 0, 100)) : (0, 0);
    }

    /// <summary>Reads active GPU thermal or power throttle indicators via ADL2 PMLog.</summary>
    /// <returns>Space-separated flags (<c>THRM</c>, <c>PWR</c>) or empty string.</returns>
    public string GetLimitReason()
    {
        if (!IsAvailable)
        {
            return string.Empty;
        }

        int ret = _native.GetThrottlerStatus(_adapterIndex, out int status);
        return ret.IsOk() ? FormatThrottleReason(status) : string.Empty;
    }

    /// <summary>Reads the GPU target thermal limit in degrees Celsius, or 0 if unavailable.</summary>
    public float GetThermalLimitC()
    {
        if (!IsAvailable)
        {
            return 0f;
        }

        int ret = _native.GetThermalLimitC(_adapterIndex, out float limitC);
        return ret.IsOk() && limitC is >= 65f and <= 120f ? limitC : 0f;
    }

    internal static string FormatThrottleReason(int status)
    {
        if (status == 0)
        {
            return string.Empty;
        }

        List<string> flags = [];
        if ((status & 0x01) != 0)
        {
            flags.Add("THRM");
        }
        if ((status & 0x02) != 0)
        {
            flags.Add("PWR");
        }
        return flags.Count > 0 ? string.Join(" ", flags) : string.Empty;
    }

    /// <summary>Releases the ADL interface and resets availability.</summary>
    public void Dispose()
    {
        if (_initialized)
        {
            _native.Destroy();
        }

        IsAvailable = false;
        _initialized = false;
    }
}

internal interface IAmdAdlNative
{
    int Create();
    int Destroy();
    int GetAdapterInfo(out int adapterIndex, out string adapterName);
    int GetTemperature(int adapterIndex, out int tempMilliC);
    int GetActivity(int adapterIndex, out int activityPct, out int coreClock100Hz);
    int GetMemoryClockMHz(int adapterIndex, out float memClockMHz) { memClockMHz = 0f; return -1; }
    int GetMemoryInfo(int adapterIndex, out long totalBytes, out long freeBytes);
    int GetPowerLimit(int adapterIndex, out int maxMilliW, out int defaultMilliW);
    int GetThrottlerStatus(int adapterIndex, out int throttlerStatus) { throttlerStatus = 0; return -1; }
    int GetFanSpeed(int adapterIndex, out int rpm, out int pct) { rpm = 0; pct = 0; return -1; }
    int GetThermalLimitC(int adapterIndex, out float limitC) { limitC = 0f; return -1; }
}

internal sealed class AmdAdlNativePInvoke : IAmdAdlNative
{
    public static readonly AmdAdlNativePInvoke Instance = new();
    private const int AdlPmLogThrottlerStatus = 35;
    private IntPtr _adl2Context;

    internal Func<int> CreateFunc { get; set; } = () => ADL_Main_Control_Create(ADL_Main_Memory_Alloc, 1);
    internal Func<int> DestroyFunc { get; set; } = ADL_Main_Control_Destroy;
    internal delegate int AdapterInfoDelegate(AdlAdapterInfo[] info, ref int count);
    internal AdapterInfoDelegate AdapterInfoFunc { get; set; } = ADL_Adapter_AdapterInfo_Get;
    internal delegate int TemperatureDelegate(int adapterIndex, int thermalControllerIndex, ref AdlTemperature temp);
    internal TemperatureDelegate TemperatureFunc { get; set; } = ADL_Overdrive5_Temperature_Get;
    internal delegate int ActivityDelegate(int adapterIndex, ref AdlPmActivity activity);
    internal ActivityDelegate ActivityFunc { get; set; } = ADL_Overdrive5_CurrentActivity_Get;
    internal delegate int MemoryInfoDelegate(int adapterIndex, ref AdlMemoryInfo memoryInfo);
    internal MemoryInfoDelegate MemoryInfoFunc { get; set; } = ADL_Adapter_MemoryInfo_Get;
    internal delegate int PowerLimitDelegate(int adapterIndex, int defaultOrZero, ref AdlPowerLimitInfo powerLimitInfo);
    internal PowerLimitDelegate PowerLimitFunc { get; set; } = ADL_Overdrive5_PowerLimit_Get;

    internal void ResetHooks()
    {
        CreateFunc = () => ADL_Main_Control_Create(ADL_Main_Memory_Alloc, 1);
        DestroyFunc = ADL_Main_Control_Destroy;
        AdapterInfoFunc = ADL_Adapter_AdapterInfo_Get;
        TemperatureFunc = ADL_Overdrive5_Temperature_Get;
        ActivityFunc = ADL_Overdrive5_CurrentActivity_Get;
        MemoryInfoFunc = ADL_Adapter_MemoryInfo_Get;
        PowerLimitFunc = ADL_Overdrive5_PowerLimit_Get;
    }

    public int Create()
    {
        try { return CreateFunc(); }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to initialize AMD display library (ADL_Main_Control_Create)");
            return -1;
        }
    }

    public int Destroy()
    {
        try
        {
            if (_adl2Context != IntPtr.Zero)
            {
                try { _ = ADL2_Main_Control_Destroy(_adl2Context); }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
                {
                    Log.Debug(ex, "ADL2_Main_Control_Destroy unavailable");
                }
                _adl2Context = IntPtr.Zero;
            }
            return DestroyFunc();
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to destroy AMD display library handle (ADL_Main_Control_Destroy)");
            return -1;
        }
    }

    public int GetAdapterInfo(out int adapterIndex, out string adapterName)
    {
        adapterIndex = -1;
        adapterName = string.Empty;
        try
        {
            int count = 0;
            AdlAdapterInfo[] info = new AdlAdapterInfo[16];
            for (int j = 0; j < info.Length; j++)
            {
                info[j].iSize = Marshal.SizeOf<AdlAdapterInfo>();
            }
            int ret = AdapterInfoFunc(info, ref count);
            if (ret == 0 && count > 0)
            {
                for (int j = 0; j < count && j < info.Length; j++)
                {
                    if (info[j].iPresent > 0 && !string.IsNullOrEmpty(info[j].strAdapterName))
                    {
                        adapterIndex = info[j].iAdapterIndex;
                        adapterName = info[j].strAdapterName ?? string.Empty;
                        return 0;
                    }
                }
                adapterIndex = info[0].iAdapterIndex;
                adapterName = info[0].strAdapterName ?? string.Empty;
                return 0;
            }
            return ret != 0 ? ret : -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to retrieve AMD adapter information");
            return -1;
        }
    }

    public int GetTemperature(int adapterIndex, out int tempMilliC)
    {
        tempMilliC = 0;
        try
        {
            AdlTemperature temp = default;
            temp.iSize = Marshal.SizeOf<AdlTemperature>();
            int ret = TemperatureFunc(adapterIndex, 0, ref temp);
            if (ret == 0)
            {
                tempMilliC = temp.iTemperature;
            }

            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to retrieve AMD adapter temperature");
            return -1;
        }
    }

    public int GetActivity(int adapterIndex, out int activityPct, out int coreClock100Hz)
    {
        activityPct = 0;
        coreClock100Hz = 0;
        try
        {
            AdlPmActivity activity = default;
            activity.iSize = Marshal.SizeOf<AdlPmActivity>();
            int ret = ActivityFunc(adapterIndex, ref activity);
            if (ret == 0)
            {
                activityPct = activity.iActivityPercent;
                coreClock100Hz = activity.iCoreClock;
            }
            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to retrieve AMD adapter activity");
            return -1;
        }
    }

    public int GetMemoryClockMHz(int adapterIndex, out float memClockMHz)
    {
        memClockMHz = 0f;
        try
        {
            AdlPmActivity activity = default;
            activity.iSize = Marshal.SizeOf<AdlPmActivity>();
            int ret = ActivityFunc(adapterIndex, ref activity);
            if (ret == 0)
            {
                int raw = activity.iMemoryClock1 > 0 ? activity.iMemoryClock1 : activity.iMemoryClock;
                memClockMHz = raw > 0 ? raw / 100f : 0f;
            }
            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to retrieve AMD adapter memory clock");
            return -1;
        }
    }

    public int GetMemoryInfo(int adapterIndex, out long totalBytes, out long freeBytes)
    {
        totalBytes = 0;
        freeBytes = 0;
        try
        {
            AdlMemoryInfo mem = new();
            int ret = MemoryInfoFunc(adapterIndex, ref mem);
            if (ret == 0)
            {
                totalBytes = mem.iMemorySize;
                freeBytes = mem.iFreeMemorySize;
            }
            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to retrieve AMD adapter memory information");
            return -1;
        }
    }

    public int GetPowerLimit(int adapterIndex, out int maxMilliW, out int defaultMilliW)
    {
        maxMilliW = 0;
        defaultMilliW = 0;
        try
        {
            AdlPowerLimitInfo pli = default;
            int ret = PowerLimitFunc(adapterIndex, 0, ref pli);
            if (ret == 0)
            {
                maxMilliW = pli.iMax;
                defaultMilliW = pli.iDefault;
            }
            return ret;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to retrieve AMD adapter power limit");
            return -1;
        }
    }

    public int GetThrottlerStatus(int adapterIndex, out int throttlerStatus)
    {
        throttlerStatus = 0;
        try
        {
            if (_adl2Context == IntPtr.Zero && ADL2_Main_Control_Create(ADL_Main_Memory_Alloc, 1, out _adl2Context) != 0)
            {
                _adl2Context = IntPtr.Zero;
                return -1;
            }

            AdlPmLogDataOutput output = new()
            {
                Size = Marshal.SizeOf<AdlPmLogDataOutput>(),
                Sensors = new AdlSingleSensorData[256],
            };
            int ret = ADL2_New_QueryPMLogData_Get(_adl2Context, adapterIndex, ref output);
            if (ret == 0 && output.Sensors is { Length: > AdlPmLogThrottlerStatus } && output.Sensors[AdlPmLogThrottlerStatus].Supported != 0)
            {
                throttlerStatus = output.Sensors[AdlPmLogThrottlerStatus].Value;
                return 0;
            }
            return ret != 0 ? ret : -1;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Debug(ex, "ADL2 PMLog throttler status unavailable");
            return -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to retrieve AMD adapter throttler status");
            return -1;
        }
    }

    public int GetFanSpeed(int adapterIndex, out int rpm, out int pct)
    {
        rpm = 0;
        pct = 0;
        try
        {
            AdlFanSpeedValue fanRpm = new() { iSize = Marshal.SizeOf<AdlFanSpeedValue>(), iSpeedType = 2 };
            int retRpm = ADL_Overdrive5_FanSpeed_Get(adapterIndex, 0, ref fanRpm);
            if (retRpm == 0 && fanRpm.iFanSpeed > 0)
            {
                rpm = fanRpm.iFanSpeed;
            }

            AdlFanSpeedValue fanPct = new() { iSize = Marshal.SizeOf<AdlFanSpeedValue>(), iSpeedType = 1 };
            int retPct = ADL_Overdrive5_FanSpeed_Get(adapterIndex, 0, ref fanPct);
            if (retPct == 0 && fanPct.iFanSpeed >= 0)
            {
                pct = fanPct.iFanSpeed;
            }

            return retRpm == 0 || retPct == 0 ? 0 : -1;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Debug(ex, "ADL_Overdrive5_FanSpeed_Get unavailable");
            return -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to retrieve AMD adapter fan speed");
            return -1;
        }
    }

    public int GetThermalLimitC(int adapterIndex, out float limitC)
    {
        limitC = 0f;
        try
        {
            int ret = ADL_Overdrive6_TargetTemperatureData_Get(adapterIndex, out _, out int targetTempC);
            if (ret == 0 && targetTempC is >= 65 and <= 120)
            {
                limitC = targetTempC;
                return 0;
            }
            return ret != 0 ? ret : -1;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Debug(ex, "ADL target temperature API unavailable");
            return -1;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to retrieve AMD adapter thermal limit");
            return -1;
        }
    }

    private delegate IntPtr ADL_Main_Memory_AllocDelegate(int size);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Main_Control_Create(ADL_Main_Memory_AllocDelegate callback, int enumConnectedAdapters);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Main_Control_Destroy();

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Adapter_AdapterInfo_Get([In, Out] AdlAdapterInfo[] info, ref int count);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Overdrive6_TargetTemperatureData_Get(int iAdapterIndex, out int lpCurrentTemp, out int lpTargetTemp);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Overdrive5_Temperature_Get(int adapterIndex, int thermalControllerIndex, ref AdlTemperature temp);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Overdrive5_CurrentActivity_Get(int adapterIndex, ref AdlPmActivity activity);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Adapter_MemoryInfo_Get(int adapterIndex, ref AdlMemoryInfo memoryInfo);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Overdrive5_PowerLimit_Get(int adapterIndex, int defaultOrZero, ref AdlPowerLimitInfo powerLimitInfo);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_Main_Control_Create(ADL_Main_Memory_AllocDelegate callback, int enumConnectedAdapters, out IntPtr context);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_Main_Control_Destroy(IntPtr context);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapterIndex, ref AdlPmLogDataOutput output);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Overdrive5_FanSpeed_Get(int adapterIndex, int thermalControllerIndex, ref AdlFanSpeedValue fanSpeedValue);

    private static IntPtr ADL_Main_Memory_Alloc(int size)
    {
        return Marshal.AllocHGlobal(size);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AdlAdapterInfo
    {
        public int iSize;
        public int iAdapterIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string? strUDID;
        public int iBusNumber;
        public int iDeviceNumber;
        public int iFunctionNumber;
        public int iVendorID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string? strAdapterName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string? strDisplayName;
        public int iPresent;
        public int iExist;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string? strDriverPath;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string? strDriverPathExt;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string? strPNPString;
        public int iOSDisplayIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AdlTemperature
    {
        public int iSize;
        public int iTemperature;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AdlPmActivity
    {
        public int iSize;
        public int iEngineClock;
        public int iMemoryClock;
        public int iVddc;
        public int iActivityPercent;
        public int iCurrentPerformanceLevel;
        public int iCurrentBusSpeed;
        public int iCurrentBusLanes;
        public int iMaxBusLanes;
        public int iExtActivityPercent;
        public int iCoreClock;
        public int iMemoryClock1;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AdlMemoryInfo
    {
        public int iMemorySize;
        public int iMemoryType;
        public int iMemoryBandwidth;
        public int iFreeMemorySize;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AdlPowerLimitInfo
    {
        public int iMin;
        public int iMax;
        public int iDefault;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AdlSingleSensorData
    {
        public int Supported;
        public int Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AdlPmLogDataOutput
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public AdlSingleSensorData[] Sensors;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AdlFanSpeedValue
    {
        public int iSize;
        public int iSpeedType;
        public int iFanSpeed;
        public int iFlags;
    }
}

file static class AdlExtensions
{
    public static bool IsOk(this int ret)
    {
        return ret == 0;
    }
}