# :cpu: Backend Architecture & Telemetry Engine

This page details the architectural design of the C# backend powering **LocalTelemetry.Core** and **LocalTelemetry.App**.

## :layers: Core Architecture (LocalTelemetry.Core)

`LocalTelemetry.Core` is built as a pure .NET 11 class library with zero UI dependencies, keeping hardware monitoring logic fast, testable, and isolated.

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'fontFamily': 'Inter, system-ui, sans-serif', 'fontSize': '13px'}, 'flowchart': {'htmlLabels': true, 'nodeSpacing': 24, 'rankSpacing': 34, 'padding': 16, 'curve': 'basis'}}}%%
flowchart TD
    %% 1. HARDWARE DRIVERS & OS SENSING
    subgraph Drivers["Hardware Drivers & OS Sensing"]
        PawnIO["<b>PawnIO Driver</b><br/>CPU MSRs & SMU Registers"]
        GPUApis["<b>GPU Vendor APIs</b><br/>NVML • ADL • IGCL • WDDM"]
        WinSensors["<b>Windows Subsystems</b><br/>Storage • Network • Battery"]
        OSEvents["<b>OS System Events</b><br/>Power State • Display PnP"]
    end

    %% 2. CORE TELEMETRY ENGINE
    subgraph CoreEngine["LocalTelemetry.Core Engine (.NET 11)"]
        LifecycleMgr["<b>HardwareLifecycleManager.cs</b><br/>Power & Display Lifecycle"]
        HWCoordinator["<b>HardwareMonitor.cs</b><br/>Sensor Polling Coordinator"]

        HWInventory["<b>HardwareInventory.cs</b><br/>Hardware Fingerprinting"]
        AppConfig["<b>AppSettings.cs</b><br/>Configuration Engine"]
        TrafficStore["<b>TrafficHistoryStore.cs</b><br/>Bandwidth History Store"]

        StateCache[("hardware_state.json")]
        ConfigFile[("settings.json")]
        TrafficFile[("internet_usage.jsonl")]

        Snapshot["<b>TelemetrySnapshot</b><br/>Immutable Telemetry Record"]

        HWInventory <--> StateCache
        AppConfig <--> ConfigFile
        TrafficStore <--> TrafficFile

        LifecycleMgr -->|"Lifecycle triggers"| HWCoordinator
        HWCoordinator -->|"Queries specs"| HWInventory
        HWCoordinator -->|"Reads config"| AppConfig
        HWCoordinator -->|"Updates metrics"| TrafficStore
        HWCoordinator ==>|"Builds snapshot"| Snapshot
    end

    %% 3. HOST APPLICATION & UI SUBSYSTEM
    subgraph HostApp["LocalTelemetry.App (WPF) & IPC"]
        AppLifecycle["<b>App.xaml.cs</b><br/>DI Host & Event Dispatcher"]

        OverlayMgr["<b>TaskbarOverlayManager.cs</b><br/>Multi-Monitor Coordinator"]
        Alerts["<b>AlertService.cs</b><br/>Threshold Monitor"]
        SettingsWnd["<b>SettingsShell</b><br/>WebView2 Window"]

        Overlay["<b>TaskbarOverlay.cs</b><br/>GDI+ Taskbar Band"]
        Tray["<b>TrayIconManager.cs</b><br/>NotifyIcon Tooltip"]
        Notifier["<b>LocalTelemetry.Notifier</b><br/>Named Pipe Toasts"]
        SvelteUI["<b>Svelte 5 Settings UI</b><br/>TypeScript & Runes"]
        UpdateChecker["<b>UpdateCheckService.cs</b><br/>Release Client"]
        GitHubAPI["<b>GitHub Releases API</b><br/>Version Endpoint"]

        AppLifecycle ==>|"Updates display"| OverlayMgr
        AppLifecycle ==>|"Evaluates alerts"| Alerts
        AppLifecycle -.->|"Hosts UI"| SettingsWnd
        AppLifecycle ==>|"Checks version"| UpdateChecker

        OverlayMgr --> Overlay
        OverlayMgr -.-> Tray
        Alerts -->|"Named Pipe"| Notifier
        SettingsWnd <-->|"WebMessage"| SvelteUI
        UpdateChecker -->|"HTTPS"| GitHubAPI
    end

    %% INTER-LAYER DATA FLOWS
    PawnIO -->|"CPU telemetry"| HWCoordinator
    GPUApis -->|"GPU telemetry"| HWCoordinator
    WinSensors -->|"Disk & net telemetry"| HWCoordinator
    OSEvents -->|"OS notifications"| LifecycleMgr

    LifecycleMgr -.->|"Topology change"| AppLifecycle
    Snapshot ==>|"SnapshotReady(snap)"| AppLifecycle

    %% STYLING & CLASSES
    class PawnIO,GPUApis,WinSensors,OSEvents driverNode
    class HWCoordinator,LifecycleMgr,HWInventory,AppConfig,TrafficStore coreNode
    class Snapshot modelNode
    class StateCache,TrafficFile,ConfigFile,GitHubAPI dataNode
    class AppLifecycle,SettingsWnd,UpdateChecker appNode
    class Overlay,Tray,Alerts,OverlayMgr shellNode
    class Notifier notifierNode
    class SvelteUI uiNode

    classDef driverNode fill:#0a192f,stroke:#38bdf8,stroke-width:2px,color:#e0f2fe
    classDef coreNode fill:#1e1b4b,stroke:#6366f1,stroke-width:2px,color:#ffffff
    classDef modelNode fill:#312e81,stroke:#818cf8,stroke-width:2px,color:#f5f3ff
    classDef dataNode fill:#271803,stroke:#f59e0b,stroke-width:2px,color:#fef3c7
    classDef appNode fill:#0c2b4d,stroke:#3b82f6,stroke-width:2px,color:#ffffff
    classDef shellNode fill:#062d1f,stroke:#10b981,stroke-width:2px,color:#ecfdf5
    classDef notifierNode fill:#28103d,stroke:#a855f7,stroke-width:2px,color:#f3e8ff
    classDef uiNode fill:#3b1406,stroke:#f97316,stroke-width:2px,color:#ffedd5
