# :cpu: Hardware Sensor Architecture & Driver Implementation

LocalTelemetry reads low-level hardware registers directly from kernel drivers, vendor dynamic link libraries, and Windows performance counters.

## :layers: Hardware Sensor Architecture

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'fontFamily': 'Inter, system-ui, sans-serif', 'fontSize': '13px'}, 'flowchart': {'htmlLabels': true, 'nodeSpacing': 28, 'rankSpacing': 32, 'padding': 18, 'curve': 'basis'}}}%%
flowchart TD
    Lifecycle["<b>HardwareLifecycleManager.cs</b><br/>Power & Display Reset Coordinator"]
    Core["<b>LocalTelemetry.Core</b><br/>HardwareMonitor.cs Polling Coordinator"]

    %% 1. CPU TELEMETRY PIPELINE
    subgraph CpuChain["1. CPU Telemetry Pipeline (MSRs, SMU & Kernel)"]
        IntelPawn["<b>Intel Core / Xeon</b><br/>PawnIO IntelMSR (0x1A2 & 0x1B1)"]
        AmdPawn["<b>AMD Ryzen / EPYC</b><br/>PawnIO RyzenSMU (PM Table)"]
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
        BatStats["<b>System Battery</b><br/>GetSystemPowerStatus & root\wmi"]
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
| **CPU Temperature** | **Intel:** `PawnIO IntelMSR` (MSR `0x1B1` / `0x1A2`)<br/>**AMD:** `PawnIO RyzenSMU` (PM Table) | `MSAcpi_ThermalZoneTemperature` (WMI ACPI) |
| **CPU Frequency** | `PawnIO APERF/MPERF` MSR delta $\times$ `_maxCpuMhz` | `IntelPowerGadget` (`EnergyLib64.dll`) / None |
| **CPU Package Power** | `RAPL` Energy Status MSRs (`0x606` / `0x611`) | None (returns `0W` on failure) |
| **RAM Usage** | `GlobalMemoryStatusEx` (Win32 API) | None |
| **GPU Utilization** | **NVIDIA:** `NVML` (`nvml.dll`)<br/>**AMD:** `ADL` (`atiadlxx.dll`)<br/>**Intel:** `IGCL` (`ControlLib.dll`) | `WddmGpuMonitor.cs` (PDH `\GPU Engine(*)\Utilization Percentage`) |
| **GPU Temperature** | **NVIDIA:** `nvmlDeviceGetTemperature`<br/>**AMD:** `ADL_Overdrive5_Temperature_Get`<br/>**Intel:** `ctlEnumTemperatureSensors` | None (returns `0°C` on missing vendor API) |
| **GPU VRAM Usage** | **NVIDIA:** `nvmlDeviceGetMemoryInfo`<br/>**AMD:** `ADL_Adapter_MemoryInfo_Get`<br/>**Intel:** `ctlEnumMemoryModules` / `ctlMemoryGetState` | `WddmGpuMonitor.cs` (PDH `\GPU Adapter Memory(*)\Shared Usage`) |
| **GPU Power Draw** | **NVIDIA:** `nvmlDeviceGetPowerUsage`<br/>**AMD:** `ADL_Overdrive5_PowerLimit_Get`<br/>**Intel iGPU:** Intel RAPL PP1 MSR (`0x641`) | None (returns `0W` on missing sensor) |
| **Disk Throughput** | `\PhysicalDisk(_Total)\Disk Read & Write Bytes/sec` (PDH) | None (metadata like NVMe/SATA handled by `DiskQuery.cs`) |
| **Network Speeds** | `NetworkInterface.GetIPv4Statistics()` per-tick delta | None (ESE SRUM DB used only for historical offline backfill) |
| **Battery Level & W** | `GetSystemPowerStatus` (Level/Status) & `root\wmi` `BatteryStatus` (Watts) | None (Desktop systems without battery return empty / 0) |

---

## :shield: Kernel Access with PawnIO

### Driver Provisioning & Micro-Scripts

`LocalTelemetry.Core/Hardware/PawnIo/` manages direct communication with the PawnIO kernel driver:

- **Silent Setup**: `PawnIoDevice.TryInstall` executes `PawnIO_setup.exe -install -silent` during elevated setup.
- **Embedded Scripts (`.bin`)**: Uploads pre-compiled hardware definition micro-scripts to the driver on initialization:
  - `IntelMSR.bin`, `IntelMCHBAR.bin`: Intel MSR and memory controller hub BAR access.
  - `RyzenSMU.bin`: Ryzen SMU mailbox interface for Zen 2 through Zen 5 architectures.
  - `AMDFamily17.bin`: AMD CPU family models and MSR/SMU routines.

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

### AMD Ryzen SMU PM Table

AMD Ryzen processors expose telemetry through the System Management Unit (SMU) mailbox:

- Writes SMU commands through PCI configuration registers to request the power management (PM) table address.
- Maps physical table addresses into user-mode memory via PawnIO.
- Decodes true package power, core clock frequencies, and core temperatures for Zen architectures.

---

## :gpu: GPU Hardware Interfaces

### NVIDIA (NVML)
- Dynamically loads `nvml.dll` from `C:\Windows\System32`.
- Queries `nvmlDeviceGetUtilizationRates`, `nvmlDeviceGetTemperature`, `nvmlDeviceGetMemoryInfo`, and `nvmlDeviceGetPowerUsage`.

### AMD Radeon (ADL)
- Dynamically loads `atiadlxx.dll` or `atiadlxy.dll`.
- Uses ADL Overdrive 5 interfaces (`ADL_Overdrive5_Temperature_Get`, `ADL_Overdrive5_CurrentActivity_Get`, `ADL_Overdrive5_PowerLimit_Get`) for clocks, temperatures, and power limits.

### Intel Arc (IGCL)
- Loads `ControlLib.dll` to query Intel discrete GPU telemetry.

### Universal Windows Fallback (WDDM 3.x)
- When dedicated vendor libraries are absent, `WddmGpuMonitor.cs` queries the Windows Performance Data Helper (PDH) wildcard counters.
- Collects `\GPU Engine(*)\Utilization Percentage` for 3D/compute engine load and `\GPU Adapter Memory(*)\Shared Usage` for VRAM telemetry.
