using System.Collections.Concurrent;
using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LocalTelemetry.Core.Hardware.PawnIo;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Models;
using LocalTelemetry.Core.Config;
using System.Text.RegularExpressions;

namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Polls CPU, RAM, GPU, Disk and network metrics.
/// Sources:
///   CPU %    → GetSystemTimes (kernel32 single call, no COM)
///   CPU temp → PawnIO IntelMSR (Intel MSR) / RyzenSMU (AMD SMU)
///   CPU freq → PawnIO APERF/MPERF MSR delta, Intel Power Gadget fallback
///   RAM      → GlobalMemoryStatusEx
///   GPU %    → NVML (NVIDIA) / ADL (AMD)
///   GPU temp → NvGpuMonitor (NVAPI, user-mode)
///   Network  → NetworkInterface.GetIPv4Statistics() delta on active adapter
///   Disk I/O → PDH "PhysicalDisk\Disk * Bytes/sec\_Total"
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class HardwareMonitor : IDisposable
{
    private readonly Config.AppSettings _cfg;
    private readonly ISystemInfo _sysInfo;
    private readonly IPawnIoManager _pawnIoManager;
    private readonly Timer? _timer;
    private int _isPolling;

    // PDH counters (disk only; CPU uses GetSystemTimes)
    private PerformanceCounter? _diskRead;
    private PerformanceCounter? _diskWrite;
    private List<(PerformanceCounter read, PerformanceCounter write)>? _perDiskCounters;

    // Network via NetworkInterface.GetIPv4Statistics delta
    private const string UnsetPreferredNic = "~~unset~~";
    private string? _nicInstanceName;
    private string _lastPreferredNic = UnsetPreferredNic;
    private string? _lastBoundNicId;
    private NetworkInterface? _nicInterface;
    private long _prevRx, _prevTx;
    private DateTime _prevNicTime;
    private bool _nicPrimed;
    private string _primaryDiskType = string.Empty;
    private List<string> _diskBusTypes = [];
    private List<int> _diskIndices = [];
    private readonly Dictionary<int, int?> _cachedDiskTemps = [];
    private DateTime _lastDiskTempQuery = DateTime.MinValue;
    private List<GpuProcessInfo> _cachedGpuProcesses = [];
    private DateTime _lastGpuProcessQuery = DateTime.MinValue;

    // GetSystemTimes fallback state
    private long _prevIdle, _prevKernel, _prevUser;
    private float _prevCpuPct;
    private bool _hasPrevTimes;

    // CPU max frequency (from CallNtPowerInformation)
    private uint _maxCpuMhz;

    // NVML GPU monitor
    private NvGpuMonitor? _nvGpu;

    // Intel GPU monitor (IGCL)
    private IntelGpuMonitor? _intelGpu;

    // AMD GPU monitor (ADL)
    private AmdGpuMonitor? _amdGpu;

    // WDDM GPU monitor (D3DKMTQueryStatistics, like Task Manager)
    private WddmGpuMonitor? _wddmGpu;

    // OEM WMI fan monitor (laptops)
    private OemFanMonitor? _oemFan;

    // Vendor CPU temp - Intel Power Gadget, signed by Intel
    private IntelPowerGadget? _intelPwrGadget;

    // PawnIO - EV-signed kernel driver for MSR/SMU access
    internal static IPawnIoTransport? SharedPawnIoDevice { get; set; }
    private IPawnIoTransport? _pawnIoDevice;
    private IntelMsrReader? _intelMsr;
    private AmdMsrReader? _amdMsr;

    // APERF/MPERF frequency (delta over poll interval)
    private ulong _prevAperf, _prevMperf;
    private bool _hasMsrFreqPrimed;

    // RAPL CPU power (energy delta over poll interval)
    private double _energyUnit;          // joules per LSB (from MSR_RAPL_POWER_UNIT)
    private double _powerUnitDivisor = 1; // power divisor (from MSR_RAPL_POWER_UNIT bits 3:0)
    private ulong _prevPkgEnergy;
    private DateTime _prevEnergyTime;
    private bool _hasEnergyPrimed;
    private ulong _prevGpuEnergy;
    private DateTime _prevGpuEnergyTime;
    private bool _hasGpuEnergyPrimed;

    private const string IntelVendor = "Intel";
    private const string AmdVendor = "AMD";
    private const string NvidiaVendor = "NVIDIA";
    private const string PhysicalDiskCategory = "PhysicalDisk";
    private const string IoctlReadMsrCommand = "ioctl_read_msr";

    private string _cpuVendor = string.Empty;
    private string _gpuVendor = string.Empty;
    private string _gpuName = string.Empty;

    /// <summary>Gets whether an active dedicated graphics card is present.</summary>
    public bool HasDedicatedGpu { get; private set; }

    /// <summary>Cached probe snapshot from the most recent <see cref="HardwareMonitor"/> initialization.</summary>
    public static TelemetryProbeSnapshot? CachedProbeSnapshot { get; private set; }

    /// <summary>Most recent telemetry snapshot produced by polling or demo mode.</summary>
    public static TelemetrySnapshot? LatestSnapshot { get; set; }

    /// <summary>Configures demo mode probe and snapshot state and suppresses hardware polling.</summary>
    public static void ConfigureDemoMode(TelemetryProbeSnapshot probes, TelemetrySnapshot initialSnapshot)
    {
        SuppressTimerForTesting = true;
        CachedProbeSnapshot = probes;
        LatestSnapshot = initialSnapshot;
    }

    // One-shot logging flags (prevent per-tick repeat warnings)
    private int _onceCpuTempIntelMsrNull;
    private int _onceCpuTempIntelMsrNotAvail;
    private int _onceCpuTempIntelMsrZero;
    private int _onceCpuTempAmdMsrNull;
    private int _onceCpuTempAmdMsrNotAvail;
    private int _onceCpuTempAmdMsrZero;
    private int _onceCpuTempUnknownVendor;

    // Battery
    private ManagementObjectSearcher? _batterySearcher;
    private long _lastBatteryMwH;
    private DateTime _lastBatteryPollTime;
    private bool _hasBatteryPrimed;

    /// <summary>Occurs when a new hardware telemetry snapshot is collected.</summary>
    public event Action<TelemetrySnapshot>? SnapshotReady;
    internal static bool SuppressTimerForTesting { get; set; }
    internal static int PowerResumeWarmUpDelayMs { get; set; } = 3000;
    internal static Func<(NetworkInterface? selected, bool hasGateway)>? SelectActiveNicOverride { get; set; }
    internal static Func<NativeMethods.SystemPowerStatus?>? SystemPowerStatusOverride { get; set; }
    internal static bool ThrowInInitFreqForTesting { get; set; }
    internal static bool ThrowInIntelPwrGadgetInitForTesting { get; set; }
    internal static bool ThrowInPawnIoInitForTesting { get; set; }
    internal static bool ThrowInGpuInitForTesting { get; set; }
    internal static bool ThrowInStorageDrivesInitForTesting { get; set; }
    internal static bool ThrowInPerDiskCountersForTesting { get; set; }
    internal static bool ThrowInReadCpuPctForTesting { get; set; }
    internal static bool ThrowInReadGpuPctForTesting { get; set; }
    internal static bool ThrowInReadBatteryForTesting { get; set; }
    internal static bool ThrowInReadMemoryForTesting { get; set; }
    internal static bool ThrowInPowerSuspendedForTesting { get; set; }
    internal static bool ThrowInPowerResumeWarmUpForTesting { get; set; }
    internal static bool ThrowInResetGpuForTesting { get; set; }
    internal static (long? chargeRate, long? dischargeRate)? MockBatteryRatesForTesting { get; set; }
    internal static bool ThrowInDisplaySettingsChangedForTesting { get; set; }
    internal static bool ThrowInNetworkChangeForTesting { get; set; }
    internal static bool ThrowInDevicePnPForTesting { get; set; }
    internal static bool ThrowInGatewayCheckForTesting { get; set; }
    internal static bool ThrowInPrimeNicForTesting { get; set; }
    internal string? ActiveGpuLuid { get; set; }

    private readonly IHardwareLifecycleManager _lifecycleManager;
    private volatile bool _isSuspended;
    private volatile bool _isPowerSuspended;
    private volatile bool _isSessionLocked;
    private volatile bool _needsPowerResumeWarmUp;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="HardwareMonitor"/> class.</summary>
    public HardwareMonitor(
        Config.AppSettings cfg,
        ISystemInfo? sysInfo = null,
        IPawnIoManager? pawnIoManager = null,
        IHardwareLifecycleManager? lifecycleManager = null)
    {
        _cfg = cfg;
        _sysInfo = sysInfo ?? new SystemInfoWrapper();
        _pawnIoManager = pawnIoManager ?? new PawnIoManagerWrapper();
        _lifecycleManager = lifecycleManager ?? HardwareLifecycleManager.Instance;

        _lifecycleManager.DisplayOrDriverChanged += OnDisplayOrDriverChanged;
        _lifecycleManager.PowerSuspended += OnPowerSuspended;
        _lifecycleManager.PowerResumed += OnPowerResumed;
        _lifecycleManager.NetworkTopologyChanged += OnNetworkTopologyChanged;
        _lifecycleManager.DevicePnPChanged += OnDevicePnPChanged;
        _lifecycleManager.SessionLockStateChanged += OnSessionLockStateChanged;

        try
        {
            InitCpuFreq();
            InitIntelPwrGadget();
            InitGpu();
            MonitoringConfig mc = _cfg.Monitoring;
            if (mc.EnableCpu)
            {
                InitPawnIo();
                Log.Debug($"Detected CPU {_sysInfo.GetCpuName()} ({_sysInfo.GetCpuCoreCount()} cores, {_sysInfo.GetCpuThreadCount()} threads, max clock {_sysInfo.GetCpuMaxSpeedMhz()} MHz)");
            }
            InitDiskType();

            if (mc.EnableDisk)
            {
                InitDiskCounters();
            }

            if (mc.EnableRam)
            {
                InitRamLogging();
            }

            InitBatteryLogging();

            int ms = Math.Max(100, _cfg.Monitoring.PollIntervalMs);
            if (!SuppressTimerForTesting)
            {
                _timer = new Timer(_ => Poll(), null, ms, ms);
            }

            // Prime NIC counters immediately so network shows real data from second poll
            if (_cfg.Monitoring.EnableNet)
            {
                EnsureNicCounters();
            }

            CachedProbeSnapshot = GetProbeSnapshot();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to initialize HardwareMonitor.");
        }
    }

    /// <summary>Captures the current runtime availability of all telemetry drivers and probes.</summary>
    public TelemetryProbeSnapshot GetProbeSnapshot()
    {
        bool isElevated = IsCurrentProcessElevated();
        string pawnIoPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO", "PawnIO.sys");
        bool pawnIoInstalled = _pawnIoDevice is not null || File.Exists(pawnIoPath);
        string srumPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sru", "SRUDB.dat");
        bool srumAvailable = isElevated && File.Exists(srumPath);

        return new TelemetryProbeSnapshot(
            IsElevated: isElevated,
            PawnIoInstalled: pawnIoInstalled,
            PawnIoConnected: _pawnIoDevice is not null,
            NvmlActive: _nvGpu?.IsAvailable ?? false,
            AdlActive: _amdGpu?.IsAvailable ?? false,
            IgclActive: _intelGpu?.IsAvailable ?? false,
            WddmActive: _wddmGpu?.IsAvailable ?? false,
            IntelPowerGadgetActive: _intelPwrGadget?.IsAvailable ?? false,
            SrumAvailable: srumAvailable);
    }

    private static bool IsCurrentProcessElevated()
    {
        try
        {
            using System.Security.Principal.WindowsIdentity identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            System.Security.Principal.WindowsPrincipal principal = new(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed checking process elevation");
            return false;
        }
    }

    private void InitDiskCounters()
    {
        _diskRead = new PerformanceCounter(PhysicalDiskCategory, "Disk Read Bytes/sec", "_Total");
        _diskWrite = new PerformanceCounter(PhysicalDiskCategory, "Disk Write Bytes/sec", "_Total");
        _perDiskCounters = CreatePerDiskCounters();
        if (_perDiskCounters is not null)
        {
            List<(string?, string?)> archPairs = [.. _diskBusTypes.Select(b => ((string?)null, (string?)b))];
            List<string> archLabels = ComputeDiskArchitectureLabels(archPairs);
            for (int i = 0; i < _perDiskCounters.Count; i++)
            {
                string label = i < archLabels.Count ? archLabels[i] : $"Disk {i + 1}";
                Metrics.RegisterDisk($"disk{i}", label);
            }
        }
    }



    private void InitRamLogging()
    {
        double installedGb = _sysInfo.GetInstalledRamGb();
        NativeMethods.MemoryStatusEx memStatus = new() { dwLength = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>() };
        if (NativeMethods.GlobalMemoryStatusEx(ref memStatus) && memStatus.ullTotalPhys > 0)
        {
            double usableGb = memStatus.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
            Log.Debug($"Installed system memory {installedGb:F1} GB ({usableGb:F1} GB usable)");
        }
        else
        {
            Log.Debug($"Installed system memory {installedGb:F1} GB");
        }
    }

    private void InitBatteryLogging()
    {
        if (_sysInfo.HasBattery())
        {
            Log.Debug($"Battery detected {_sysInfo.GetBatteryManufacturer()} {_sysInfo.GetBatteryDeviceName()}, design capacity {_sysInfo.GetBatteryDesignCapacity()}");
        }
        else
        {
            Log.Debug("Battery not detected");
        }
    }

    // Init helpers
    private void InitCpuFreq()
    {
        try
        {
            if (ThrowInInitFreqForTesting)
            {
                throw new InvalidOperationException("Simulated init freq error");
            }

            int count = Environment.ProcessorCount;
            int size = count * Marshal.SizeOf<NativeMethods.ProcessorPowerInformation>();
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                int ret = NativeMethods.CallNtPowerInformation(
                    NativeMethods.ProcessorInformation, IntPtr.Zero, 0, buf, size);
                if (ret == 0)
                {
                    uint maxMhz = 0;
                    for (int i = 0; i < count; i++)
                    {
                        NativeMethods.ProcessorPowerInformation ppi = Marshal.PtrToStructure<NativeMethods.ProcessorPowerInformation>(
                            buf + i * Marshal.SizeOf<NativeMethods.ProcessorPowerInformation>());
                        if (ppi.MaxMhz > maxMhz)
                        {
                            maxMhz = ppi.MaxMhz;
                        }
                    }
                    _maxCpuMhz = maxMhz;
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to query processor frequency via power information");
        }
    }

    private void InitIntelPwrGadget()
    {
        try
        {
            if (ThrowInIntelPwrGadgetInitForTesting)
            {
                throw new InvalidOperationException("Simulated Intel Power Gadget init error");
            }

            _intelPwrGadget = new IntelPowerGadget();
            if (_intelPwrGadget.IsAvailable)
            {
                Log.Info("Intel Power Gadget detected and active for CPU telemetry");
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to initialize Intel Power Gadget");
        }
    }

    private void InitPawnIo()
    {
        try
        {
            if (ThrowInPawnIoInitForTesting)
            {
                throw new InvalidOperationException("Simulated PawnIO init error");
            }

            if (TryConnectPawnIo(out IPawnIoTransport? device, isInitialProbe: true))
            {
                SetupCpuSensors(device!);
                return;
            }

            Log.Info("Hardware telemetry driver is not installed, attempting automatic setup");
            if (!_pawnIoManager.TryInstall() || !_pawnIoManager.StartDriverService())
            {
                Log.Error("Hardware driver is unavailable (manual setup available at https://pawnio.eu)");
                return;
            }

            if (TryConnectPawnIo(out device, isInitialProbe: false))
            {
                SetupCpuSensors(device!);
                return;
            }

            Log.Error("Hardware driver is unavailable (manual setup available at https://pawnio.eu)");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Hardware driver initialization failed");
        }
    }

    private bool TryConnectPawnIo(out IPawnIoTransport? device, bool isInitialProbe)
    {
        device = _pawnIoManager.TryCreate();
        if (device is not null)
        {
            return true;
        }

        if (isInitialProbe)
        {
            if (!_pawnIoManager.StartDriverService())
            {
                device = null;
                return false;
            }

            for (int i = 0; i < 5; i++)
            {
                Thread.Sleep(100);
                device = _pawnIoManager.TryCreate();
                if (device is not null)
                {
                    return true;
                }
            }

            device = null;
            return false;
        }

        for (int retry = 0; retry < 10; retry++)
        {
            Thread.Sleep(500);
            device = _pawnIoManager.TryCreate();
            if (device is not null)
            {
                return true;
            }
        }

        device = null;
        return false;
    }

    private void SetupCpuSensors(IPawnIoTransport device)
    {
        _pawnIoDevice = device;
        SharedPawnIoDevice = device;

        if (_cpuVendor == IntelVendor)
        {
            InitIntelSensors(device);
        }
        else if (_cpuVendor == AmdVendor)
        {
            InitAmdSensors(device);
        }
        else
        {
            Log.Info($"Unknown processor vendor '{_cpuVendor}', skipping sensor module load");
            Log.Debug("Hardware telemetry driver device initialized successfully");
        }
    }

    private void InitIntelSensors(IPawnIoTransport device)
    {
        byte[]? intelBlob = _pawnIoManager.LoadResourceBytes("IntelMSR.bin");
        if (intelBlob is not null && _pawnIoManager.LoadModule(device, intelBlob))
        {
            _intelMsr = new IntelMsrReader(device);
            Log.Info(_intelMsr.IsAvailable ? "Sensor driver Intel MSR ready" : "Sensor driver Intel MSR unavailable");
            CacheCpuTdp();
        }
    }

    private void InitAmdSensors(IPawnIoTransport device)
    {
        byte[]? amdBlob = _pawnIoManager.LoadResourceBytes("AMDFamily17.bin");
        if (amdBlob is not null && _pawnIoManager.LoadModule(device, amdBlob))
        {
            _amdMsr = new AmdMsrReader(device);
            Log.Info(_amdMsr.IsAvailable ? "Sensor driver AMD MSR & SMN ready" : "Sensor driver AMD MSR unavailable");
        }
        else
        {
            byte[]? ryzenBlob = _pawnIoManager.LoadResourceBytes("RyzenSMU.bin");
            if (ryzenBlob is not null && _pawnIoManager.LoadModule(device, ryzenBlob))
            {
                _amdMsr = new AmdMsrReader(device);
                Log.Info(_amdMsr.IsAvailable ? "Sensor driver AMD Ryzen SMU ready" : "Sensor driver AMD Ryzen SMU unavailable");
            }
        }
    }

    private void InitNvGpu()
    {
        try
        {
            if (ThrowInGpuInitForTesting)
            {
                throw new InvalidOperationException("Simulated NV GPU init error");
            }

            _nvGpu = new NvGpuMonitor();
        }
        catch (Exception ex) { Log.Error(ex, "Failed to initialize NVIDIA graphics monitor"); _nvGpu = null; }
    }

    private void InitIntelGpu()
    {
        try
        {
            if (ThrowInGpuInitForTesting)
            {
                throw new InvalidOperationException("Simulated Intel GPU init error");
            }

            _intelGpu = new IntelGpuMonitor();
            if (_intelGpu.IsAvailable)
            {
                Log.Debug($"Intel graphics adapter initialized ({_intelGpu.GpuName})");
            }
        }
        catch (Exception ex) { Log.Error(ex, "Failed to initialize Intel graphics monitor"); _intelGpu = null; }
    }

    private void InitWddmGpu()
    {
        try
        {
            if (ThrowInGpuInitForTesting)
            {
                throw new InvalidOperationException("Simulated WDDM GPU init error");
            }

            _wddmGpu = new WddmGpuMonitor();
            if (_wddmGpu.IsAvailable)
            {
                Log.Debug("Windows graphics display driver monitor ready");
            }
            else
            {
                Log.Warn("Windows graphics driver monitor unavailable, falling back to vendor monitor");
            }
        }
        catch (Exception ex) { Log.Error(ex, "Failed to initialize Windows graphics driver monitor"); _wddmGpu = null; }
    }

    private void InitAmdGpu()
    {
        try
        {
            if (ThrowInGpuInitForTesting)
            {
                throw new InvalidOperationException("Simulated AMD GPU init error");
            }

            _amdGpu = new AmdGpuMonitor();
            if (_amdGpu.IsAvailable)
            {
                Log.Debug($"Detected AMD graphics adapter {_amdGpu.GpuName}");
            }
        }
        catch (Exception ex) { Log.Error(ex, "Failed to initialize AMD graphics monitor"); _amdGpu = null; }
    }

    private void InitGpu()
    {
        DetectCpuVendor();

        Guid displayGuid = NativeMethods.GUID_DISPLAY;
        EnumerateDisplayAdaptersWithFlags(displayGuid, NativeMethods.DIGCF_PRESENT);

        // If no dedicated adapter was found with DIGCF_PRESENT, check all installed adapters (e.g. asleep in D3cold)
        if (!HasDedicatedGpu)
        {
            EnumerateDisplayAdaptersWithFlags(displayGuid, 0);
        }

        // If still not found, check cached hardware state from previous runs
        if (!HasDedicatedGpu)
        {
            TryRestoreDedicatedGpuFromPreviousState();
        }

        string adapterLog = FormatActiveGpuAdapterLog(_gpuName, _gpuVendor, HasDedicatedGpu);
        Log.Info($"Active graphics adapter is {adapterLog}");
        InitWddmGpu();
        ActiveGpuLuid = WddmGpuMonitor.GetAdapterLuid(_gpuName);
        InitVendorGpuMonitor();
    }

    private void EnumerateDisplayAdaptersWithFlags(Guid displayGuid, uint flags)
    {
        IntPtr devInfoSet = NativeMethods.SetupDiGetClassDevs(ref displayGuid, IntPtr.Zero, IntPtr.Zero, flags);
        if (devInfoSet.ToInt64() == -1)
        {
            return;
        }

        try
        {
            EnumerateDisplayAdapters(devInfoSet);
        }
        finally
        {
            NativeMethods.SetupDiDestroyDeviceInfoList(devInfoSet);
        }
    }

    private void TryRestoreDedicatedGpuFromPreviousState()
    {
        HardwareState? prevState = HardwareInventory.ReadPreviousState();
        if (prevState?.Graphics is not { Count: > 0 })
        {
            return;
        }

        string? prevDed = prevState.Graphics.FirstOrDefault(g => g.Contains("(Dedicated", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(prevDed))
        {
            return;
        }

        string vendor = IntelVendor;
        if (prevDed.Contains(NvidiaVendor, StringComparison.OrdinalIgnoreCase))
        {
            vendor = NvidiaVendor;
        }
        else if (prevDed.Contains(AmdVendor, StringComparison.OrdinalIgnoreCase))
        {
            vendor = AmdVendor;
        }

        int parenIdx = prevDed.IndexOf(" (Dedicated", StringComparison.OrdinalIgnoreCase);
        string name = parenIdx > 0 ? prevDed[..parenIdx] : prevDed;

        HasDedicatedGpu = true;
        _gpuVendor = vendor;
        _gpuName = name;
        if (vendor == NvidiaVendor)
        {
            InitNvGpu();
        }
        else if (vendor == AmdVendor)
        {
            InitAmdGpu();
        }
    }

    private static string FormatActiveGpuAdapterLog(string gpuName, string gpuVendor, bool hasDedicatedGpu)
    {
        string kind = hasDedicatedGpu ? "Dedicated" : "Integrated";
        return (gpuName, gpuVendor) switch
        {
            ({ Length: > 0 }, _) => $"{gpuName} ({kind}, {gpuVendor})",
            (_, { Length: > 0 }) => $"{gpuVendor} ({kind})",
            _ => "None",
        };
    }

    private void EnumerateDisplayAdapters(IntPtr devInfoSet)
    {
        NativeMethods.SpDevinfoData devInfo = new()
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.SpDevinfoData>()
        };
        uint i = 0;
        string? firstIntegratedVendor = null;
        string firstIntegratedName = string.Empty;
        bool foundDedicated = false;

        while (NativeMethods.SetupDiEnumDeviceInfo(devInfoSet, i++, ref devInfo))
        {
            string name = GetDevProp(devInfoSet, devInfo, NativeMethods.SPDRP_DEVICEDESC);
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            string hwId = GetDevProp(devInfoSet, devInfo, NativeMethods.SPDRP_HARDWAREID);
            string? vendor = DetectGpuVendor(hwId, name);
            if (vendor is null)
            {
                continue;
            }

            bool dedicated = IsDedicatedAdapter(vendor, name, devInfoSet, devInfo);
            Log.Debug($"Detected graphics adapter '{name}' (Vendor {vendor}, dedicated {dedicated})");

            if (dedicated)
            {
                foundDedicated = true;
                if (TrySelectActiveGpuAdapter(vendor, name, true))
                {
                    HasDedicatedGpu = true;
                    return;
                }
            }
            else if (firstIntegratedVendor is null)
            {
                firstIntegratedVendor = vendor;
                firstIntegratedName = name;
            }
        }

        if (foundDedicated)
        {
            HasDedicatedGpu = true;
        }
        else if (!HasDedicatedGpu && firstIntegratedVendor is not null)
        {
            HasDedicatedGpu = false;
            _gpuVendor = firstIntegratedVendor;
            _gpuName = firstIntegratedName;
        }
    }

    private bool TrySelectActiveGpuAdapter(string vendor, string name, bool dedicated)
    {
        if (vendor == NvidiaVendor)
        {
            _gpuVendor = NvidiaVendor;
            _gpuName = name;
            if (dedicated)
            {
                InitNvGpu();
                return true;
            }
        }
        else if (vendor == AmdVendor && dedicated && _gpuVendor != NvidiaVendor)
        {
            _gpuVendor = AmdVendor;
            _gpuName = name;
        }
        else if (vendor == IntelVendor && (dedicated || string.IsNullOrEmpty(_gpuVendor)) && _gpuVendor != NvidiaVendor && (_gpuVendor != AmdVendor || dedicated))
        {
            _gpuVendor = IntelVendor;
            _gpuName = name;
        }

        return false;
    }

    internal static bool IsKnownIntegratedGpu(string name, string? vendor)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        if (vendor == IntelVendor)
        {
            return !name.Contains("Arc", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("DG1", StringComparison.OrdinalIgnoreCase);
        }

        if (vendor == AmdVendor)
        {
            bool isDiscreteAmd = name.Contains("RX", StringComparison.OrdinalIgnoreCase)
                || name.Contains("PRO", StringComparison.OrdinalIgnoreCase)
                || name.Contains("VII", StringComparison.OrdinalIgnoreCase)
                || name.Contains("WX", StringComparison.OrdinalIgnoreCase);

            return !isDiscreteAmd && (name.Contains("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Radeon Graphics", StringComparison.OrdinalIgnoreCase)
                || System.Text.RegularExpressions.Regex.IsMatch(name,
                    @"\b(Vega \d+|\d{3}M)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(250)));
        }

        return false;
    }

    private static bool IsDedicatedAdapter(string? vendor, string name, IntPtr devInfoSet, NativeMethods.SpDevinfoData devInfo)
    {
        return !IsKnownIntegratedGpu(name, vendor) && (vendor == NvidiaVendor
            || (vendor == IntelVendor && name.Contains("Arc", StringComparison.OrdinalIgnoreCase))
            || (vendor == AmdVendor && System.Text.RegularExpressions.Regex.IsMatch(name,
                @"\b(RX|PRO|VII|WX|W[36]\d{3})\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(250)))
            || IsDiscreteBus(devInfoSet, devInfo));
    }

    private void InitVendorGpuMonitor()
    {
        if (HasDedicatedGpu)
        {
            if (_gpuVendor == NvidiaVendor) { return; }
            if (_gpuVendor == AmdVendor) { InitAmdGpu(); return; }
            Log.Debug("No compatible dedicated GPU monitor found");
            return;
        }

        // Integrated GPU monitoring is strictly for systems with NO dedicated GPU
        if (_gpuVendor == IntelVendor) { InitIntelGpu(); }
        else
        {
            Log.Debug("No compatible GPU monitor found");
        }
    }

    private static bool IsDiscreteBus(IntPtr devInfoSet, NativeMethods.SpDevinfoData devInfo)
    {
        string loc = GetDevProp(devInfoSet, devInfo, NativeMethods.SPDRP_LOCATION_INFORMATION);
        if (string.IsNullOrEmpty(loc))
        {
            return false;
        }

        Match m = System.Text.RegularExpressions.Regex.Match(loc, @"(?i)PCI\s*bus\s*(\d+)", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(250));
        return m.Success && int.TryParse(m.Groups[1].Value, out int bus) && bus > 0;
    }

    private static string GetDevProp(IntPtr devInfoSet, NativeMethods.SpDevinfoData devInfo, uint property)
    {
        IntPtr buf = Marshal.AllocHGlobal(2048);
        try
        {
            if (NativeMethods.SetupDiGetDeviceRegistryProperty(devInfoSet, ref devInfo, property,
                    out _, buf, 2048, out _))
            {
                return Marshal.PtrToStringUni(buf) ?? "";
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
        return "";
    }

    private static string? DetectGpuVendor(string hwId, string name)
    {
        return (hwId, name) switch
        {
            _ when hwId.Contains("VEN_10DE") || name.Contains(NvidiaVendor, StringComparison.OrdinalIgnoreCase) => NvidiaVendor,
            _ when hwId.Contains("VEN_1002") || name.Contains(AmdVendor, StringComparison.OrdinalIgnoreCase) || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase) => AmdVendor,
            _ when hwId.Contains("VEN_8086") || name.Contains(IntelVendor, StringComparison.OrdinalIgnoreCase) => IntelVendor,
            _ => null,
        };
    }

    private void DetectCpuVendor()
    {
        _cpuVendor = _sysInfo.GetCpuVendor();
    }

    private void InitDiskType()
    {
        try
        {
            if (ThrowInStorageDrivesInitForTesting)
            {
                throw new InvalidOperationException("Simulated storage drives error");
            }

            List<DiskInfo> diskInfos = DiskQuery.QueryAllDrives();
            _primaryDiskType = diskInfos.Count > 0 ? (diskInfos[0].DisplayType ?? diskInfos[0].BusType ?? "DISK") : "DISK";
            _diskBusTypes = [.. diskInfos.Select(d => d.DisplayType ?? d.BusType ?? "DISK")];
            _diskIndices = [.. diskInfos.Select(d => d.DiskIndex)];
            List<(string? DisplayType, string? BusType)> archPairs = [.. diskInfos.Select(d => ((string?)d.DisplayType, (string?)d.BusType))];
            List<string> archLabels = ComputeDiskArchitectureLabels(archPairs);
            for (int i = 0; i < diskInfos.Count; i++)
            {
                string label = i < archLabels.Count ? archLabels[i] : $"Disk {i + 1}";
                Metrics.RegisterDisk($"disk{i}", label);
            }
            Log.Debug($"Detected {diskInfos.Count} storage device(s), primary type {_primaryDiskType}");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to query storage drive information");
            _primaryDiskType = "DISK";
            _diskBusTypes = [];
            _diskIndices = [];
        }
    }

    /// <summary>Extracts a normalized disk architecture label (e.g. "NVMe", "SATA", "HDD") from display/bus type.</summary>
    public static string ExtractDiskArchitecture(string? displayType, string? busType)
    {
        string raw = !string.IsNullOrWhiteSpace(displayType) ? displayType : (busType ?? string.Empty);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Disk";
        }

        if (raw.Contains("NVMe", StringComparison.OrdinalIgnoreCase))
        {
            return "NVMe";
        }

        if (raw.Contains("SATA", StringComparison.OrdinalIgnoreCase))
        {
            return "SATA";
        }

        if (raw.Contains("SCSI", StringComparison.OrdinalIgnoreCase))
        {
            return "SCSI";
        }

        if (raw.Contains("USB", StringComparison.OrdinalIgnoreCase))
        {
            return "USB";
        }

        if (raw.Contains("SSD", StringComparison.OrdinalIgnoreCase))
        {
            return "SSD";
        }

        if (raw.Contains("HDD", StringComparison.OrdinalIgnoreCase))
        {
            return "HDD";
        }

        string clean = raw.Trim().ToUpperInvariant();
        if (clean.StartsWith("BUSTYPE", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean[7..].Trim();
        }

        return clean == "DISK" || clean == "UNKNOWN" || string.IsNullOrWhiteSpace(clean) ? "Disk" : clean;
    }

    /// <summary>Computes indexed architecture labels (e.g. "NVMe 1", "NVMe 2") for a list of disks.</summary>
    public static List<string> ComputeDiskArchitectureLabels(IReadOnlyList<(string? DisplayType, string? BusType)> disks)
    {
        List<string> archs = [.. disks.Select(d => ExtractDiskArchitecture(d.DisplayType, d.BusType))];
        Dictionary<string, int> counts = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (string a in archs)
        {
            counts[a] = counts.TryGetValue(a, out int c) ? c + 1 : 1;
        }

        Dictionary<string, int> positions = [with(StringComparer.OrdinalIgnoreCase)];
        List<string> labels = [with(disks.Count)];
        for (int i = 0; i < archs.Count; i++)
        {
            string arch = archs[i];
            int totalOfType = counts[arch];
            positions[arch] = positions.TryGetValue(arch, out int p) ? p + 1 : 1;
            int pos = positions[arch];

            if (arch.Equals("Disk", StringComparison.OrdinalIgnoreCase))
            {
                labels.Add($"Disk {i + 1}");
            }
            else if (totalOfType > 1)
            {
                labels.Add($"{arch} {pos}");
            }
            else
            {
                labels.Add(arch);
            }
        }
        return labels;
    }

    private static int CompareDiskCounters(
        (PerformanceCounter read, PerformanceCounter write) a,
        (PerformanceCounter read, PerformanceCounter write) b)
    {
        int ai = int.TryParse(ExtractDiskIndex(a.read.InstanceName), out int ia) ? ia : 0;
        int bi = int.TryParse(ExtractDiskIndex(b.read.InstanceName), out int ib) ? ib : 0;
        return ai.CompareTo(bi);
    }

    private static List<(PerformanceCounter read, PerformanceCounter write)>? CreatePerDiskCounters()
    {
        try
        {
            if (ThrowInPerDiskCountersForTesting)
            {
                throw new InvalidOperationException("Simulated per disk counters error");
            }

            PerformanceCounterCategory cat = new(PhysicalDiskCategory);
            string[] instances = cat.GetInstanceNames();
            List<(PerformanceCounter read, PerformanceCounter write)> result = [];
            HashSet<string> seen = [];

            foreach (string inst in instances)
            {
                if (inst == "_Total")
                {
                    continue;
                }

                string diskIndex = ExtractDiskIndex(inst);
                if (string.IsNullOrEmpty(diskIndex) || !seen.Add(diskIndex))
                {
                    continue;
                }

                result.Add((
                    new PerformanceCounter(PhysicalDiskCategory, "Disk Read Bytes/sec", inst),
                    new PerformanceCounter(PhysicalDiskCategory, "Disk Write Bytes/sec", inst)
                ));
            }

            result.Sort(CompareDiskCounters);

            return result;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to create per-disk PerformanceCounters");
            return null;
        }
    }

    private static string ExtractDiskIndex(string instanceName)
    {
        int end = 0;
        while (end < instanceName.Length && char.IsDigit(instanceName[end]))
        {
            end++;
        }

        return end > 0 ? instanceName[..end] : "";
    }

    // Poll
    private void Poll()
    {
        if (_isSuspended || _isPowerSuspended || _isSessionLocked || _disposed)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _isPolling, 1, 0) != 0)
        {
            return;
        }

        try
        {
            TelemetrySnapshot snap = BuildSnapshot();
            LatestSnapshot = snap;
            SnapshotReady?.Invoke(snap);
        }
        catch (Exception ex) { Log.Error(ex, "Transient poll error."); }
        finally { Volatile.Write(ref _isPolling, 0); }
    }

    private readonly record struct MetricDemands(
        bool NeedCpuPct,
        bool NeedCpuTemp,
        bool NeedCpuFreq,
        bool NeedCpuPower,
        bool NeedRam,
        bool NeedGpuPct,
        bool NeedGpuTemp,
        bool NeedGpuVram,
        bool NeedGpuFreq,
        bool NeedGpuPower,
        bool NeedNet,
        bool NeedDisk,
        bool NeedBattery);

    private MetricDemands GetMetricDemands()
    {
        if (_cfg.EnableFileLogging)
        {
            MonitoringConfig mc = _cfg.Monitoring;
            return new MetricDemands(
                mc.EnableCpu,
                mc.EnableCpu,
                mc.EnableCpu,
                mc.EnableCpu,
                mc.EnableRam,
                mc.EnableGpu,
                mc.EnableGpu,
                mc.EnableGpu,
                mc.EnableGpu,
                mc.EnableGpu,
                mc.EnableNet,
                mc.EnableDisk,
                mc.EnableBattery);
        }

        HashSet<string>? row = _cfg.Overlay?.Columns is { Count: > 0 } cols
            ? new HashSet<string>(cols.SelectMany(c => c).Where(s => !string.IsNullOrEmpty(s)), StringComparer.OrdinalIgnoreCase)
            : null;
        AlertConfig? alerts = _cfg.Alerts is { Enabled: true } a ? a : null;
        GamingOsdConfig? osd = _cfg.GamingOsd is { Enabled: true } g ? g : null;

        return ComputeMetricDemands(row, alerts, osd);
    }

    private static bool NeedMetric(HashSet<string>? row, string metric, bool alert, bool osd = false)
    {
        return (row is not null && row.Contains(metric)) || alert || osd;
    }

    private static MetricDemands ComputeMetricDemands(HashSet<string>? row, Config.AlertConfig? alerts, GamingOsdConfig? osd)
    {
        bool needCpuTemp = NeedMetric(row, Metrics.CpuTemp, alerts?.AlertCpuTemp == true, osd?.ShowCpuTemp == true);
        bool needCpuFreq = NeedMetric(row, Metrics.CpuFreq, alerts?.AlertCpuFreq == true, osd?.ShowCpuClock == true);
        bool needCpuPower = NeedMetric(row, Metrics.CpuPower, alerts?.AlertCpuPower == true, osd?.ShowCpuPower == true);

        bool alertRam = alerts?.AlertRamUsage == true;
        bool needRam = alertRam || (osd is not null && (osd.ShowRamUsed || osd.ShowRamPct || osd.ShowCommitUsed)) || (row is not null && (row.Contains(Metrics.RamPct) || row.Contains(Metrics.RamUsed)));

        bool needGpuTemp = NeedMetric(row, Metrics.GpuTemp, alerts?.AlertGpuTemp == true, osd?.ShowGpuTemp == true);
        bool needGpuVram = NeedMetric(row, Metrics.GpuVram, alerts?.AlertGpuVram == true, osd?.ShowVram == true || osd?.ShowVramPct == true);
        bool needGpuFreq = NeedMetric(row, Metrics.GpuFreq, alerts?.AlertGpuFreq == true, osd?.ShowGpuClock == true || osd?.ShowGpuMemClock == true);
        bool needGpuPower = NeedMetric(row, Metrics.GpuPower, alerts?.AlertGpuPower == true, osd?.ShowGpuPower == true);

        bool alertNet = alerts is not null && (alerts.AlertNetDaily || alerts.AlertNetMonthly);
        bool needNet = alertNet || (osd is not null && (osd.ShowNetDown || osd.ShowNetUp)) || (row is not null && (row.Contains(Metrics.NetDown) || row.Contains(Metrics.NetUp) || row.Contains(Metrics.NetTotal)));

        bool needDisk = (alerts?.AlertDiskTemp == true) || (osd is not null && (osd.ShowDiskIo || osd.ShowDiskTemp)) || (row is not null && row.Any(m => m.StartsWith("disk", StringComparison.OrdinalIgnoreCase)));

        bool alertBat = alerts?.AlertBatteryLow == true;
        bool needBattery = alertBat || (osd is not null && (osd.ShowBatteryPct || osd.ShowBatteryPower)) || (row is not null && (row.Contains(Metrics.BatteryPct) || row.Contains(Metrics.BatteryRate)));

        return new MetricDemands(
            true,
            needCpuTemp,
            needCpuFreq,
            needCpuPower,
            needRam,
            true,
            needGpuTemp,
            needGpuVram,
            needGpuFreq,
            needGpuPower,
            needNet,
            needDisk,
            needBattery);
    }

    private TelemetrySnapshot BuildSnapshot()
    {
        MonitoringConfig mc = _cfg.Monitoring;
        MetricDemands demands = GetMetricDemands();

        (float cpuPct, float cpuTemp, float cpuFreq, float cpuPower) = CollectCpuMetricsWithDemands(mc, demands);
        float ramPct = 0, ramUsedGb = 0, ramTotalGb = 0;
        if (mc.EnableRam && demands.NeedRam)
        {
            ReadMemory(out ramPct, out ramUsedGb, out ramTotalGb);
        }

        (float gpuPct, float gpuTemp, float gpuVramUsed, float gpuClock, float gpuPower) = CollectGpuMetricsWithDemands(mc, demands);
        (double netDown, double netUp, string? nicName) = CollectNetMetricsWithDemands(mc, demands);
        (double diskRead, double diskWrite, List<DiskSnapshot>? disks) = CollectDiskMetricsWithDemands(mc, demands);
        (float batteryPct, bool batteryCharging, bool batteryOnAC, float batteryRate) = CollectBatteryMetricsWithDemands(mc, demands);

        LogTickMetrics(mc,
            (cpuPct, cpuTemp, cpuFreq, cpuPower),
            (ramPct, ramUsedGb, ramTotalGb),
            (diskRead, diskWrite, disks.Count),
            (gpuPct, gpuTemp, gpuPower, gpuClock),
            (batteryPct, batteryCharging, batteryOnAC, batteryRate));

        long netTotal = 0;
        if (mc.EnableNet && demands.NeedNet)
        {
            (long d, long u) = TrafficHistoryStore.GetToday();
            netTotal = d + u;
        }

        if (HasDedicatedGpu && (DateTime.UtcNow - _lastGpuProcessQuery).TotalSeconds >= 3)
        {
            _lastGpuProcessQuery = DateTime.UtcNow;
            _cachedGpuProcesses = GpuProcessMonitor.GetActiveGpuProcesses(_nvGpu?.IsAvailable ?? false);
        }

        string cpuLimit = string.Empty;
        string gpuLimit = string.Empty;
        if (_cfg.GamingOsd is { Enabled: true, ShowLimitIndicators: true })
        {
            cpuLimit = _intelMsr?.ReadPackageLimitReason()
                ?? _amdMsr?.ReadPackageLimitReason()
                ?? string.Empty;
            gpuLimit = NvGpuMonitor.LatestData?.LimitReason ?? string.Empty;
            if (string.IsNullOrEmpty(gpuLimit) && _amdGpu is { IsAvailable: true })
            {
                gpuLimit = _amdGpu.GetLimitReason();
            }
            if (string.IsNullOrEmpty(gpuLimit) && _intelGpu is { IsAvailable: true })
            {
                gpuLimit = _intelGpu.GetLimitReason();
            }
        }

        bool osdActive = _cfg.GamingOsd is { Enabled: true };
        bool overlayActive = _cfg.Overlay is { Visible: true, Columns.Count: > 0 };
        bool needGpuFan = (osdActive && (_cfg.GamingOsd.ShowGpuFan || _cfg.GamingOsd.ShowGpuFanPct))
            || (overlayActive && _cfg.Overlay.Columns.Any(static c => c.Contains(Metrics.GpuFan)));
        bool needCpuFan = (osdActive && _cfg.GamingOsd.ShowCpuFan)
            || (overlayActive && _cfg.Overlay.Columns.Any(static c => c.Contains(Metrics.CpuFan)));

        float gpuVramTotalMb = 0f;
        int gpuFanRpm = 0;
        int gpuFanPct = 0;
        int cpuFanRpm = 0;
        if (osdActive && _cfg.GamingOsd.ShowVramPct)
        {
            if (NvGpuMonitor.LatestData is { VramTotalMb: > 0 } nvVram)
            {
                gpuVramTotalMb = nvVram.VramTotalMb;
            }
            else if (_amdGpu is { IsAvailable: true })
            {
                gpuVramTotalMb = _amdGpu.GetVram().totalMb;
            }
            else if (_intelGpu is { IsAvailable: true })
            {
                gpuVramTotalMb = _intelGpu.GetVram().totalMb;
            }
        }

        if (needGpuFan)
        {
            if (NvGpuMonitor.LatestData is { FanSpeedPct: > 0 } nvFan)
            {
                gpuFanPct = nvFan.FanSpeedPct;
            }
            else if (_amdGpu is { IsAvailable: true })
            {
                (gpuFanRpm, gpuFanPct) = _amdGpu.GetFanSpeed();
            }
            else if (_intelGpu is { IsAvailable: true })
            {
                (gpuFanRpm, gpuFanPct) = _intelGpu.GetFanSpeed();
            }
        }

        if (needCpuFan || (needGpuFan && gpuFanRpm == 0 && gpuFanPct == 0))
        {
            _oemFan ??= new OemFanMonitor();
            if (_oemFan.IsAvailable)
            {
                (int oemCpuRpm, int oemGpuRpm) = _oemFan.GetFanSpeeds();
                if (needCpuFan)
                {
                    cpuFanRpm = oemCpuRpm;
                }
                if (needGpuFan && gpuFanRpm == 0 && gpuFanPct == 0)
                {
                    gpuFanRpm = oemGpuRpm;
                }
            }
        }

        float cpuTjMaxC = _amdMsr is not null ? 95f : 100f;
        if (_intelMsr is not null && _intelMsr.ReadTjMaxC() is > 0f and var tj)
        {
            cpuTjMaxC = tj;
        }
        float gpuThermalLimitC = 95f;
        if (NvGpuMonitor.LatestData is { ThermalSlowdownC: > 0f } nvLimit)
        {
            gpuThermalLimitC = nvLimit.ThermalSlowdownC;
        }
        else if (_amdGpu is { IsAvailable: true })
        {
            float amdLimit = _amdGpu.GetThermalLimitC();
            if (amdLimit > 0f)
            {
                gpuThermalLimitC = amdLimit;
            }
        }
        else if (_intelGpu is { IsAvailable: true })
        {
            float intelLimit = _intelGpu.GetThermalLimitC();
            if (intelLimit > 0f)
            {
                gpuThermalLimitC = intelLimit;
            }
        }
        float gpuMemClockMHz = 0f;
        if (osdActive && _cfg.GamingOsd.ShowGpuMemClock)
        {
            if (NvGpuMonitor.LatestData is { MemoryClockMHz: > 0f } nvMem)
            {
                gpuMemClockMHz = nvMem.MemoryClockMHz;
            }
            else if (_amdGpu is { IsAvailable: true })
            {
                gpuMemClockMHz = _amdGpu.GetMemoryClockMHz();
            }
            else if (_intelGpu is { IsAvailable: true })
            {
                gpuMemClockMHz = _intelGpu.GetMemoryClockMHz();
            }
        }
        float commitPct = 0f, commitUsedGb = 0f, commitLimitGb = 0f;
        if (osdActive && _cfg.GamingOsd.ShowCommitUsed)
        {
            ReadCommitCharge(out commitPct, out commitUsedGb, out commitLimitGb);
        }

        return new TelemetrySnapshot
        {
            PrimaryDiskType = _primaryDiskType,
            Disks = disks,
            Timestamp = DateTime.UtcNow,
            CpuUsagePct = cpuPct,
            CpuTempPackageC = cpuTemp,
            CpuFreqGhz = cpuFreq,
            CpuPackagePowerW = cpuPower,
            CpuLimitReason = cpuLimit,
            RamUsagePct = ramPct,
            RamUsedGb = ramUsedGb,
            CommitUsagePct = commitPct,
            CommitUsedGb = commitUsedGb,
            CommitLimitGb = commitLimitGb,
            GpuUsagePct = gpuPct,
            GpuTempC = gpuTemp,
            GpuVramUsedMb = gpuVramUsed,
            GpuVramTotalMb = gpuVramTotalMb,
            GpuFreqMHz = gpuClock,
            GpuMemClockMHz = gpuMemClockMHz,
            GpuPowerW = gpuPower,
            GpuLimitReason = gpuLimit,
            GpuFanRpm = gpuFanRpm,
            GpuFanPct = gpuFanPct,
            CpuFanRpm = cpuFanRpm,
            CpuTjMaxC = cpuTjMaxC,
            GpuThermalLimitC = gpuThermalLimitC,
            NetDownBps = netDown,
            NetUpBps = netUp,
            NetInterfaceName = nicName,
            NetTotalBytes = netTotal,
            DiskReadMbps = (float)diskRead,
            DiskWriteMbps = (float)diskWrite,
            BatteryPct = mc.EnableBattery ? batteryPct : 0,
            BatteryIsCharging = mc.EnableBattery && batteryCharging,
            IsOnACPower = !mc.EnableBattery || batteryOnAC,
            BatteryChargeRateW = mc.EnableBattery ? batteryRate : 0,
            GpuProcesses = _cachedGpuProcesses,
        };
    }

    private (float cpuPct, float cpuTemp, float cpuFreq, float cpuPower) CollectCpuMetricsWithDemands(Config.MonitoringConfig mc, MetricDemands demands)
    {
        if (!mc.EnableCpu)
        {
            return (0, 0, 0, 0);
        }

        float pct = demands.NeedCpuPct ? ReadCpuPct() : 0f;
        float temp = demands.NeedCpuTemp ? ReadCpuTemp() : 0f;
        float freq = demands.NeedCpuFreq ? ReadCpuFreq() : 0f;
        float power = demands.NeedCpuPower ? ReadCpuPowerRapl() : 0f;
        return (pct, temp, freq, power);
    }

    private (float gpuPct, float gpuTemp, float gpuVramUsed, float gpuClock, float gpuPower) CollectGpuMetricsWithDemands(Config.MonitoringConfig mc, MetricDemands demands)
    {
        if (!mc.EnableGpu)
        {
            return (0, 0, 0, 0, 0);
        }

        if (!demands.NeedGpuPct && !demands.NeedGpuTemp && !demands.NeedGpuVram && !demands.NeedGpuFreq && !demands.NeedGpuPower)
        {
            return (0, 0, 0, 0, 0);
        }

        NvGpuMonitor.NvGpuData? gpuData = _nvGpu?.Query();
        return (
            demands.NeedGpuPct ? ReadGpuPct(gpuData) : 0f,
            demands.NeedGpuTemp ? ReadGpuTemp(gpuData) : 0f,
            demands.NeedGpuVram ? ReadGpuVramUsedMb(gpuData) : 0f,
            demands.NeedGpuFreq ? ReadGpuFreqMHz(gpuData) : 0f,
            demands.NeedGpuPower ? ReadGpuPowerW(gpuData) : 0f
        );
    }

    private (double netDown, double netUp, string nicName) CollectNetMetricsWithDemands(Config.MonitoringConfig mc, MetricDemands demands)
    {
        if (!mc.EnableNet || !demands.NeedNet)
        {
            return (0, 0, string.Empty);
        }

        EnsureNicCounters();
        (double down, double up) = ReadNetBytes();
        return (down, up, _nicInstanceName ?? string.Empty);
    }

    private (double diskRead, double diskWrite, List<DiskSnapshot> disks) CollectDiskMetricsWithDemands(Config.MonitoringConfig mc, MetricDemands demands)
    {
        if (!mc.EnableDisk || !demands.NeedDisk)
        {
            return (0, 0, []);
        }

        double diskRead = 0, diskWrite = 0;
        List<DiskSnapshot> disks = [];

        if (_perDiskCounters is not null)
        {
            int sensorIntervalMs = Math.Max(2000, mc.PollIntervalMs);
            bool shouldQueryTemps = (DateTime.UtcNow - _lastDiskTempQuery).TotalMilliseconds >= sensorIntervalMs;
            if (shouldQueryTemps)
            {
                _lastDiskTempQuery = DateTime.UtcNow;
            }

            for (int i = 0; i < _perDiskCounters.Count; i++)
            {
                (PerformanceCounter? read, PerformanceCounter? write) = _perDiskCounters[i];
                float r = ReadPdh(read) / (1000f * 1000f);
                float w = ReadPdh(write) / (1000f * 1000f);
                diskRead += r;
                diskWrite += w;

                string busType = i < _diskBusTypes.Count ? _diskBusTypes[i] : _primaryDiskType;
                int physicalDiskIdx = ResolvePhysicalDiskIndex(i, read);
                int? tempC = ResolveDiskTemperature(physicalDiskIdx, busType, shouldQueryTemps);
                disks.Add(new DiskSnapshot
                {
                    Id = $"disk{i}",
                    Label = $"DISK{i}",
                    BusType = busType,
                    ReadMBps = r,
                    WriteMBps = w,
                    TemperatureC = tempC,
                });
            }
        }
        else
        {
            diskRead = ReadPdh(_diskRead) / (1000f * 1000f);
            diskWrite = ReadPdh(_diskWrite) / (1000f * 1000f);
        }

        return (diskRead, diskWrite, disks);
    }

    private int ResolvePhysicalDiskIndex(int loopIndex, PerformanceCounter? read)
    {
        return loopIndex < _diskIndices.Count
            ? _diskIndices[loopIndex]
            : ParseDiskIndexOrDefault(read, loopIndex);
    }

    private static int ParseDiskIndexOrDefault(PerformanceCounter? read, int fallback)
    {
        return read is not null && int.TryParse(ExtractDiskIndex(read.InstanceName), out int parsedIdx)
            ? parsedIdx
            : fallback;
    }

    private int? ResolveDiskTemperature(int diskIndex, string busType, bool shouldQueryTemps)
    {
        if (!shouldQueryTemps && _cachedDiskTemps.TryGetValue(diskIndex, out int? cached))
        {
            return cached;
        }

        try
        {
            DiskQuery.SmartTelemetry smart = DiskQuery.QuerySmartTelemetry(diskIndex, "Healthy", busType);
            int? tempC = smart.TemperatureC;
            _cachedDiskTemps[diskIndex] = tempC;
            return tempC;
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("disk", $"disk_{diskIndex}_temp_exception", $"Failed to query SMART temperature for disk {diskIndex}: {ex.Message}");
            return null;
        }
    }

    private (float batteryPct, bool batteryCharging, bool batteryOnAC, float batteryRate) CollectBatteryMetricsWithDemands(Config.MonitoringConfig mc, MetricDemands demands)
    {
        return !mc.EnableBattery || !demands.NeedBattery ? ((float batteryPct, bool batteryCharging, bool batteryOnAC, float batteryRate))(0, false, true, 0) : ((float batteryPct, bool batteryCharging, bool batteryOnAC, float batteryRate))ReadBattery();
    }

    internal (float cpuPct, float cpuTemp, float cpuFreq, float cpuPower) CollectCpuMetrics(Config.MonitoringConfig mc)
    {
        return CollectCpuMetricsWithDemands(mc, new MetricDemands(true, true, true, true, true, true, true, true, true, true, true, true, true));
    }

    internal (float gpuPct, float gpuTemp, float gpuVramUsed, float gpuClock, float gpuPower) CollectGpuMetrics(Config.MonitoringConfig mc)
    {
        return CollectGpuMetricsWithDemands(mc, new MetricDemands(true, true, true, true, true, true, true, true, true, true, true, true, true));
    }

    internal (double netDown, double netUp, string nicName) CollectNetMetrics(Config.MonitoringConfig mc)
    {
        return CollectNetMetricsWithDemands(mc, new MetricDemands(true, true, true, true, true, true, true, true, true, true, true, true, true));
    }

    internal (double diskRead, double diskWrite, List<DiskSnapshot> disks) CollectDiskMetrics(Config.MonitoringConfig mc)
    {
        return CollectDiskMetricsWithDemands(mc, new MetricDemands(true, true, true, true, true, true, true, true, true, true, true, true, true));
    }

    internal (float batteryPct, bool batteryCharging, bool batteryOnAC, float batteryRate) CollectBatteryMetrics(Config.MonitoringConfig mc)
    {
        return CollectBatteryMetricsWithDemands(mc, new MetricDemands(true, true, true, true, true, true, true, true, true, true, true, true, true));
    }

    private void LogTickMetrics(
        Config.MonitoringConfig mc,
        (float pct, float temp, float freq, float power) cpu,
        (float pct, float usedGb, float totalGb) ram,
        (double read, double write, int diskCount) disk,
        (float pct, float temp, float power, float clock) gpu,
        (float pct, bool isCharging, bool isOnAC, float rate) battery)
    {
        if (mc.EnableCpu && ShouldLogTick("cpu", 2))
        {
            Log.InfoMetric($"CPU {cpu.pct:F0}%, {cpu.temp:F0}°C, frequency {cpu.freq:F2}GHz, power {cpu.power:F1}W");
        }

        if (mc.EnableRam && ShouldLogTick("ram", 2))
        {
            Log.InfoMetric($"RAM {ram.pct:F1}% used ({ram.usedGb:F1}/{ram.totalGb:F1} GB)");
        }

        if (mc.EnableDisk && ShouldLogTick("disk", 2))
        {
            Log.InfoMetric($"Disk read {disk.read:F2} MB/s, write {disk.write:F2} MB/s across {disk.diskCount} drive(s)");
        }

        if (mc.EnableGpu && ShouldLogTick("gpu", 2))
        {
            Log.InfoMetric($"GPU {gpu.pct:F0}%, {gpu.temp:F0}°C, power {gpu.power:F1}W, clock {gpu.clock:F0}MHz");
        }

        if (mc.EnableBattery && battery.pct > 0 && ShouldLogTick("battery", 2))
        {
            string batteryState = GetBatteryStateDescription(battery.isCharging, battery.isOnAC);
            Log.InfoMetric($"Battery {battery.pct:F0}%, state {batteryState}, rate {battery.rate:F1}W");
        }
    }

    private static string GetBatteryStateDescription(bool batteryCharging, bool batteryOnAC)
    {
        return (batteryCharging, batteryOnAC) switch
        {
            (true, _) => "charging",
            (false, true) => "charged",
            (false, false) => "discharging",
        };
    }

    // CPU % via GetSystemTimes
    private float ReadCpuPct()
    {
        try
        {
            if (ThrowInReadCpuPctForTesting)
            {
                throw new InvalidOperationException("Simulated CPU pct error");
            }

            if (!NativeMethods.GetSystemTimes(out long idle, out long kernel, out long user))
            {
                LogMetricErrorOnce("cpu", "cpu_pct_gst_failed", "Failed to retrieve system processor times via GetSystemTimes");
                return 0f;
            }

            if (!_hasPrevTimes)
            {
                _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
                _hasPrevTimes = true;
                if (ShouldLogTick("cpu", 2))
                {
                    Log.Debug("CPU load counter primed (GetSystemTimes)");
                }

                return 0f;
            }

            long idleDelta = idle - _prevIdle;
            long kernelDelta = kernel - _prevKernel;
            long userDelta = user - _prevUser;

            long totalDelta = kernelDelta + userDelta;
            if (totalDelta <= 0)
            {
                if (ShouldLogTick("cpu", 2))
                {
                    Log.Debug("CPU load calculation encountered zero delta; retaining previous reading");
                }

                return _prevCpuPct;
            }

            _prevIdle = idle; _prevKernel = kernel; _prevUser = user;

            float gst = Math.Clamp((float)(totalDelta - idleDelta) * 100f / totalDelta, 0f, 100f);
            _prevCpuPct = gst;
            return gst;
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("cpu", "cpu_pct_exception", $"Failed to calculate CPU load: {ex.Message}");
            return 0f;
        }
    }

    // CPU Clock
    private float ReadCpuFreq()
    {
        // APERF/MPERF via PawnIO - matches Task Manager "Speed" column
        float msr = ReadCpuFreqMsr();
        if (msr > 0)
        {
            return msr;
        }

        // Intel: use Intel Power Gadget (signed by Intel)
        if (_intelPwrGadget is not null && _intelPwrGadget.IsAvailable)
        {
            double mhz = _intelPwrGadget.GetFrequency();
            if (!double.IsNaN(mhz) && mhz > 0)
            {
                return (float)(mhz / 1000.0);
            }
        }

        return 0f;
    }

    // CPU Clock via APERF/MPERF MSRs through PawnIO
    private const uint MSR_IA32_APERF = 0xE8;
    private const uint MSR_IA32_MPERF = 0xE7;
    private const uint MSR_RAPL_POWER_UNIT = 0x606;
    private const uint MSR_PKG_ENERGY_STATUS = 0x611;
    private const uint MSR_PP1_ENERGY_STATUS = 0x641;
    private const uint MSR_AMD_RAPL_POWER_UNIT = 0xC0010299;
    private const uint MSR_AMD_PKG_ENERGY_STATUS = 0xC001029B;
    private static readonly ulong[] MsrAperfInput = [MSR_IA32_APERF];
    private static readonly ulong[] MsrMperfInput = [MSR_IA32_MPERF];
    private static readonly ulong[] MsrRaplPowerUnitInput = [MSR_RAPL_POWER_UNIT];
    private static readonly ulong[] MsrAmdRaplPowerUnitInput = [MSR_AMD_RAPL_POWER_UNIT];
    private static readonly ulong[] MsrPkgEnergyStatusInput = [MSR_PKG_ENERGY_STATUS];
    private static readonly ulong[] MsrAmdPkgEnergyStatusInput = [MSR_AMD_PKG_ENERGY_STATUS];
    private static readonly ulong[] MsrPp1EnergyStatusInput = [MSR_PP1_ENERGY_STATUS];
    private static readonly ulong[] MsrPkgPowerSkuInput = [MSR_PKG_POWER_SKU];

    private float ReadCpuFreqMsr()
    {
        if (_pawnIoDevice is null || _maxCpuMhz <= 0)
        {
            return 0f;
        }

        try
        {
            ulong[] aperfResult = _pawnIoDevice.Execute(IoctlReadMsrCommand, MsrAperfInput, 1);
            if (aperfResult.Length < 1 || aperfResult[0] == 0)
            {
                return 0f;
            }

            ulong aperf = aperfResult[0];

            ulong[] mperfResult = _pawnIoDevice.Execute(IoctlReadMsrCommand, MsrMperfInput, 1);
            if (mperfResult.Length < 1 || mperfResult[0] == 0)
            {
                return 0f;
            }

            ulong mperf = mperfResult[0];

            if (!_hasMsrFreqPrimed)
            {
                _prevAperf = aperf;
                _prevMperf = mperf;
                _hasMsrFreqPrimed = true;
                if (ShouldLogTick("cpu", 2))
                {
                    Log.Debug("CPU frequency counters primed (APERF/MPERF)");
                }

                return 0f;
            }

            ulong dAperf = aperf - _prevAperf;
            ulong dMperf = mperf - _prevMperf;
            _prevAperf = aperf;
            _prevMperf = mperf;

            if (dMperf == 0)
            {
                return 0f;
            }

            float ratio = (float)dAperf / dMperf;
            float freq = ratio * _maxCpuMhz / 1000f;
            return Math.Clamp(freq, 0f, _maxCpuMhz / 500f); // cap at 2× base
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("cpu", "cpu_freq_exception", $"Failed to calculate CPU frequency via APERF/MPERF: {ex.Message}");
            return 0f;
        }
    }

    // GPU
    private float ReadGpuPct(NvGpuMonitor.NvGpuData? gpu = null)
    {
        try
        {
            if (ThrowInReadGpuPctForTesting)
            {
                throw new InvalidOperationException("Simulated GPU pct error");
            }

            if (_cfg.Monitoring.GpuUsageSource == "wddm" &&
                _wddmGpu is { IsAvailable: true })
            {
                if (ShouldLogTick("gpu", 10))
                {
                    Log.Debug("GPU utilization using WDDM source");
                }

                return _wddmGpu.GetUsagePct();
            }

            if (TryReadDriverGpuPct(gpu, out float driverPct))
            {
                return driverPct;
            }

            // Fallback to WDDM when driver source is unavailable or sleeping
            if (_wddmGpu is { IsAvailable: true })
            {
                if (ShouldLogTick("gpu", 10))
                {
                    Log.Debug("GPU vendor driver unavailable, falling back to WDDM");
                }

                return _wddmGpu.GetUsagePct();
            }
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("gpu", "gpu_pct_exception", $"Failed to read GPU utilization: {ex.Message}");
        }
        if (ShouldLogTick("gpu", 10))
        {
            Log.Debug("GPU utilization source unavailable, returning 0");
        }

        return 0f;
    }

    private bool TryReadDriverGpuPct(NvGpuMonitor.NvGpuData? gpu, out float usagePct)
    {
        usagePct = 0f;
        if (gpu.HasValue && gpu.Value.UsagePct >= 0)
        {
            if (ShouldLogTick("gpu", 10))
            {
                Log.Debug("GPU utilization using NVML source");
            }

            usagePct = gpu.Value.UsagePct;
            return true;
        }

        if (_nvGpu is not null)
        {
            if (ShouldLogTick("gpu", 10))
            {
                Log.Debug("GPU utilization using NVML source");
            }

            gpu = _nvGpu.Query();
            if (gpu.HasValue && gpu.Value.UsagePct >= 0)
            {
                usagePct = gpu.Value.UsagePct;
                return true;
            }
        }

        if (_amdGpu is { IsAvailable: true })
        {
            if (ShouldLogTick("gpu", 10))
            {
                Log.Debug("GPU utilization using ADL source");
            }

            usagePct = _amdGpu.GetUsagePct();
            return true;
        }

        return false;
    }

    private float ReadGpuTemp(NvGpuMonitor.NvGpuData? gpu = null)
    {
        try
        {
            if (TryReadHardwareGpuTemp(gpu, out float temp))
            {
                return temp;
            }

            if (!HasDedicatedGpu && !string.IsNullOrEmpty(_gpuVendor))
            {
                return ReadCpuTemp();
            }
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("gpu", "gpu_temp_exception", $"Failed to read GPU temperature: {ex.Message}");
        }
        return 0f;
    }

    private bool TryReadHardwareGpuTemp(NvGpuMonitor.NvGpuData? gpu, out float temp)
    {
        temp = 0f;
        if (TryGetNvGpuTemp(gpu, out temp))
        {
            return true;
        }

        if (_amdGpu is { IsAvailable: true })
        {
            temp = _amdGpu.GetTempC();
            if (temp > 0)
            {
                return true;
            }
        }

        if (_intelGpu is { IsAvailable: true })
        {
            temp = _intelGpu.GetTempC();
            if (temp > 0)
            {
                return true;
            }
        }

        return false;
    }

    private bool TryGetNvGpuTemp(NvGpuMonitor.NvGpuData? gpu, out float temp)
    {
        if (gpu is { TempC: >= 0 })
        {
            temp = gpu.Value.TempC;
            return true;
        }

        if (_nvGpu is not null)
        {
            NvGpuMonitor.NvGpuData? queried = _nvGpu.Query();
            if (queried is { TempC: >= 0 })
            {
                temp = queried.Value.TempC;
                return true;
            }
        }

        temp = 0f;
        return false;
    }

    private const float MaxDedicatedVramMb = 524288f;

    private float ReadGpuVramUsedMb(NvGpuMonitor.NvGpuData? gpu = null)
    {
        try
        {
            if (TryReadDedicatedGpuVram(gpu, out float dedicatedVram))
            {
                return dedicatedVram;
            }

            if (_wddmGpu is not null)
            {
                float sharedMb = _wddmGpu.GetGpuMemoryUsedMb(ActiveGpuLuid);
                if (sharedMb > 0)
                {
                    long totalRamBytes = SystemInfo.GetTotalRamBytes();
                    float maxSharedMemMb = totalRamBytes > 0 ? (float)(totalRamBytes / (1024.0 * 1024.0)) : 131072f;
                    return Math.Clamp(sharedMb, 0f, maxSharedMemMb);
                }
            }
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("gpu", "gpu_vram_exception", $"Failed to read GPU VRAM usage: {ex.Message}");
        }
        return 0f;
    }

    private bool TryReadDedicatedGpuVram(NvGpuMonitor.NvGpuData? gpu, out float vram)
    {
        if (gpu.HasValue && gpu.Value.VramUsedMb > 0 && gpu.Value.VramUsedMb <= MaxDedicatedVramMb)
        {
            vram = gpu.Value.VramUsedMb;
            return true;
        }

        if (_nvGpu is not null)
        {
            gpu = _nvGpu.Query();
            if (gpu.HasValue && gpu.Value.VramUsedMb > 0 && gpu.Value.VramUsedMb <= MaxDedicatedVramMb)
            {
                vram = gpu.Value.VramUsedMb;
                return true;
            }
        }

        if (_amdGpu is { IsAvailable: true })
        {
            float amdVram = _amdGpu.GetVram().usedMb;
            if (amdVram is > 0 and <= MaxDedicatedVramMb)
            {
                vram = amdVram;
                return true;
            }
        }

        if (_intelGpu is { IsAvailable: true })
        {
            float intelVram = _intelGpu.GetVram().usedMb;
            if (intelVram is > 0 and <= MaxDedicatedVramMb)
            {
                vram = intelVram;
                return true;
            }
        }

        vram = 0f;
        return false;
    }

    private float ReadGpuFreqMHz(NvGpuMonitor.NvGpuData? gpu = null)
    {
        try
        {
            if (gpu.HasValue && gpu.Value.CoreClockMHz > 0)
            {
                return gpu.Value.CoreClockMHz;
            }

            if (_nvGpu is not null)
            {
                gpu = _nvGpu.Query();
                if (gpu.HasValue && gpu.Value.CoreClockMHz > 0)
                {
                    return gpu.Value.CoreClockMHz;
                }
            }
            if (_amdGpu is not null && _amdGpu.IsAvailable)
            {
                return _amdGpu.GetClockMHz();
            }

            if (_intelGpu is not null && _intelGpu.IsAvailable)
            {
                return _intelGpu.GetClockMHz();
            }
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("gpu", "gpu_clock_exception", $"Failed to read GPU clock: {ex.Message}");
        }
        return 0f;
    }

    private float ReadGpuPowerW(NvGpuMonitor.NvGpuData? gpu = null)
    {
        try
        {
            if (gpu.HasValue && gpu.Value.PowerDrawW > 0)
            {
                return gpu.Value.PowerDrawW;
            }

            if (_nvGpu is not null)
            {
                gpu = _nvGpu.Query();
                if (gpu.HasValue && gpu.Value.PowerDrawW > 0)
                {
                    return gpu.Value.PowerDrawW;
                }
            }
            if (_amdGpu is not null && _amdGpu.IsAvailable)
            {
                float w = _amdGpu.GetPowerDrawW();
                if (w > 0)
                {
                    return w;
                }
            }
            if (_intelGpu is not null && _intelGpu.IsAvailable)
            {
                float w = _intelGpu.GetPowerDrawW();
                if (w > 0)
                {
                    return w;
                }
            }
            if (!HasDedicatedGpu && _gpuVendor == IntelVendor)
            {
                return ReadIntelGpuPowerRapl();
            }
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("gpu", "gpu_power_exception", $"Failed to read GPU power draw: {ex.Message}");
        }
        return 0f;
    }

    private float ReadIntelGpuPowerRapl()
    {
        if (_pawnIoDevice is null)
        {
            return 0f;
        }

        if (_energyUnit <= 0)
        {
            ReadRaplPowerUnit();
        }

        if (_energyUnit <= 0)
        {
            return 0f;
        }

        try
        {
            ulong[] pp1Result = _pawnIoDevice.Execute(IoctlReadMsrCommand, MsrPp1EnergyStatusInput, 1);
            if (pp1Result.Length < 1)
            {
                return 0f;
            }

            ulong energy = pp1Result[0] & 0xFFFFFFFF;

            DateTime now = DateTime.UtcNow;
            if (!_hasGpuEnergyPrimed)
            {
                _prevGpuEnergy = energy;
                _prevGpuEnergyTime = now;
                _hasGpuEnergyPrimed = true;
                return 0f;
            }

            ulong dEnergy = (uint)(energy - _prevGpuEnergy);
            double dt = (now - _prevGpuEnergyTime).TotalSeconds;
            _prevGpuEnergy = energy;
            _prevGpuEnergyTime = now;

            if (dt <= 0)
            {
                return 0f;
            }

            double joules = dEnergy * _energyUnit;
            float watts = (float)(joules / dt);
            return Math.Clamp(watts, 0f, 300f);
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("gpu", "rapl_pp1_energy_failed", $"Failed to read RAPL PP1 energy status: {ex.Message}");
            return 0f;
        }
    }

    // RAPL CPU power (MSR_PKG_ENERGY_STATUS delta)
    private void ReadRaplPowerUnit()
    {
        if (_pawnIoDevice is null)
        {
            return;
        }

        try
        {
            ulong[] input = _cpuVendor == AmdVendor ? MsrAmdRaplPowerUnitInput : MsrRaplPowerUnitInput;
            ulong[] result = _pawnIoDevice.Execute(IoctlReadMsrCommand, input, 1);
            if (result.Length >= 1)
            {
                int pUnits = (int)(result[0] & 0xF);
                _powerUnitDivisor = 1.0 / (1 << pUnits);
                int eUnits = (int)((result[0] >> 8) & 0x1F);
                _energyUnit = 1.0 / (1L << eUnits);
                Log.Debug($"RAPL power unit = {_powerUnitDivisor}, energy unit = {_energyUnit * 1e6:F2} µJ/LSB (MSR 0x{result[0]:X})");
            }
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("cpu", "rapl_power_unit_failed", $"Failed to read RAPL power unit: {ex.Message}");
            _energyUnit = 0;
            _powerUnitDivisor = 1;
        }
    }

    private const uint MSR_PKG_POWER_SKU = 0x614;
    private uint? _tdpWatts;

    private uint? ReadCpuTdp()
    {
        if (_cpuVendor == AmdVendor)
        {
            (int? baseWatts, int? boostWatts) = _amdMsr?.ReadPowerLimits() ?? (null, null);
            if (boostWatts.HasValue && boostWatts.Value > 0 && CachedPl2Watts is null)
            {
                CachedPl2Watts = boostWatts.Value;
            }
            return baseWatts is > 0 ? (uint)baseWatts.Value : null;
        }

        if (_pawnIoDevice is null)
        {
            return null;
        }

        try
        {
            ulong[] input = _cpuVendor == AmdVendor ? MsrAmdRaplPowerUnitInput : MsrRaplPowerUnitInput;
            ulong[] result = _pawnIoDevice.Execute(IoctlReadMsrCommand, input, 1);
            if (result.Length >= 1)
            {
                int pUnits = (int)(result[0] & 0xF);
                _powerUnitDivisor = 1.0 / (1 << pUnits);
            }
        }
        catch (Exception ex) { LogMetricErrorOnce("cpu", "cpu_tdp_rapl_unit", $"Failed to read RAPL power unit for TDP calculation: {ex.Message}"); }
        try
        {
            ulong[] result = _pawnIoDevice.Execute(IoctlReadMsrCommand, MsrPkgPowerSkuInput, 1);
            if (result.Length >= 1)
            {
                double tdpRaw = result[0] & 0x7FFF;
                if (tdpRaw > 0)
                {
                    uint tdp = (uint)Math.Round(tdpRaw * _powerUnitDivisor);
                    if (ShouldLogTick("cpu", 2))
                    {
                        Log.Debug($"RAPL TDP configured: {tdp} W (MSR 0x{result[0]:X})");
                    }

                    return tdp;
                }
            }
        }
        catch (Exception ex) { LogMetricErrorOnce("cpu", "cpu_tdp_pkg_sku", $"Failed to read package power SKU for TDP calculation: {ex.Message}"); }
        return null;
    }

    /// <summary>Cached CPU TDP in watts, read once from the RAPL MSR (may be null).</summary>
    public static int? CachedTdpWatts { get; private set; }

    /// <summary>Cached CPU Max Turbo Power (PL2) in watts, read once from MSR_PKG_POWER_LIMIT (may be null).</summary>
    public static int? CachedPl2Watts { get; private set; }

    private void CacheCpuTdp()
    {
        if (_tdpWatts is not null && CachedPl2Watts is not null)
        {
            return;
        }

        (int? cachedCpuTdp, int? cachedCpuPl2, _, _) = HardwareInventory.LoadCachedPowerLimits(AppSettings.HardwareStatePath);
        if (cachedCpuTdp > 0)
        {
            _tdpWatts = (uint)cachedCpuTdp.Value;
            CachedTdpWatts = cachedCpuTdp;
        }
        if (cachedCpuPl2 > 0)
        {
            CachedPl2Watts = cachedCpuPl2;
        }

        if (_tdpWatts is not null && CachedPl2Watts is not null)
        {
            return;
        }

        if (_tdpWatts is null)
        {
            uint? tdp = ReadCpuTdp();
            if (tdp.HasValue && tdp.Value > 0)
            {
                _tdpWatts = tdp.Value;
                CachedTdpWatts = (int?)_tdpWatts;
            }
        }

        if (CachedPl2Watts is null)
        {
            uint? pl2 = ReadCpuPl2();
            if (pl2.HasValue && pl2.Value > 0)
            {
                CachedPl2Watts = (int)pl2.Value;
            }
        }

        float? gpuTdpW = NvGpuMonitor.LatestData?.TdpW;
        float? gpuMaxTdpW = NvGpuMonitor.LatestData?.MaxTdpW;
        if ((gpuTdpW is null or <= 0f) && _amdGpu is { IsAvailable: true })
        {
            (float defW, float maxW) = _amdGpu.GetPowerLimitsW();
            if (defW > 0f)
            {
                gpuTdpW = defW;
                gpuMaxTdpW = maxW > 0f ? maxW : defW;
            }
        }
        else if ((gpuTdpW is null or <= 0f) && _intelGpu is { IsAvailable: true })
        {
            (float sustW, float burstW) = _intelGpu.GetPowerLimitsW();
            if (sustW > 0f)
            {
                gpuTdpW = sustW;
                gpuMaxTdpW = burstW > 0f ? burstW : sustW;
            }
        }

        HardwareInventory.SaveCachedPowerLimitsIfMissing(
            AppSettings.HardwareStatePath,
            CachedTdpWatts,
            CachedPl2Watts,
            gpuTdpW,
            gpuMaxTdpW);
    }

    private uint? ReadCpuPl2()
    {
        if (_cpuVendor == AmdVendor)
        {
            (_, int? boostWatts) = _amdMsr?.ReadPowerLimits() ?? (null, null);
            return boostWatts is > 0 ? (uint)boostWatts.Value : null;
        }

        if (_pawnIoDevice is null || _powerUnitDivisor <= 0)
        {
            return null;
        }

        try
        {
            ulong[] result = _pawnIoDevice.Execute(IoctlReadMsrCommand, [0x610], 1);
            if (result.Length >= 1)
            {
                // Bits [46:32] of MSR_PKG_POWER_LIMIT (0x610) hold PL2 (Max Turbo Power).
                double pl2Raw = (result[0] >> 32) & 0x7FFF;
                if (pl2Raw > 0)
                {
                    return (uint)Math.Round(pl2Raw * _powerUnitDivisor);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read CPU PL2 power limit from MSR 0x610");
        }

        return null;
    }

    private float ReadCpuPowerRapl()
    {
        if (_pawnIoDevice is null)
        {
            return 0f;
        }

        if (_energyUnit <= 0)
        {
            ReadRaplPowerUnit();
        }

        if (_energyUnit <= 0)
        {
            return 0f;
        }

        CacheCpuTdp();

        try
        {
            ulong[] energyInput = _cpuVendor == AmdVendor ? MsrAmdPkgEnergyStatusInput : MsrPkgEnergyStatusInput;
            ulong[] pkgResult = _pawnIoDevice.Execute(IoctlReadMsrCommand, energyInput, 1);
            if (pkgResult.Length < 1)
            {
                return 0f;
            }

            ulong energy = pkgResult[0];

            DateTime now = DateTime.UtcNow;
            if (!_hasEnergyPrimed)
            {
                _prevPkgEnergy = energy;
                _prevEnergyTime = now;
                _hasEnergyPrimed = true;
                if (ShouldLogTick("cpu", 2))
                {
                    Log.Debug("RAPL energy counter primed");
                }

                return 0f;
            }

            ulong dEnergy = energy - _prevPkgEnergy;
            double dt = (now - _prevEnergyTime).TotalSeconds;
            _prevPkgEnergy = energy;
            _prevEnergyTime = now;

            if (dt <= 0)
            {
                return 0f;
            }

            double joules = dEnergy * _energyUnit;
            float watts = (float)(joules / dt);
            return Math.Clamp(watts, 0f, 500f);
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("cpu", "rapl_pkg_energy_failed", $"Failed to read RAPL package energy status: {ex.Message}");
            return 0f;
        }
    }

    // CPU temperature
    private float ReadCpuTemp()
    {
        if (_cpuVendor == IntelVendor)
        {
            return ReadIntelCpuTemp();
        }

        if (_cpuVendor == AmdVendor)
        {
            return ReadAmdCpuTemp();
        }

        if (ShouldLogTick("cpu", 1) && Interlocked.CompareExchange(ref _onceCpuTempUnknownVendor, 1, 0) == 0)
        {
            Log.ErrorMetric($"Unknown CPU vendor '{_cpuVendor}' for temperature monitoring");
        }

        return 0f;
    }

    private float ReadIntelCpuTemp()
    {
        if (_intelMsr is null)
        {
            if (ShouldLogTick("cpu", 1) && Interlocked.CompareExchange(ref _onceCpuTempIntelMsrNull, 1, 0) == 0)
            {
                Log.ErrorMetric("Intel MSR temperature reader is not initialized");
            }

            return 0f;
        }
        if (!_intelMsr.IsAvailable)
        {
            if (ShouldLogTick("cpu", 1) && Interlocked.CompareExchange(ref _onceCpuTempIntelMsrNotAvail, 1, 0) == 0)
            {
                Log.ErrorMetric("Intel MSR temperature reader is not available");
            }

            return 0f;
        }
        float temp = _intelMsr.ReadTemperature();
        if (temp > 0)
        {
            return temp;
        }

        float wmiTemp = ReadWmiCpuTemp();
        if (wmiTemp > 0)
        {
            return wmiTemp;
        }

        if (ShouldLogTick("cpu", 1) && Interlocked.CompareExchange(ref _onceCpuTempIntelMsrZero, 1, 0) == 0)
        {
            Log.ErrorMetric("Intel MSR temperature reader returned zero");
        }

        return 0f;
    }

    private float ReadAmdCpuTemp()
    {
        if (_amdMsr is null)
        {
            return LogAndFallbackAmdTemp(ref _onceCpuTempAmdMsrNull, "AMD MSR temperature reader is not initialized");
        }
        if (!_amdMsr.IsAvailable)
        {
            return LogAndFallbackAmdTemp(ref _onceCpuTempAmdMsrNotAvail, "AMD MSR temperature reader is not available");
        }

        float temp = _amdMsr.ReadTemperature();
        return temp > 0 ? temp : LogAndFallbackAmdTemp(ref _onceCpuTempAmdMsrZero, "AMD MSR temperature reader returned zero");
    }

    private float LogAndFallbackAmdTemp(ref int loggedFlag, string errorMessage)
    {
        float fallbackTemp = ReadWmiCpuTemp();
        if (fallbackTemp > 0)
        {
            return fallbackTemp;
        }

        if (ShouldLogTick("cpu", 1) && Interlocked.CompareExchange(ref loggedFlag, 1, 0) == 0)
        {
            Log.ErrorMetric(errorMessage);
        }
        return 0f;
    }

    private static bool _wmiCpuTempAvailable = true;
    private static int _wmiCpuTempFailures;
    private static long _lastWmiCpuTempQueryTicks;
    internal static bool ResetWmiCpuTempForTesting { get; set; }

    private static float ReadWmiCpuTemp()
    {
        if (ResetWmiCpuTempForTesting)
        {
            _wmiCpuTempAvailable = true;
            _wmiCpuTempFailures = 0;
            _lastWmiCpuTempQueryTicks = 0;
            ResetWmiCpuTempForTesting = false;
        }

        long now = Stopwatch.GetTimestamp();
        if (!_wmiCpuTempAvailable && _lastWmiCpuTempQueryTicks > 0 &&
            (now - _lastWmiCpuTempQueryTicks) < (Stopwatch.Frequency * 60))
        {
            return 0f;
        }

        try
        {
            _lastWmiCpuTempQueryTicks = now;
            using ManagementObjectSearcher searcher = new(@"root\wmi", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            using ManagementObjectCollection coll = searcher.Get();
            foreach (ManagementBaseObject obj in coll)
            {
                using (obj)
                {
                    if (obj["CurrentTemperature"] is uint rawKelvin10 && rawKelvin10 > 2732)
                    {
                        float celsius = (rawKelvin10 - 2732) / 10.0f;
                        if (celsius is >= 15f and <= 125f)
                        {
                            _wmiCpuTempAvailable = true;
                            _wmiCpuTempFailures = 0;
                            return celsius;
                        }
                    }
                }
            }

            _wmiCpuTempFailures++;
            if (_wmiCpuTempFailures >= 2)
            {
                _wmiCpuTempAvailable = false;
            }
        }
        catch (Exception ex)
        {
            _wmiCpuTempFailures++;
            _wmiCpuTempAvailable = false;
            Log.Debug(ex, "WMI thermal zone temperature query unavailable");
        }
        return 0f;
    }

    private bool _wasOfflineLogged;

    // Network via NetworkInterface.GetIPStatistics / GetIPv4Statistics delta
    private void EnsureNicCounters()
    {
        string pref = _cfg.Monitoring.PreferredNic;
        if (string.IsNullOrEmpty(pref))
        {
            pref = "auto";
        }

        if (pref == _lastPreferredNic && _nicInterface is { OperationalStatus: OperationalStatus.Up })
        {
            return;
        }

        _lastPreferredNic = pref;

        try
        {
            (NetworkInterface? selected, bool _) = SelectActiveNicOverride is not null
                ? SelectActiveNicOverride()
                : SelectActiveNic(pref);
            if (selected is not null)
            {
                bool adapterChanged = !string.Equals(_lastBoundNicId, selected.Id, StringComparison.OrdinalIgnoreCase);
                _nicInterface = selected;
                _nicInstanceName = selected.Name;
                _wasOfflineLogged = false;
                if (adapterChanged)
                {
                    _lastBoundNicId = selected.Id;
                    Log.Info($"Connected to network adapter '{selected.Name}' ({selected.Description})");
                    PrimeNicCounters(selected);
                }
            }
            else
            {
                _nicInterface = null;
                _nicInstanceName = string.Empty;
                _lastBoundNicId = null;
                _nicPrimed = false;
                if (!_wasOfflineLogged)
                {
                    Log.Info("Offline / no active network adapter connected");
                    _wasOfflineLogged = true;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to initialize network interface");
        }
    }

    private static (NetworkInterface? selected, bool hasGateway) SelectActiveNic(string pref)
    {
        if (!NetworkInterface.GetIsNetworkAvailable())
        {
            return (null, false);
        }

        List<NetworkInterface> allNics = [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                     && (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                      || n.NetworkInterfaceType == (NetworkInterfaceType)62
                      || n.NetworkInterfaceType == (NetworkInterfaceType)69
                      || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                      || n.NetworkInterfaceType == (NetworkInterfaceType)117)
                     && !IsVirtualAdapter(n))];

        List<NetworkInterface> withGateway = [.. allNics.Where(HasActiveGateway)];

        NetworkInterface? selected = null;
        if (pref != "auto")
        {
            selected = allNics.FirstOrDefault(n =>
                n.Name.Equals(pref, StringComparison.OrdinalIgnoreCase)
                || n.Description.Contains(pref, StringComparison.OrdinalIgnoreCase)
                || pref.Contains(n.Name, StringComparison.OrdinalIgnoreCase));
        }

        // Prioritize physical wired adapters with gateway, then physical wireless with gateway
        selected ??= withGateway.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                     ?? withGateway.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                     ?? withGateway.FirstOrDefault()
                     ?? allNics.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                     ?? allNics.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                     ?? allNics.FirstOrDefault();

        return (selected, withGateway.Count > 0);
    }

    private static bool HasActiveGateway(NetworkInterface n)
    {
        try
        {
            if (ThrowInGatewayCheckForTesting)
            {
                throw new InvalidOperationException("Simulated gateway error");
            }

            GatewayIPAddressInformationCollection? gw = n.GetIPProperties()?.GatewayAddresses;
            return gw is not null && gw.Count > 0
                && gw.Any(g => g.Address is not null && !g.Address.ToString().StartsWith("0.", StringComparison.Ordinal));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to check network gateway configuration");
            return false;
        }
    }

    private void PrimeNicCounters(NetworkInterface selected)
    {
        try
        {
            if (ThrowInPrimeNicForTesting)
            {
                throw new InvalidOperationException("Simulated prime NIC error");
            }

            long rx, tx;
            try
            {
                IPInterfaceStatistics stats = selected.GetIPStatistics();
                rx = stats.BytesReceived;
                tx = stats.BytesSent;
            }
            catch (Exception ex)
            {
                Log.Debug(ex, $"GetIPStatistics failed on interface '{selected.Name}', querying GetIPv4Statistics");
                IPv4InterfaceStatistics stats4 = selected.GetIPv4Statistics();
                rx = stats4.BytesReceived;
                tx = stats4.BytesSent;
            }

            _prevRx = rx;
            _prevTx = tx;
            _prevNicTime = DateTime.UtcNow;
            _nicPrimed = true;
            Log.Debug($"Network counters primed: RX {_prevRx} bytes, TX {_prevTx} bytes");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to prime network adapter counters");
            _nicPrimed = false;
        }
    }

    /// <summary>Returns whether the specified network interface is a virtual or loopback adapter.</summary>
    public static bool IsVirtualAdapter(NetworkInterface n)
    {
        string desc = n.Description ?? string.Empty;
        string name = n.Name ?? string.Empty;
        return desc.Contains("virtual", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("hyper-v", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("vethernet", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("vmware", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("virtualbox", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("wsl", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("tap-windows", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("tunnel", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("loopback", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("wan miniport", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("wfp native mac", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("filter driver", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("packet scheduler", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("lightweight filter", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("filter-", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("-filter", StringComparison.OrdinalIgnoreCase)
            || desc.Contains("virtual switch", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("WSL", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Local Area Connection*", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-WFP", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-QoS", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-Native WiFi", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-Filter", StringComparison.OrdinalIgnoreCase);
    }

    private (double downBps, double upBps) ReadNetBytes()
    {
        if (_nicInterface is null)
        {
            return (0, 0);
        }

        try
        {
            long rx, tx;
            try
            {
                IPInterfaceStatistics stats = _nicInterface.GetIPStatistics();
                rx = stats.BytesReceived;
                tx = stats.BytesSent;
            }
            catch (Exception ex)
            {
                Log.Debug(ex, $"GetIPStatistics failed on interface '{_nicInterface.Name}', querying GetIPv4Statistics");
                IPv4InterfaceStatistics stats4 = _nicInterface.GetIPv4Statistics();
                rx = stats4.BytesReceived;
                tx = stats4.BytesSent;
            }

            return CalculateNetBytesDelta(rx, tx);
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("net", "net_read_exception", $"Failed to read network adapter statistics: {ex.Message}");
            _nicInterface = null;
            _nicPrimed = false;
            _lastPreferredNic = UnsetPreferredNic;
            return (0, 0);
        }
    }

    private (double downBps, double upBps) CalculateNetBytesDelta(long rx, long tx)
    {
        if (!_nicPrimed)
        {
            _prevRx = rx;
            _prevTx = tx;
            _prevNicTime = DateTime.UtcNow;
            _nicPrimed = true;
            if (ShouldLogTick("net", 2))
            {
                Log.Debug($"Network adapter '{_nicInterface!.Name}' primed: RX {rx} bytes, TX {tx} bytes");
            }

            return (0, 0);
        }

        DateTime now = DateTime.UtcNow;
        double secs = (now - _prevNicTime).TotalSeconds;
        if (secs <= 0)
        {
            return (0, 0);
        }

        double downBps = Math.Max(0, (rx - _prevRx) / secs);
        double upBps = Math.Max(0, (tx - _prevTx) / secs);

        _prevRx = rx;
        _prevTx = tx;
        _prevNicTime = now;

        if (ShouldLogTick("net", 2))
        {
            Log.InfoMetric($"Network '{_nicInterface!.Name}' throughput {downBps:F1} B/s down, {upBps:F1} B/s up");
        }

        return (downBps, upBps);
    }

    // Battery
    private (float pct, bool isCharging, bool isOnAC, float rateW) ReadBattery()
    {
        NativeMethods.SystemPowerStatus sps;
        if (SystemPowerStatusOverride is not null)
        {
            NativeMethods.SystemPowerStatus? res = SystemPowerStatusOverride();
            if (!res.HasValue)
            {
                return (0f, false, false, 0f);
            }

            sps = res.Value;
        }
        else if (!NativeMethods.GetSystemPowerStatus(out sps))
        {
            return (0f, false, false, 0f);
        }

        // BatteryFlag: 128 = no system battery
        if (sps.BatteryFlag == 128)
        {
            _hasBatteryPrimed = false;
            return (0f, false, false, 0f);
        }

        float pct = sps.BatteryLifePercent;
        if (pct > 100)
        {
            return (0f, false, false, 0f); // 255 = unknown → no battery info
        }

        // BatteryFlag: bit 3 (0x08) = charging.
        bool isOnAC = sps.ACLineStatus == 1;
        bool isCharging = isOnAC && (sps.BatteryFlag & 8) == 8;

        float rateW = QueryBatteryRateW();
        return (pct, isCharging, isOnAC, rateW);
    }

    private float QueryBatteryRateW()
    {
        try
        {
            if (ThrowInReadBatteryForTesting)
            {
                throw new InvalidOperationException("Simulated read battery error");
            }

            if (MockBatteryRatesForTesting is { } mockRates)
            {
                if (mockRates.chargeRate is not null && mockRates.chargeRate.Value > 0)
                {
                    return mockRates.chargeRate.Value / 1000f;
                }

                if (mockRates.dischargeRate is not null && mockRates.dischargeRate.Value > 0)
                {
                    return -(mockRates.dischargeRate.Value / 1000f);
                }
            }

            _batterySearcher ??= new ManagementObjectSearcher(
                new ManagementScope(@"\\.\ROOT\WMI"),
                new ObjectQuery("SELECT RemainingCapacity, ChargeRate, DischargeRate FROM BatteryStatus"));

            using ManagementObjectCollection coll = _batterySearcher.Get();
            using ManagementBaseObject? mo = coll.Cast<ManagementBaseObject>().FirstOrDefault();
            if (mo is null)
            {
                return 0f;
            }

            // Direct charge/discharge rate (milliwatts) - same source as HWInfo
            object? cr = mo["ChargeRate"];
            object? dr = mo["DischargeRate"];
            if (cr is not null && Convert.ToInt64(cr, System.Globalization.CultureInfo.InvariantCulture) > 0)
            {
                return Convert.ToInt64(cr, System.Globalization.CultureInfo.InvariantCulture) / 1000f;
            }

            if (dr is not null && Convert.ToInt64(dr, System.Globalization.CultureInfo.InvariantCulture) > 0)
            {
                return -(Convert.ToInt64(dr, System.Globalization.CultureInfo.InvariantCulture) / 1000f);
            }

            // Fall back to capacity delta if no direct rate
            return ComputeBatteryRateFromCapacityDelta(mo["RemainingCapacity"]);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read battery status");
            return 0f;
        }
    }

    private float ComputeBatteryRateFromCapacityDelta(object? cap)
    {
        long remainingMwH = cap is not null ? Convert.ToInt64(cap, System.Globalization.CultureInfo.InvariantCulture) : 0;
        if (remainingMwH <= 0)
        {
            return 0f;
        }

        DateTime now = DateTime.UtcNow;
        float rateW = 0f;
        if (_hasBatteryPrimed)
        {
            double dtHours = (now - _lastBatteryPollTime).TotalHours;
            if (dtHours > 0)
            {
                long deltaMwH = remainingMwH - _lastBatteryMwH;
                float raw = (float)(deltaMwH / dtHours / 1000.0);
                rateW = Math.Clamp(raw, -300f, 300f);
            }
        }
        _lastBatteryMwH = remainingMwH;
        _lastBatteryPollTime = now;
        _hasBatteryPrimed = true;
        return rateW;
    }

    // RAM
    private void ReadMemory(out float usagePct, out float usedGb, out float totalGb)
    {
        try
        {
            if (ThrowInReadMemoryForTesting)
            {
                throw new InvalidOperationException("Simulated read memory error");
            }

            NativeMethods.MemoryStatusEx ms = new() { dwLength = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>() };
            if (NativeMethods.GlobalMemoryStatusEx(ref ms) && ms.ullTotalPhys > 0)
            {
                ulong used = ms.ullTotalPhys - ms.ullAvailPhys;
                usagePct = (float)used / ms.ullTotalPhys * 100f;
                usedGb = (float)used / (1024f * 1024f * 1024f);
                totalGb = (float)ms.ullTotalPhys / (1024f * 1024f * 1024f);
            }
            else { usagePct = 0f; usedGb = 0f; totalGb = 0f; }
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("ram", "read_memory_failed", $"Failed to query system memory metrics: {ex.Message}");
            usagePct = 0f; usedGb = 0f; totalGb = 0f;
        }
    }

    private void ReadCommitCharge(out float usagePct, out float usedGb, out float limitGb)
    {
        try
        {
            NativeMethods.MemoryStatusEx ms = new() { dwLength = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>() };
            if (NativeMethods.GlobalMemoryStatusEx(ref ms) && ms.ullTotalPageFile > 0)
            {
                ulong used = ms.ullTotalPageFile > ms.ullAvailPageFile ? ms.ullTotalPageFile - ms.ullAvailPageFile : 0;
                usagePct = (float)used / ms.ullTotalPageFile * 100f;
                usedGb = (float)used / (1024f * 1024f * 1024f);
                limitGb = (float)ms.ullTotalPageFile / (1024f * 1024f * 1024f);
                return;
            }
        }
        catch (Exception ex)
        {
            LogMetricErrorOnce("commit", "read_commit_failed", $"Failed to query Windows commit charge: {ex.Message}");
        }

        usagePct = 0f;
        usedGb = 0f;
        limitGb = 0f;
    }

    // Public control
    /// <summary>Starts or resumes the hardware polling timer.</summary>
    public void Start()
    {
        int ms = Math.Max(100, _cfg.Monitoring.PollIntervalMs);
        _timer?.Change(0, ms);
    }

    /// <summary>Pauses the hardware polling timer.</summary>
    public void Stop()
    {
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Restarts the polling timer with a new interval.</summary>
    /// <param name="intervalMs">New polling interval in milliseconds (clamped to minimum 100).</param>
    public void Restart(int intervalMs)
    {
        _timer?.Change(0, Math.Max(100, intervalMs));
    }

    private void OnDisplayOrDriverChanged()
    {
        if (_isSuspended)
        {
            return;
        }

        try
        {
            if (ThrowInDisplaySettingsChangedForTesting)
            {
                throw new InvalidOperationException("Simulated display change error");
            }

            Log.Debug("Display settings or refresh rate changed; refreshing WDDM display adapter state");
            _wddmGpu?.Reset();
        }
        catch (Exception ex)
        {
            Log.Error($"Error refreshing WDDM on display change: {ex.Message}");
        }
    }

    private void ResetGpuMonitors(string reason)
    {
        try
        {
            if (ThrowInResetGpuForTesting)
            {
                throw new InvalidOperationException("Simulated reset GPU error");
            }

            List<string> backends = [];
            if (_nvGpu is not null)
            {
                backends.Add("NVIDIA NVML");
            }

            if (_wddmGpu is not null)
            {
                backends.Add("WDDM");
            }

            if (_amdGpu is not null)
            {
                backends.Add("AMD ADL");
            }

            if (_intelGpu is not null)
            {
                backends.Add("Intel IGCL");
            }

            string backendDesc = backends.Count > 0 ? string.Join(", ", backends) : "None";

            Log.Info($"Resetting GPU monitors due to {reason} ({backendDesc})");
            _nvGpu?.Reset();
            _wddmGpu?.Reset();
            _amdGpu?.Reset();
            _intelGpu?.Reset();
        }
        catch (Exception ex)
        {
            Log.Error($"Error resetting GPU monitors: {ex.Message}");
        }
    }

    private void OnPowerSuspended()
    {
        _isPowerSuspended = true;
        _isSuspended = true;
        try
        {
            if (ThrowInPowerSuspendedForTesting)
            {
                throw new InvalidOperationException("Simulated power suspend error");
            }

            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
            Log.Debug("Polling timer paused for suspend");
        }
        catch (Exception ex)
        {
            Log.Error($"Error pausing timer on suspend: {ex.Message}");
        }
    }

    private void OnPowerResumed()
    {
        Log.Debug("System resumed; scheduling hardware warm-up and re-initialization");
        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(PowerResumeWarmUpDelayMs).ConfigureAwait(false);
                _isPowerSuspended = false;
                if (_isSessionLocked)
                {
                    _needsPowerResumeWarmUp = true;
                    _isSuspended = true;
                    Log.Info("System resumed from sleep, but workstation is locked: keeping hardware polling paused until unlock");
                    return;
                }

                _isSuspended = false;
                ExecutePowerResumeWarmUp();
            }
            catch (Exception ex)
            {
                Log.Error($"Error during resume warm-up: {ex.Message}");
            }
        });
    }

    internal void ExecutePowerResumeWarmUp()
    {
        if (_disposed || _isSessionLocked)
        {
            return;
        }

        if (ThrowInPowerResumeWarmUpForTesting)
        {
            throw new InvalidOperationException("Simulated power resume warm-up error");
        }

        ResetGpuMonitors("system power resume");
        _lastPreferredNic = UnsetPreferredNic;
        EnsureNicCounters();

        int ms = Math.Max(100, _cfg.Monitoring.PollIntervalMs);
        _timer?.Change(ms, ms);
        Log.Info("Polling resumed after power resume warm-up");
    }

    private void OnNetworkTopologyChanged()
    {
        if (_isSuspended || _isPowerSuspended || _isSessionLocked)
        {
            return;
        }

        try
        {
            if (ThrowInNetworkChangeForTesting)
            {
                throw new InvalidOperationException("Simulated network change error");
            }

            Log.Debug("Network topology changed, refreshing NIC binding");
            _lastPreferredNic = UnsetPreferredNic;
            EnsureNicCounters();
        }
        catch (Exception ex)
        {
            Log.Error($"Error handling network change: {ex.Message}");
        }
    }

    private void OnDevicePnPChanged()
    {
        if (_isSuspended || _isPowerSuspended || _isSessionLocked)
        {
            return;
        }

        try
        {
            if (ThrowInDevicePnPForTesting)
            {
                throw new InvalidOperationException("Simulated device PnP error");
            }

            Log.Debug("Device PnP event, refreshing disk cache");
            DiskQuery.RefreshDiskCache();
            _cachedDiskTemps.Clear();
            _lastDiskTempQuery = DateTime.MinValue;
        }
        catch (Exception ex)
        {
            Log.Error($"Error handling device PnP change: {ex.Message}");
        }
    }

    private void OnSessionLockStateChanged(bool isLocked)
    {
        if (_disposed)
        {
            return;
        }

        _isSessionLocked = isLocked;
        _isSuspended = _isPowerSuspended || _isSessionLocked;

        if (isLocked)
        {
            Log.Info("Workstation locked: pausing hardware polling");
            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        }
        else
        {
            Log.Info("Workstation unlocked: resuming hardware polling");
            if (_isPowerSuspended)
            {
                Log.Debug("System power is still suspended; keeping polling paused");
                return;
            }

            if (_needsPowerResumeWarmUp)
            {
                _needsPowerResumeWarmUp = false;
                ExecutePowerResumeWarmUp();
            }
            else
            {
                int ms = Math.Max(100, _cfg.Monitoring.PollIntervalMs);
                _timer?.Change(0, ms);
            }
        }
    }

    /// <summary>Releases all managed and unmanaged resources.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _lifecycleManager.DisplayOrDriverChanged -= OnDisplayOrDriverChanged;
        _lifecycleManager.PowerSuspended -= OnPowerSuspended;
        _lifecycleManager.PowerResumed -= OnPowerResumed;
        _lifecycleManager.NetworkTopologyChanged -= OnNetworkTopologyChanged;
        _lifecycleManager.DevicePnPChanged -= OnDevicePnPChanged;
        _lifecycleManager.SessionLockStateChanged -= OnSessionLockStateChanged;

        _timer?.Dispose();
        _diskRead?.Dispose();
        _diskWrite?.Dispose();
        if (_perDiskCounters is not null)
        {
            foreach ((PerformanceCounter? read, PerformanceCounter? write) in _perDiskCounters)
            {
                read?.Dispose();
                write?.Dispose();
            }
        }
        _intelPwrGadget?.Dispose();
        _intelMsr?.Dispose();
        _amdMsr?.Dispose();
        _pawnIoDevice?.Dispose();
        _batterySearcher?.Dispose();
        _nvGpu?.Dispose();
        _amdGpu?.Dispose();
        _intelGpu?.Dispose();
        _wddmGpu?.Dispose();
        _oemFan?.Dispose();
    }

    // Helpers
    private static float ReadPdh(PerformanceCounter? ctr)
    {
        if (ctr is null)
        {
            return 0f;
        }

        try { return Math.Max(0f, ctr.NextValue()); }
        catch (Exception ex)
        {
            Log.Error(ex, "ReadPdh failed");
            return 0f;
        }
    }

    // Log level gating
    private bool ShouldLogTick(string category, int level)
    {
        int mode = category switch
        {
            "cpu" => _cfg.Monitoring.LogCpuMode,
            "gpu" => _cfg.Monitoring.LogGpuMode,
            "ram" => _cfg.Monitoring.LogRamMode,
            "net" => _cfg.Monitoring.LogNetMode,
            "disk" => _cfg.Monitoring.LogDiskMode,
            "battery" => _cfg.Monitoring.LogBatteryMode,
            _ => 1,
        };
        return mode >= level;
    }

    // Metric error deduplication: logs each error once to prevent per-tick spam
    private readonly ConcurrentDictionary<string, byte> _loggedMetricErrors = new();

    private void LogMetricErrorOnce(string category, string errorKey, string message)
    {
        if (!ShouldLogTick(category, 1))
        {
            return;
        }

        if (_loggedMetricErrors.TryAdd(errorKey, 0))
        {
            Log.ErrorMetric(message);
        }
    }
}