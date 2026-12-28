# :cpu: Hardware Sensor Architecture & Driver Implementation

LocalTelemetry reads low-level hardware registers directly from kernel drivers, vendor dynamic link libraries, and Windows performance counters.

## :layers: Hardware Sensor Architecture

```mermaid
flowchart TD
    Lifecycle["<b>HardwareLifecycleManager.cs</b><br/>Power & Display Reset Coordinator"]
    Core["<b>LocalTelemetry.Core</b><br/>HardwareMonitor.cs Polling Coordinator"]

    %% 1. CPU TELEMETRY PIPELINE
    subgraph CpuChain["1. CPU Telemetry Pipeline (MSRs, SMN/SMU & Kernel)"]
        IntelPawn["<b>Intel Core / Xeon</b><br/>PawnIO IntelMSR (0x1A2 & 0x1B1)"]
        AmdPawn["<b>AMD Ryzen / EPYC</b><br/>PawnIO RyzenSMU (SMN & PM Table)"]
        WinCpu["<b>Windows Kernel</b><br/>GetSystemTimes (CPU Load %)"]

        CpuFallback["<b>Universal CPU Fallback</b><br/>WMI ACPI Thermal & Intel Power Gadget"]

        IntelPawn -.->|Absent| CpuFallback
        AmdPawn -.->|Absent| CpuFallback
    end

    %% 2. GPU TELEMETRY PIPELINE
    subgraph GpuChain["2. GPU Telemetry Pipeline (Native Drivers & WDDM)"]
        Nvml["<b>NVIDIA GeForce / RTX</b><br/>NvGpuMonitor (nvml.dll)"]
        Adl["<b>AMD Radeon</b><br/>AmdGpuMonitor (atiadlxx.dll)"]
        Igcl["<b>Intel Arc / Iris</b><br/>IntelGpuMonitor (ControlLib.dll)"]

        WddmFallback["<b>Universal GPU Fallback</b><br/>WddmGpuMonitor (PDH Engine & Memory)"]

        Nvml -.->|Absent| WddmFallback
        Adl -.->|Absent| WddmFallback
        Igcl -.->|Absent| WddmFallback
    end

    %% 3. STORAGE, NETWORK & BATTERY
    subgraph SystemSensors["3. Storage, Network & Battery Telemetry"]
        DiskIO["<b>Physical Disks</b><br/>PDH Bytes/sec & DiskQuery IOCTL"]
        NetStats["<b>Network Interfaces</b><br/>IPv4 Octets & SRUM DB Backfill"]
        BatStats["<b>System Battery</b><br/>GetSystemPowerStatus & WMI BatteryStatus"]
    end

    Lifecycle -->|"Reset triggers"| Core
    Core ==>|"1. Poll CPU registers"| CpuChain
    CpuChain ==>|"2. Poll GPU drivers"| GpuChain
    GpuChain ==>|"3. Poll storage & network"| SystemSensors

    class Core,Lifecycle coreNode
    class IntelPawn,AmdPawn,WinCpu,Nvml,Adl,Igcl,DiskIO,NetStats,BatStats driverNode
    class CpuFallback,WddmFallback fallbackNode

    classDef coreNode fill:#1e1b4b,stroke:#6366f1,stroke-width:2px,color:#ffffff
    classDef driverNode fill:#0a192f,stroke:#38bdf8,stroke-width:2px,color:#e0f2fe
    classDef fallbackNode fill:#1e293b,stroke:#94a3b8,stroke-width:2px,color:#f1f5f9
```

---

## :file-text: Sensor Sources & Fallback Hierarchy