```

---

## :sliders-horizontal: Configuration Engine (`AppSettings`)

`AppSettings.cs` manages user preferences with atomic file persistence:

- **Path Initialization**: Detects `app.mode` marker file at startup.
  - If `app.mode` exists (installer mode), data routes to `%LOCALAPPDATA%\LocalTelemetry`.
  - If absent (portable mode), data routes to the executable directory.
- **Atomic Commits**: Writes configuration updates to a temporary file before replacing `settings.json` to prevent partial write corruption.
- **Schema Migration**: Automatically upgrades older configuration versions while preserving existing user preferences.

### Atomic Persistence & Crash Resilience

To guarantee data integrity during sudden power failure, `AppSettings.Save()` uses a two-phase atomic write pattern:

1. Serializes in-memory preferences to a temporary file (`settings.json.tmp`) using `System.Text.Json`.
2. Flushes file buffers to disk storage.
3. Swaps the temporary file into `settings.json` using atomic file replacement (`File.Replace` with fallback).
4. If a failure occurs mid-write, the existing `settings.json` remains intact, avoiding corrupted configurations.

---

## :vector-polygon: Hardware Coordinator (`HardwareMonitor`)

`HardwareMonitor.cs` coordinates periodic polling across all hardware subsystems:

- Runs an asynchronous polling loop configured by `PollIntervalMs` (`1 s` to `5 s`).
- Queries CPU registers, vendor GPU APIs, network adapter deltas, and storage performance counters.
- Generates immutable `TelemetrySnapshot` records consumed by the taskbar overlay, tray tooltip, and alert service.
- Halts inactive sensor loops when components are toggled off in Settings.

---

## :power: System Lifecycle Transitions (`HardwareLifecycleManager`)

`HardwareLifecycleManager.cs` listens for Windows power, display, and network topology events:

- **Power Resume**: Pauses polling during sleep and hibernations. When the system wakes, waits a 3-second stabilization delay before polling PCIe buses.
- **Display Configuration Changes**: Re-initializes WDDM graphics handles and notifies `TaskbarOverlayManager` when resolution or monitor topology changes.
- **Network Changes**: Refreshes interface lists and rebinds performance counters when network adapters connect or disconnect.

---

## :fingerprint-pattern: Hardware Fingerprinting & Traffic Store

- **`HardwareInventory.cs`**: Queries CPU specifications, memory modules, GPU adapters, and physical storage bus descriptors. Caches results in `hardware_state.json` to speed up subsequent launches.
- **`TrafficHistoryStore.cs`**: Accumulates daily upload and download totals. Writes records to `internet_usage.jsonl` using JSON Lines format with automatic midnight date rollover.

### Windows SRUM Forensic Importer (`EseNetworkUsageReader`)

LocalTelemetry includes a forensic backfill engine implemented in `EseNetworkUsageReader.cs` and `WindowsNetworkUsageProvider.cs`:

- **Volume Shadow Copy Snapshot**: Windows locks the active System Resource Usage Monitor database (`C:\Windows\System32\sru\SRUDB.dat`). LocalTelemetry invokes `esentutl.exe /y /vss` to create a shadow copy in a temporary working folder.
- **Extensible Storage Engine (ESE) Parsing**: Uses managed `Microsoft.Isam.Esent` Jet interop APIs to attach, mount, and scan table `{973F5D5C-1D90-4944-BE8E-24B94231A174}` (Network Data Usage).
- **Date Aggregation & Deduplication**: Aggregates raw byte records into calendar-day buckets, discards loopback interfaces, and merges historical totals into `TrafficHistoryFile` without duplicating existing monitored days.

::: tip API Specifications
For complete C# class signatures, method parameters, and event contracts, see the [C# Core API Reference](./reference/core-api.md).
:::
