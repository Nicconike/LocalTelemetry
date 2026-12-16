# :folder: Repository Structure & Directory Map

An overview of the folder structure and codebase organization of **LocalTelemetry**.

## :folder-tree: Directory Tree Map

```bash
LocalTelemetry/
├── .github/                     # GitHub Actions workflows, release scripts & templates
│   ├── release/                 # Semantic release configuration & signing scripts
│   └── workflows/               # CI/CD, CodeQL, Sonar, and Scorecard pipelines
├── bucket/                      # Scoop package manifest (localtelemetry.json)
├── docs/                        # VitePress documentation portal
│   ├── .vitepress/              # Theme configuration, Lucide plugins & versions
│   ├── latest/                  # Source documentation for the latest version
│   │   ├── user-guide/          # End-user feature guides
│   │   ├── developer-guide/     # Developer architecture and deep-dives
│   │   │   └── reference/       # API, IPC, and Settings specifications
│   │   └── about/               # Background and project motivation
│   └── public/                  # Static images, icons, and videos
├── src/                         # Production source code (.NET 11 + Svelte 5)
│   ├── LocalTelemetry.Core/     # Hardware polling, PawnIO MSR/SMU, SystemInfo, Config
│   │   ├── Config/              # AppSettings.cs and JSON persistence
│   │   ├── Diagnostics/         # Log.cs structured file logger
│   │   ├── Hardware/            # Sensor drivers (NVML, ADL, ControlLib, WDDM, DiskQuery)
│   │   │   └── PawnIo/          # Kernel driver transport and embedded .bin scripts
│   │   └── Models/              # TelemetrySnapshot, Metrics, and DTO models
│   ├── LocalTelemetry.App/      # WPF Desktop host & Win32 taskbar integration
│   │   ├── Overlay/             # TaskbarOverlay.cs and multi-monitor management
│   │   ├── Services/            # AlertService.cs and UpdateCheckService.cs
│   │   ├── Settings/            # SettingsShell.xaml & Svelte 5 WebView2 frontend
│   │   │   └── wwwroot/         # Svelte 5 SPA (Runes + Vite + Bun + TypeScript)
│   │   ├── Tray/                # System tray icon and context menus
│   │   └── Win32/               # TaskbarEmbedder.cs, display info, and native interop
│   └── LocalTelemetry.Notifier/ # Standalone toast notification helper executable
│       ├── Program.cs           # Entry point and named pipe server
│       └── ToastForm.cs         # Non-activating slide-in toast window
├── tests/                       # Automated test suites
│   ├── LocalTelemetry.Core.Tests/     # Unit tests for hardware, models, and config
│   ├── LocalTelemetry.App.Tests/      # Unit tests for alerts, updates, and Win32 interop
│   │   └── Settings/wwwroot/          # Vitest unit tests for Svelte components
│   └── LocalTelemetry.Notifier.Tests/ # Unit tests for notifier IPC contracts
├── setup.iss                    # Inno Setup 7 installer compilation script
└── LocalTelemetry.slnx          # Visual Studio XML solution file
```

---

## :layers: Module Responsibilities

### `LocalTelemetry.Core` (.NET 11)
- Domain and hardware layer with zero UI dependencies.
- Interfaces with the `PawnIO` kernel driver for processor MSRs and AMD SMU readings.
- Discovers hardware specifications (`HardwareInventory.cs`) and manages configuration (`AppSettings.cs`).
- Tracks network usage and imports historical records from Windows SRUM (`TrafficHistoryStore.cs`).

### `LocalTelemetry.App` (.NET 11 WPF)
- Primary application host process.
- Embeds the layered transparent overlay into the Windows taskbar shell (`TaskbarEmbedder.cs`).
- Manages the system tray icon, tooltips, and context menus (`TrayIconManager.cs`).
- Evaluates threshold alerts and dispatches warnings (`AlertService.cs`).
- Hosts the Svelte 5 settings panel inside Microsoft WebView2 (`SettingsShell.xaml.cs`).

### `LocalTelemetry.Notifier` (.NET 11 WinForms)
- Standalone out-of-process toast notification helper.
- Communicates with the main app through an asynchronous Windows Named Pipe (`LocalTelemetryNotifier`).
- Displays non-activating slide-in windows (`WS_EX_NOACTIVATE`) to protect gaming focus.

### `Settings/wwwroot` (Svelte 5 / TypeScript)
- Embedded single-page application built with Svelte 5 runes (`$state`, `$derived`, `$effect`).
- Communicates bidirectionally with the C# host using JSON WebMessages.