| Metric Category | Primary API Source (by Vendor / Subsystem) | Fallback / Alternative |
| :--- | :--- | :--- |
| **CPU Usage** | `GetSystemTimes` (Win32 kernel32 API) | None (returns `0%` on failure) |
| **CPU Temperature** | **Intel:** `PawnIO IntelMSR` (MSR `0x1B1` / `0x1A2`)<br/>**AMD:** `PawnIO RyzenSMU` (SMN `0x00059800` & PM Table) | `MSAcpi_ThermalZoneTemperature` (WMI ACPI) |
| **CPU Frequency** | `PawnIO APERF/MPERF` MSR delta × `_maxCpuMhz` | `IntelPowerGadget` (`EnergyLib64.dll`) / None |
| **CPU Package Power** | `RAPL` Energy Status MSRs (`0x606` / `0x611`) | None (returns `0W` on failure) |
| **RAM Usage** | `GlobalMemoryStatusEx` (Win32 API) | None |
| **GPU Utilization** | **NVIDIA:** `NVML` (`nvml.dll`)<br/>**AMD:** `ADL` (`atiadlxx.dll`)<br/>**Intel:** `IGCL` (`ControlLib.dll`) | `WddmGpuMonitor.cs` (PDH `\GPU Engine(*)\Utilization Percentage`) |
| **GPU Temperature** | **NVIDIA:** `nvmlDeviceGetTemperature`<br/>**AMD:** `ADL_Overdrive5_Temperature_Get`<br/>**Intel:** `ctlEnumTemperatureSensors` | None (returns `0°C` on missing vendor API) |
| **GPU VRAM Usage** | **NVIDIA:** `nvmlDeviceGetMemoryInfo`<br/>**AMD:** `ADL_Adapter_MemoryInfo_Get`<br/>**Intel:** `ctlEnumMemoryModules` / `ctlMemoryGetState` | `WddmGpuMonitor.cs` (PDH `\GPU Adapter Memory(*)\Total Committed`, fallback `\Shared Usage`) |
| **GPU Power Draw** | **NVIDIA:** `nvmlDeviceGetPowerUsage`<br/>**AMD:** `ADL_Overdrive5_PowerLimit_Get`<br/>**Intel:** `IntelGpuMonitor.GetPowerDrawW` (IGCL `GetEnergyCounter`) | Intel iGPU fallback: Intel RAPL PP1 MSR (`0x641`), or `0W` |
| **Disk Throughput** | `\PhysicalDisk(_Total)\Disk Read & Write Bytes/sec` (PDH) | None (metadata like NVMe/SATA handled by `DiskQuery.cs`) |
| **Network Speeds** | `NetworkInterface.GetIPv4Statistics()` per-tick delta | None (ESE SRUM DB used only for historical offline backfill) |
| **Battery Level & W** | `GetSystemPowerStatus` (Level/Status) & `root\wmi` `BatteryStatus` (Watts) | None (Desktop systems without battery return empty / 0) |
| **OEM Fan Speeds** | `OemFanMonitor` (`LENOVO_OTHER_METHOD` / `AsusAtkWmi_WMNB` WMI) | Returns `(0, 0)` when unavailable |
| **Active GPU Processes** | `GpuProcessMonitor` (NVML running compute + graphics processes) | PDH `\GPU Engine` instance name parsing |
| **FPS & Frame Times** | `EtwFpsCaptureProvider` (DXGI, DxgKrnl, and D3D9 ETW) & `FrameTimeAggregator` | `HookFpsReader` when `LocalTelemetry.OsdHook.dll` is injected |

---

## :file-key: Kernel Access with PawnIO

### Driver Provisioning & Micro-Scripts

`LocalTelemetry.Core/Hardware/PawnIo/` manages direct communication with the PawnIO kernel driver:

- **Silent Setup**: `PawnIoDevice.TryInstall` executes `PawnIO_setup.exe -install -silent` during elevated setup.
- **Embedded Scripts (`.bin`)**: Loads pre-compiled hardware definition micro-scripts into PawnIO on initialization:
    - `IntelMSR.bin`: Intel MSR access (temperatures, TjMax, RAPL package energy, APERF/MPERF clocks).
    - `AMDFamily17.bin` (with fallback to `RyzenSMU.bin`): AMD Ryzen SMN (`THM_TCON_CUR_TMP`) and SMU mailbox interface for Zen 1 through Zen 5 architectures.

### Kernel Security Model & Windows 11 HVCI / VBS Compliance

LocalTelemetry and PawnIO comply with strict Windows 11 security policies:

- **Microsoft WHQL Digital Signature**: The PawnIO driver binary carries an authentic Microsoft Windows Hardware Quality Labs (WHQL) signature. Windows loads the driver without requiring Test Signing or disabling Driver Signature Enforcement (DSE).
- **Virtualization-Based Security (VBS) & HVCI**: Hypervisor-Enforced Code Integrity (HVCI) blocks vulnerable drivers. PawnIO executes isolated micro-scripts and does not perform arbitrary physical memory writes. It complies with Microsoft Memory Integrity requirements.
- **Zero Kernel Hooking**: The driver does not hook the SSDT, patch kernel functions, or intercept system calls. It only executes specific, read-only MSR and PCI configuration queries.
- **Graceful Uninstallation**: The uninstaller invokes `pnputil.exe /delete-driver <oem.inf> /uninstall /force` to completely remove the driver package from the Windows DriverStore.

