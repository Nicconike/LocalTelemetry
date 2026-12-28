# :folder: Repository Structure & Directory Map

An overview of the folder structure and codebase organization of **LocalTelemetry**.

## :folder-tree: Directory Tree Map

```bash
LocalTelemetry/
├── .github/                     # GitHub Actions workflows, release scripts & templates
│   ├── ISSUE_TEMPLATE/          # Bug, compatibility, feature, and hardware templates
│   ├── release/                 # Semantic release configuration & signing scripts
│   ├── workflows/               # CI/CD, CodeQL, Sonar, Scorecard, triage & labeler
│   └── FUNDING.yml              # GitHub Sponsors & Ko-fi funding metadata
├── bucket/                      # Scoop package manifest (localtelemetry.json)
├── docs/                        # VitePress documentation portal
│   ├── .vitepress/              # Theme configuration, Lucide plugins & versions
│   ├── latest/                  # Source documentation for the latest version
│   │   ├── user-guide/          # End-user feature guides
│   │   ├── developer-guide/     # Developer architecture and deep-dives
│   │   │   └── reference/       # API, IPC, and Settings specifications
│   │   └── about/               # Project motivation and support details
│   ├── public/                  # Static images, icons, and videos
│   ├── scripts/                 # Version snapshot and build helper scripts
├── packaging/                   # Package manager distribution manifests
│   └── winget/                  # WinGet v1.28.0 multi-file manifests
├── src/                         # Production source code (.NET 11 + Svelte 5 + C++17)
│   ├── LocalTelemetry.Core/     # Hardware polling, PawnIO MSR/SMU, ETW FPS, Diagnostics
│   │   ├── Config/              # AppSettings.cs and JSON persistence
│   │   ├── Diagnostics/         # Log.cs, TelemetryCompatibility.cs, SanitizedReportExporter.cs
│   │   ├── Hardware/            # NVML, ADL, IGCL, WDDM, OemFanMonitor, GpuProcessMonitor, ETW FPS
│   │   │   └── PawnIo/          # Kernel driver transport and embedded .bin scripts
│   │   ├── Models/              # TelemetrySnapshot, FrameTimeMetrics, Metrics, and DTOs
│   │   └── README.md            # NuGet package README for LocalTelemetry.Core
│   ├── LocalTelemetry.App/      # WPF Desktop host & Win32 taskbar integration
│   │   ├── Overlay/             # TaskbarOverlay, GamingOsdManager, OsdSharedMemoryPublisher, RTSS
│   │   ├── Services/            # AlertService, NotificationClient, UpdateCheckService, LiveTelemetryIpc
│   │   ├── Settings/            # SettingsShell.xaml & Svelte 5 WebView2 frontend
│   │   │   └── wwwroot/         # Svelte 5 SPA (src/components, src/lib, Vite, Bun, dist)
│   │   ├── Tray/                # System tray icon and context menus
│   │   └── Win32/               # TaskbarEmbedder, TaskbarItemsService, GlobalHotkeyManager, interop
│   ├── LocalTelemetry.Notifier/ # Standalone toast notification helper executable
│   │   ├── Program.cs           # Entry point and named pipe server
│   │   └── ToastForm.cs         # Non-activating slide-in toast window
│   └── LocalTelemetry.OsdHook/  # Native C++17 DLL (CMake + MinHook) for Exclusive Fullscreen OSD
├── tests/                       # Automated test suites
│   ├── LocalTelemetry.Core.Tests/     # Unit tests (Config, Diagnostics, Hardware, Models)
│   ├── LocalTelemetry.App.Tests/      # Unit tests (Overlay, Services, Settings, Tray, Win32)
│   │   └── Settings/wwwroot/          # Vitest unit tests for Svelte components
│   ├── LocalTelemetry.Notifier.Tests/ # Unit tests for notifier IPC contracts
│   └── LocalTelemetry.Release.Tests/  # Release changelog and domain tests
├── CHANGELOG.md                 # Generated release changelog
├── LICENSE                      # GNU GPLv3 license
├── setup.iss                    # Inno Setup 7 installer compilation script
└── LocalTelemetry.slnx          # Visual Studio XML solution file
```

---

## :layers: Module Responsibilities

### `LocalTelemetry.Core` (.NET 11)
- Domain and hardware layer with zero UI dependencies (also published to NuGet).
- Interfaces with the `PawnIO` kernel driver for processor MSRs and AMD SMU readings, plus `OemFanMonitor` and `GpuProcessMonitor`.
- Captures DXGI Present ETW events (`EtwFpsCaptureProvider`) and aggregates frame-time metrics (`FrameTimeAggregator`).
- Discovers hardware specifications (`HardwareInventory.cs`), manages configuration (`AppSettings.cs`), and tracks network history (`TrafficHistoryStore.cs`).
- Provides diagnostics (`TelemetryCompatibilityEvaluator`, `SanitizedReportExporter`) and `--demo` waveforms (`DemoTelemetryProvider`).

### `LocalTelemetry.App` (.NET 11 WPF)
- Primary application host process.
- Embeds the layered transparent overlay into the Windows taskbar shell (`TaskbarEmbedder.cs`).
- Manages the Gaming OSD (`GamingOsdManager.cs`, `GamingOsdWindow.cs`, `OsdSharedMemoryPublisher.cs`, `RtssSharedMemoryWriter.cs`) and global hotkeys (`GlobalHotkeyManager.cs`).
- Manages the system tray icon, tooltips, and context menus (`TrayIconManager.cs`), and evaluates threshold alerts (`AlertService.cs`, `NotificationClient.cs`).
- Hosts the Svelte 5 settings panel inside Microsoft WebView2 (`SettingsShell.xaml.cs`) with out-of-process `LiveTelemetryIpc` shared memory.

### `LocalTelemetry.Notifier` (.NET 11 WinForms)
- Standalone out-of-process toast notification helper.
- Communicates with the main app through an asynchronous Windows Named Pipe (`LocalTelemetryNotifier`).
- Displays non-activating slide-in windows (`WS_EX_NOACTIVATE`) to protect gaming focus.

### `LocalTelemetry.OsdHook` (Native C++17)
- Optional CMake-built DLL using MinHook v1.3.3 for Exclusive Fullscreen OSD rendering.
- Maps `Local\LocalTelemetry_OsdSharedMem` via `SharedMemReader` and hooks Direct3D 9, Direct3D 11, Direct3D 12, OpenGL, and Vulkan.

### `Settings/wwwroot` (Svelte 5 / TypeScript)
- Embedded single-page application built with Svelte 5 runes (`$state`, `$derived`, `$effect`), including `DashboardPage.svelte` and `GamingOsdPage.svelte`.
- Communicates bidirectionally with the C# host using JSON WebMessages.
