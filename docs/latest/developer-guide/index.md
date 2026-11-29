# :code-xml: Developer Guide & Architecture

Welcome to the **LocalTelemetry Developer Guide**. This section describes system architecture, hardware sensor drivers, Win32 taskbar integration, IPC protocols, and automated build pipelines.

## :layers: High-Level System Architecture

LocalTelemetry comprises three C# (.NET 10) projects, an embedded Svelte 5 frontend, and automated test suites:

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'fontFamily': 'Inter, system-ui, sans-serif', 'fontSize': '13px'}, 'flowchart': {'htmlLabels': true, 'nodeSpacing': 30, 'rankSpacing': 36, 'padding': 18, 'curve': 'basis'}}}%%
flowchart TD
    %% Rank 1: Sensors
    PawnIo["<b>PawnIO Driver</b><br/>Intel & AMD MSRs / SMU"]
    GpuApis["<b>GPU & System APIs</b><br/>NVML • ADL • WDDM • PDH"]

    %% Rank 2: Core
    Core["<b>LocalTelemetry.Core (.NET 10)</b><br/>Hardware Sensing Engine"]
    Storage["<b>Storage & System State</b><br/>settings.json • hardware_state.json"]

    %% Rank 3: Apps
    App["<b>LocalTelemetry.App (WPF)</b><br/>Taskbar & Tray Host"]
    Notifier["<b>LocalTelemetry.Notifier</b><br/>Out-of-Process Toasts"]

    %% Rank 4: Shell Integration
    Taskbar["<b>Windows Taskbar Overlay</b><br/>GDI+ Docked HWND Surface"]
    Tray["<b>Notification Area Tray</b><br/>Tooltip Metrics & Menu"]

    %% Rank 5: Windows & UI
    SvelteUI["<b>Svelte 5 Settings UI</b><br/>Runes • Bun • WebView2"]
    ToastAlerts["<b>Desktop Alert Toasts</b><br/>Slide-In Notification Windows"]

    PawnIo -->|Raw MSRs & SMU| Core
    GpuApis -->|GPU Driver Readings| Core
    Core <-->|Atomic I/O| Storage
    Core -->|TelemetrySnapshots| App
    App -->|"Named Pipe"| Notifier

    App -->|Paints Metrics| Taskbar
    App -->|Updates Tooltip| Tray
    App <-->|WebMessages| SvelteUI
    Notifier -->|Renders Windows| ToastAlerts

    Taskbar ~~~ SvelteUI
    Tray ~~~ ToastAlerts

    %% Node Styling Classes
    class PawnIo,GpuApis driverNode
    class Core coreNode
    class Storage dataNode
    class App appNode
    class Notifier notifierNode
    class Taskbar,Tray shellNode
    class SvelteUI uiNode
    class ToastAlerts alertNode

    classDef driverNode fill:#0a192f,stroke:#38bdf8,stroke-width:2px,color:#e0f2fe
    classDef coreNode fill:#1e1b4b,stroke:#6366f1,stroke-width:2px,color:#ffffff
    classDef dataNode fill:#271803,stroke:#f59e0b,stroke-width:2px,color:#fef3c7
    classDef appNode fill:#0c2b4d,stroke:#3b82f6,stroke-width:2px,color:#ffffff
    classDef notifierNode fill:#28103d,stroke:#a855f7,stroke-width:2px,color:#f3e8ff
    classDef shellNode fill:#062d1f,stroke:#10b981,stroke-width:2px,color:#ecfdf5
    classDef uiNode fill:#3b1406,stroke:#f97316,stroke-width:2px,color:#ffedd5
    classDef alertNode fill:#3b0717,stroke:#f43f5e,stroke-width:2px,color:#ffe4e6
```

## :map: Guide Subsystems

### :microchip: Hardware Sensing & Kernel Drivers
- Low-level processor register reading via `PawnIO` (Intel MSRs, AMD Ryzen SMU PM tables).
- Vendor GPU interfaces (NVML, ADL, ControlLib) and WDDM fallbacks.
- Physical storage query interfaces via Win32 IOCTLs (`DiskQuery.cs`).
- See [Hardware Drivers Architecture](./hardware-drivers.md).

### :localtelemetry: C# Monitoring Engine
- Coordinates background sensor polling (`HardwareMonitor.cs`).
- Discovers and caches system specifications (`HardwareInventory.cs`).
- Records daily network traffic (`TrafficHistoryStore.cs`).
- Manages atomic configuration persistence (`AppSettings.cs`).
- See [Backend Architecture](./backend-architecture.md).

### :layout-dashboard: Taskbar Overlay & Win32 Interop
- GDI+ render surface embedded into native taskbar processes (`Shell_TrayWnd`).
- Repositioning loop (200 ms) and Explorer crash recovery watchdog (5 s).
- Low-level mouse hook (`WH_MOUSE_LL`) for clicks and double-click actions.
- See [Taskbar Overlay & Win32 Interop](./taskbar-overlay-interop.md).

### :globe: Svelte 5 & WebView2 Settings UI
- Single-page application built with Svelte 5 runes (`$state`, `$derived`, `$effect`), TypeScript, and Vite.
- Bidirectional JSON messaging bridge over `window.chrome.webview`.
- See [Frontend & WebView2 Architecture](./frontend-webview.md).

### :bell: Out-of-Process Notifier
- Standalone helper process (`LocalTelemetry.Notifier.exe`) communicating via Named Pipes.
- Displays non-activating slide-in toast windows (`WS_EX_NOACTIVATE`) that never interrupt games.
- See [Notifier IPC Subsystem](./notifier-ipc.md).

---

## :wrench: Subsystem Directory Reference

| Project / Directory | Target Framework | Primary Responsibilities |
| :--- | :--- | :--- |
| `src/LocalTelemetry.Core` | .NET 10 | Hardware sensors, PawnIO MSR/SMU reader, SystemInfo, traffic store |
| `src/LocalTelemetry.App` | .NET 10 (WPF) | Taskbar overlay docking, system tray icon, alert service, settings window |
| `src/LocalTelemetry.Notifier` | .NET 10 (WinForms) | Out-of-process toast popups, named pipe server, non-activating window |
| `src/.../Settings/wwwroot` | Svelte 5 / TypeScript | Single-page settings UI, visual themes, WebView2 message client |
| `tests/` | xUnit & Vitest | Automated test suites for hardware, IPC, UI components, and packaging |