### Intel Processor Registers

- **TjMax (Maximum Junction Temp)**: Read from MSR `0x1A2` (`IA32_TEMPERATURE_TARGET`). Bits `[23:16]` define TjMax in °C.
- **Current Temperature**: Read from MSR `0x1B1` (`IA32_PACKAGE_THERM_STATUS`). Current temp = `TjMax - DigitalReadout`.
- **Package Energy**: Read from MSR `0x606` (`MSR_RAPL_POWER_UNIT`) and MSR `0x611` (`MSR_PKG_ENERGY_STATUS`).
- **Core Clocks**: Read from APERF (MSR `0xE8`) and MPERF (MSR `0xE7`) deltas to calculate true effective frequency.

### AMD Ryzen SMN & SMU PM Table

AMD Ryzen processors expose telemetry through System Management Network (SMN) registers and the System Management Unit (SMU) mailbox:

- Primary temperature reading via SMN register `0x00059800` (`THM_TCON_CUR_TMP`) across Zen 1–5 architectures.
- Writes SMU commands through PCI configuration registers to request the power management (PM) table address.
- Maps physical table addresses into user-mode memory via PawnIO to decode package power, core clocks, and fallback temperatures.

---

## :gpu: GPU Hardware Interfaces

### NVIDIA (NVML)
- Dynamically loads `nvml.dll` from `C:\Windows\System32`.
- Queries `nvmlDeviceGetUtilizationRates`, `nvmlDeviceGetTemperature`, `nvmlDeviceGetMemoryInfo`, `nvmlDeviceGetPowerUsage`, `nvmlDeviceGetClockInfo` (core and memory clocks), `nvmlDeviceGetPowerManagementLimitConstraints` (`MaxTdpW` including Dynamic Boost), `nvmlDeviceGetCurrentClocksThrottleReasons` (`THRM`, `PWR`, `VLT`), and `nvmlDeviceGetFanSpeed` (`FanSpeedPct`).

### AMD Radeon (ADL / ADL2)
- Dynamically loads `atiadlxx.dll` or `atiadlxy.dll`.
- Queries `ADL2_New_QueryPMLogData_Get` and ADL Overdrive 5 interfaces (`ADL_Overdrive5_Temperature_Get`, `ADL_Overdrive5_CurrentActivity_Get`, `ADL_Overdrive5_PowerLimit_Get`) for clocks, temperatures, and power draw.

### Intel Arc & Xe Graphics (IGCL)
- Loads `ControlLib.dll` to query Intel discrete and integrated GPU telemetry, including energy-counter power draw (`GetPowerDrawW`), memory clock (`GetMemoryClockMHz`), fan speed (`GetFanSpeed`), thermal limit (`GetThermalLimitC`), sustained/burst power limits (`GetPowerLimitsW`), and thermal/power throttle indicators (`GetLimitReason`).

### Universal Windows Fallback (WDDM 3.x)
- When dedicated vendor libraries are absent, `WddmGpuMonitor.cs` queries the Windows Performance Data Helper (PDH) wildcard counters.
- Collects `\GPU Engine(*)\Utilization Percentage` for 3D/compute engine load and `\GPU Adapter Memory(*)\Total Committed` (falling back to `\Shared Usage`) for VRAM telemetry.

---

## :hard-drive: Storage SMART & Temperature Fallbacks (`DiskQuery`)

`DiskQuery.cs` queries per-drive health, wear, TBW/TBR, and operating temperature across NVMe, SATA, SAS, and USB-bridged drives:

1. **Direct IOCTL Paths**: Queries drive health and temperature via `QueryNvmeSmart` (`ProtocolTypeNvme` health log page `0x02`), `QueryAtaPassThroughSmart`, `QuerySmartRcvDriveData` (`SMART_RCV_DRIVE_DATA`), `QuerySatScsiPassThroughSmart` (SAT SCSI Pass-Through for USB bridges), and `QueryStorageDeviceTemperature` (`IOCTL_STORAGE_QUERY_PROPERTY`).
2. **WMI Fallbacks**: Falls back to `QueryWmiAtaSmart` (`MSStorageDriver_ATAPISmartData`) and `QueryMsftStorageReliabilityTemperature` (`MSFT_StorageReliabilityCounter`) when direct IOCTL access is restricted.
