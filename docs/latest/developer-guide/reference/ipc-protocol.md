# :radio: WebView2 & Named Pipe IPC Protocol Reference

This document specifies the inter-process communication contracts for LocalTelemetry:

1. **WebView2 Bridge**: Bidirectional JSON messaging between C# (`SettingsShell.xaml.cs`) and Svelte 5 (`bridge.ts`).
2. **Named Pipe IPC**: Asynchronous notification pipeline between `LocalTelemetry.exe` and `LocalTelemetry.Notifier.exe`.

---

## :bridge: WebView2 Bridge Architecture

All messages travel over Microsoft WebView2 using asynchronous JSON envelopes:

- **Inbound (JavaScript -> C#):** `window.chrome.webview.postMessage(jsonString)`
- **Outbound (C# -> JavaScript):** `CoreWebView2.PostWebMessageAsJson(jsonString)`

```typescript
interface WebMessageEnvelope<T = unknown> {
    type: string;
    payload?: T;
}
```

---

## :log-in: Inbound WebMessage Catalog (Frontend -> C# Host)

The C# controller handles 27 inbound message types in `SettingsShell.xaml.cs`.

### 1. `getSettings`

Requests active application settings.

- **Payload:** None.
- **Response:** Dispatches outbound `settings` message.

### 2. `saveSettings`

Submits updated configuration for audit diff logging and file persistence.

- **Payload:** `SettingsDto` object matching `settings.json`.
- **Response:** Dispatches outbound `saved` message with optional error string.

### 3. `getNics`

Requests active physical network adapters with default gateways.

- **Payload:** None.
- **Response:** Dispatches outbound `nics` message.

### 4. `getTrafficMonths`

Requests available calendar month strings from historical traffic storage.

- **Payload:** None.
- **Response:** Dispatches outbound `trafficMonths` message (`string[]` e.g. `["2026-10", "2026-09"]`).

### 5. `getSystemInfo`

Requests complete hardware discovery specifications and runtime diagnostic metadata.

- **Payload:** None.
- **Response:** Dispatches outbound `systemInfo` message.

### 6. `openUrl`

Opens an external URL or system URI in the default handler. Accepts absolute `http://`, `https://`, or `ms-settings:` URIs (such as `ms-settings:taskbar`).

- **Payload:**

```json
{
  "type": "openUrl",
  "payload": {
    "url": "https://github.com/Nicconike/LocalTelemetry/releases"
  }
}
```

### 7. `openFolder`

Opens a verified application directory in Windows File Explorer.

- **Payload:**

```json
{
  "type": "openFolder",
  "payload": {
    "target": "app" // "app" | "data" | "logs"
  }
}
```

| Target | Standard Mode Directory | Portable Mode Directory |
| :--- | :--- | :--- |
| `"app"` | `C:\Program Files\LocalTelemetry` | Application executable folder |
| `"data"` | `%LOCALAPPDATA%\LocalTelemetry` | Application executable folder |
| `"logs"` | `%LOCALAPPDATA%\LocalTelemetry\logs` | `logs\` folder in app directory |

### 8. `getTrafficHistoryAll`

Requests complete historical traffic records and live daily usage totals.

- **Payload:** None.
- **Response:** Dispatches outbound `trafficHistoryAll` message.

### 9. `importDat`

Imports bandwidth backup files. Supports native JSON Lines (`.jsonl`) backup records or legacy plaintext `.dat` lines (`YYYY/MM/DD UpKB/DownloadKB`). If the content starts with `{`, `JsonlTrafficImporter` processes the payload; otherwise `DatImporter` processes it.

- **Payload:**

```json
{
  "type": "importDat",
  "payload": {
    "content": "raw_jsonl_or_dat_string"
  }
}
```

- **Response:** Dispatches outbound `importDatResult` message.

### 10. `importWindowsUsage`

Extracts historical bandwidth records from the Windows System Resource Usage Monitor (`SRUDB.dat`) database via ESE engine interop (`WindowsNetworkUsageProvider.ImportFromEseAsync()`).

- **Payload:**

```json
{
  "type": "importWindowsUsage",
  "payload": {
    "startDate": "2026-01-01",
    "endDate": "2026-10-03"
  }
}
```

- **Response:** Dispatches outbound `windowsUsageImportResult` message.

### 11. `checkForUpdates`

Triggers an update check against the GitHub Releases API.

- **Payload:**

```json
{
  "type": "checkForUpdates",
  "payload": {
    "force": true // true = manual check; false = check interval timer
  }
}
```

- **Response:** Dispatches outbound `updateCheckResult` message.

### 12. `exportDatabase`

Prompts the user with a Windows Save File Dialog to export all network usage history to a standalone `.jsonl` file.

- **Payload:**

```json
{
  "type": "exportDatabase",
  "payload": {
    "content": "raw_jsonl_records_string",
    "defaultFileName": "internet_usage_backup.jsonl"
  }
}
```

### 13. `log`

Forwards frontend diagnostic events and caught exceptions to the C# application logger (`Log.Error` or `Log.Debug`).

- **Payload:**

```json
{
  "type": "log",
  "payload": {
    "level": "error",
    "message": "Detailed error context string"
  }
}
```

### 14. `getTelemetrySnapshot`
Requests the latest `TelemetrySnapshot` and `TelemetryProbeSnapshot` for the Live Dashboard.

### 15. `getDiscoveredGames`
Scans installed game libraries and optional `customGameFolders` (`{ customGameFolders?: string[] }`).

### 16. `getRunningProcesses`
Returns currently running windowed processes for Gaming OSD target selection.

### 17. `browseOsdExe`
Opens a native file picker to add an executable to the Gaming OSD include or exclude list (`{ target: 'include' | 'exclude' }`).

- **Response:** Dispatches outbound `browsedOsdExe` message.

### 18. `browseOsdGameFolder`
Opens a native folder picker to add a custom game library folder.

- **Response:** Dispatches outbound `browsedOsdGameFolder` message.

### 19. `copyDiagnosticReport`
Generates a sanitized Markdown report via `SanitizedReportExporter` and copies it to the Windows clipboard.

- **Response:** Dispatches outbound `diagnosticReportResult` message.

### 20. `getTaskbarItems`
Queries Windows taskbar visibility and button-combining states via `TaskbarItemsService`.

- **Payload:** None.
- **Response:** Dispatches outbound `taskbarItems` message.

### 21. `setTaskbarItem`
Updates a Windows taskbar shell setting from the Free Taskbar Space modal.

- **Payload:** `{ item: 'widgets' | 'taskView' | 'searchMode' | 'combineButtons', value: boolean | number }`
- **Response:** Dispatches updated outbound `taskbarItems` message.

### 22. `checkTaskbarSpace`
Re-evaluates available taskbar space and broadcasts updated `settings` and `taskbarItems` messages.

- **Payload:** None.

### 23. `getInstalledFonts`
Lists installed system font family names for the Gaming OSD typography selector.

- **Payload:** None.
- **Response:** Dispatches outbound `installedFonts` message.

### 24. `browseOsdFont`
Opens a native file picker for `.ttf` / `.otf` fonts, copies the selected font into `AppSettings.FontsDir` (`fonts/`), and emits the imported font metadata.

- **Payload:** None.
- **Response:** Dispatches outbound `osdFontImported` message.

### 25. `applyOsdPreset`
Applies a built-in or user-saved Gaming OSD preset (`{ preset, savedPresets? }`) without mutating saved configuration on disk.

- **Response:** Dispatches outbound `osdPresetApplied` message.

### 26. `downloadAndInstallUpdate`
Downloads the release installer or portable ZIP (`{ installerUrl?, portableZipUrl?, checksumsUrl? }`), verifies SHA-256 against `checksums.txt`, launches the updater (`/AUTOUPDATE` or `apply_portable_update.ps1`), and shuts down the app.

- **Response:** Emits outbound `updateDownloadProgress` events.

### 27. `cancelUpdateDownload`
Cancels an active in-app update download.

- **Payload:** None.
- **Response:** Emits `updateDownloadProgress` with `state: "cancelled"`.

---

## :log-out: Outbound WebMessage Catalog (C# Host -> Frontend)

The C# controller emits 23 outbound event types.

### 1. `settings`

Supplies the current application settings DTO to hydrate the Svelte store.

- **Type:** `"settings"`
- **Payload:** `SettingsDto`

```typescript
interface SettingsDto {
    runAtStartup: boolean;
    showSystemTrayIcon: boolean;
    enableFileLogging: boolean;
    systemLogLevel: 'Off' | 'Error' | 'Warning' | 'Info' | 'Debug';
    monitoring: MonitoringDto;
    overlay: OverlayDto;
    alerts: AlertsDto;
    netUsage: NetUsageDto;
    updates: UpdateConfigDto;
    gamingOsd?: Record<string, unknown>;
    windowTheme: string;
}

interface MonitoringDto {
    intervalMs: number;
    useFahrenheit: boolean;
    useNetBits: boolean;
    preferredNic: string;
    hasBattery: boolean;
    trackCpu: boolean;
    trackGpu: boolean;
    trackRam: boolean;
    trackNet: boolean;
    trackDisk: boolean;
    trackBattery: boolean;
    cpuFreqMode: 'average' | 'max';
    cpuUsageMode: 'overall' | 'max';
    gpuUsageSource: 'driver' | 'wddm';
    logCpuMode: number;
    logGpuMode: number;
    logRamMode: number;
    logNetMode: number;
    logDiskMode: number;
    logBatteryMode: number;
}

interface OverlayDto {
    visible: boolean;
    displayMode: 'primary' | 'all' | 'secondary' | 'custom';
    enabledDisplays: string[];
    detectedDisplays?: DetectedDisplayDto[];
    doubleClickAction: 'settings' | 'taskmanager' | 'none';
    position: 'left' | 'right';
    taskbarAlignment?: 'left' | 'center'; // Dynamically detected Windows 11 alignment
    taskbarSpaceConstrained?: boolean; // True when available taskbar slot is narrower than overlay
    availableSlotWidth?: number; // Measured pixel width of available taskbar slot
    offsetX: number;
    opacity: number;
    scale: number;
    fontSize: number;
    fontBold: boolean;
    labelColor: string;
    metricColors: Record<string, string>;
    groupColors: Record<string, string>;
    followWindowsTheme: boolean;
    layoutPreset: 'default' | 'gaming' | 'compact' | 'micro' | 'thermals' | 'workstation' | 'network' | 'full' | 'custom';
    columns: string[][];
}

interface DetectedDisplayDto {
    id: string;
    name: string;
    isPrimary: boolean;
    hasTaskbar: boolean;
}

interface AlertsDto {
    enabled: boolean;
    alertCpuTemp: boolean;
    cpuTempMaxC: number;
    alertCpuUsage: boolean;
    cpuUsageMaxPct: number;
    alertCpuFreq: boolean;
    cpuFreqMinMhz: number;
    alertCpuPower: boolean;
    cpuPowerMaxW: number;
    alertGpuTemp: boolean;
    gpuTempMaxC: number;
    alertGpuUsage: boolean;
    gpuUsageMaxPct: number;
    alertGpuVram: boolean;
    gpuVramMaxMb: number;
    alertGpuFreq: boolean;
    gpuFreqMinMhz: number;
    alertGpuPower: boolean;
    gpuPowerMaxW: number;
    alertRamUsage: boolean;
    ramUsageMaxPct: number;
    alertBatteryLow: boolean;
    batteryLowPct: number;
    alertGpuAwakeOnBattery: boolean;
    alertNetDaily: boolean;
    netDailyMaxGb: number;
    alertNetMonthly: boolean;
    netMonthlyMaxGb: number;
    showToastNotif: boolean;
    flashOverlay: boolean;
    sustainedSecs: number; // default: 3
    cooldownSecs: number; // default: 60
    fireOncePerSession: boolean;
}

interface NetUsageDto {
    enabled: boolean;
}

interface UpdateConfigDto {
    checkFrequency: 'manual' | 'weekly' | 'monthly';
    includePrereleases: boolean; // default: false (stable) / true (beta)
    lastCheckUtc: string;
}
```

### 2. `saved`

Confirms persistence status of settings modifications.

- **Type:** `"saved"`
- **Payload:** `{ error?: string }`

### 3. `nics`

Supplies active physical network adapters.

- **Type:** `"nics"`
- **Payload:** `string[]` (e.g. `["Ethernet (Intel(R) Ethernet Controller I225-V)"]`)

### 4. `systemInfo`

Supplies comprehensive hardware discovery specifications.

- **Type:** `"systemInfo"`
- **Payload Schema:**

```json
{
  "version": "1.3.0",
  "buildDate": "03-10-2026, 04:30 PM",
  "deploymentMode": "Standard",
  "targetRuntime": ".NET 11.0.0",
  "deviceName": "DESKTOP-RIG",
  "os": "Windows 11 Pro 23H2 (Build 22631.4169)",
  "cpu": "Intel(R) Core(TM) i9-14900K",
  "cpuVendor": "Intel",
  "cpuCores": 24,
  "cpuThreads": 32,
  "cpuBaseSpeedMhz": 3200,
  "cpuMaxSpeedMhz": 6000,
  "cpuSocket": "Socket LGA1700",
  "cpuTdpWatts": 125,
  "gpus": [
    {
      "name": "NVIDIA GeForce RTX 4090",
      "vendor": "NVIDIA",
      "dedicated": true,
      "vramGb": "24.0",
      "driver": "560.94",
      "tdpW": "450 W"
    }
  ],
  "installedRamGb": 64.0,
  "ramGb": "63.8",
  "ramMfr": "Corsair",
  "ramSpeed": "4800 MT/s (rated 6000 MT/s)",
  "ramSlots": 4,
  "ramModules": [
    {
      "name": "Module 1",
      "capacity": "32 GB",
      "speed": "4800 MT/s (rated 6000 MT/s)",
      "configuredSpeed": 4800,
      "ratedSpeed": 6000,
      "mfr": "Corsair"
    }
  ],
  "disks": [
    {
      "model": "Samsung SSD 990 PRO 2TB",
      "vendor": "Samsung",
      "busType": "NVMe",
      "mediaType": "SSD",
      "displayType": "NVMe",
      "formattedSize": "1.86 TB",
      "sizeGb": "1907.7",
      "diskIndex": 0,
      "boot": true
    }
  ],
  "motherboardMfr": "ASUSTeK COMPUTER INC.",
  "motherboardModel": "ROG MAXIMUS Z790 HERO",
  "motherboardVersion": "Rev 1.xx",
  "bios": "2402",
  "biosUefi": true,
  "systemType": "Desktop",
  "batteryMfr": "SMP",
  "batteryDeviceName": "L20M4PC0",
  "batteryDesignCapacity": "50000 mWh",
  "batteryFullChargedCapacity": "47250 mWh",
  "batteryHealthPct": 94.5,
  "batteryWearLevelPct": 5.5,
  "batteryCycleCount": 142,
  "psu": "Corsair RM1000x",
  "psuCapacity": "1000 W",
  "exeDir": "C:\\Program Files\\LocalTelemetry",
  "dataDir": "C:\\Users\\User\\AppData\\Local\\LocalTelemetry",
  "logsDir": "C:\\Users\\User\\AppData\\Local\\LocalTelemetry\\logs",
  "isStandardMode": true
}
```

### 5. `trafficHistoryAll`

Full database of historical daily records and today's total transferred bandwidth.

- **Type:** `"trafficHistoryAll"`
- **Payload Schema:**

```json
{
  "records": [
    {
      "date": "03-10-2026",
      "downBytes": 4294967296,
      "upBytes": 1073741824,
      "interfaceName": "Ethernet",
      "source": "Session"
    }
  ],
  "todayDown": 4294967296,
  "todayUp": 1073741824
}
```

### 6. `trafficToday`

Dispatched every 5 seconds with live bandwidth increments.

- **Type:** `"trafficToday"`
- **Payload:** `{ "downBytes": 4294967296, "upBytes": 1073741824 }`

### 7. `trafficMonths`

- **Type:** `"trafficMonths"`
- **Payload:** `string[]` (e.g. `["2026-10", "2026-09", "2026-08"]`)

### 8. `importDatResult`

- **Type:** `"importDatResult"`
- **Payload:** `{ "daysImported": 142, "error": null }`

### 9. `windowsUsageImportResult`

Dispatched upon completion of historical Windows SRUM usage extraction.

- **Type:** `"windowsUsageImportResult"`
- **Payload Schema:**

```json
{
  "success": true,
  "daysImported": 180,
  "downBytes": 536870912000,
  "upBytes": 107374182400,
  "message": ""
}
```

### 10. `updateCheckResult`

Dispatched upon completion of an update check.

- **Type:** `"updateCheckResult"`
- **Payload Schema:**

```json
{
  "isUpdateAvailable": true,
  "isPrerelease": false,
  "currentVersion": "1.2.0",
  "latestVersion": "1.3.0",
  "releaseUrl": "https://github.com/Nicconike/LocalTelemetry/releases/tag/v1.3.0",
  "releaseNotes": "Official release notes markdown...",
  "publishedAt": "2026-10-31T12:00:00Z",
  "errorMessage": null,
  "installerUrl": "https://github.com/Nicconike/LocalTelemetry/releases/download/v1.3.0/LocalTelemetrySetup.exe",
  "installerSize": 5242880,
  "portableZipUrl": "https://github.com/Nicconike/LocalTelemetry/releases/download/v1.3.0/LocalTelemetry-win-x64.zip",
  "portableZipSize": 4718592,
  "checksumsUrl": "https://github.com/Nicconike/LocalTelemetry/releases/download/v1.3.0/checksums.txt"
}
```

### 11. `taskbarSlotChanged`

Dispatched when the taskbar space constraint state or available slot width changes in real time.

- **Type:** `"taskbarSlotChanged"`
- **Payload Schema:**

```json
{
  "taskbarSpaceConstrained": true,
  "availableSlotWidth": 320
}
```

### 12. `exportDatabaseResult`

Dispatched upon completion, cancellation, or failure of a database export operation.

- **Type:** `"exportDatabaseResult"`
- **Payload Schema:**

```json
{
  "success": true,
  "filePath": "C:\\Users\\User\\Downloads\\internet_usage_2026-11-14.jsonl",
  "fileName": "internet_usage_2026-11-14.jsonl"
}
```

When cancelled by the user:

```json
{
  "cancelled": true
}
```

When the export encounters a file system error:

```json
{
  "success": false,
  "error": "Access to the path is denied."
}
```

### 13. `telemetrySnapshot`

Pushes the latest hardware snapshot and compatibility probes for the Live Dashboard.

- **Type:** `"telemetrySnapshot"`
- **Payload:** `{ snapshot: TelemetrySnapshot, probes: TelemetryProbeSnapshot }`

### 14. `discoveredGames`

Returns auto-detected installed games from Steam, Epic, Xbox, GOG, and custom folders.

- **Type:** `"discoveredGames"`

### 15. `runningProcesses`

Returns active windowed processes (`processName`, `title`) for Gaming OSD target selection.

- **Type:** `"runningProcesses"`

### 16. `browsedOsdExe`

Returns `{ processName, target }` after selecting an executable in the file picker.

- **Type:** `"browsedOsdExe"`

### 17. `browsedOsdGameFolder`

Returns `{ folderPath }` after selecting a custom game folder.

- **Type:** `"browsedOsdGameFolder"`

### 18. `diagnosticReportResult`

Confirms clipboard copy success or error for `copyDiagnosticReport`.

- **Type:** `"diagnosticReportResult"`

### 19. `taskbarItems`

Returns current Windows taskbar shell states (`widgets`, `taskView`, `searchMode`, `combineButtons`, `availableSlotWidth`, `taskbarSpaceConstrained`) for the Free Taskbar Space modal.

- **Type:** `"taskbarItems"`

### 20. `installedFonts`

Returns sorted system font family names for Gaming OSD font selection.

- **Type:** `"installedFonts"`

### 21. `osdFontImported`

Returns `{ fontFamily, customFontPath, fontDataBase64 }` after importing a custom `.ttf` or `.otf` font file.

- **Type:** `"osdFontImported"`

### 22. `osdPresetApplied`

Returns the resolved `GamingOsdDto` after applying a built-in or saved preset via `applyOsdPreset`.

- **Type:** `"osdPresetApplied"`

### 23. `updateDownloadProgress`

Reports in-app update download, checksum verification, and launch progress (`{ state, bytesDownloaded, totalBytes, percent, errorMessage }`).

- **Type:** `"updateDownloadProgress"`

---

## :bell: Standalone Notifier Named Pipe Protocol

The alert engine dispatches toast alert packets to `LocalTelemetry.Notifier.exe` across a local Named Pipe.

### Pipe Endpoint Specification

- **Pipe Name:** `LocalTelemetryNotifier` (path: `\\.\pipe\LocalTelemetryNotifier`)
- **Host / Server:** `LocalTelemetry.Notifier.exe` (`NamedPipeServerStream`)
- **Client:** `LocalTelemetry.App.Services.NotificationClient` (`NamedPipeClientStream`)
- **Connection Configuration:** Timeout of 5000 ms, maximum 3 retries, synchronized via `SemaphoreSlim(1, 1)`
- **Transmission Mode:** UTF-8 JSON Lines terminated with a newline (`\n`)

### IPC Message Contract (`NotificationMessage`)

```csharp
private sealed record NotificationMessage
{
    public string Action { get; set; } = string.Empty;
    public string? Title { get; set; }
    public string? Body { get; set; }
    public string? Tag { get; set; }
}
```

### 1. Show Toast Alert Command

Dispatched when a sensor threshold is exceeded and notifications are enabled:

```json
{
  "Action": "ShowToast",
  "Title": "CPU Temperature Critical",
  "Body": "CPU reached 92°C (Threshold: 90°C)",
  "Tag": "cpu_temp"
}
```

### 2. Shutdown Command

Dispatched during application shutdown or when toast notifications are disabled:

```json
{
  "Action": "Shutdown"
}
```

### Window Styling Guard

The toast window in `ToastForm.cs` sets Win32 extended window styles:

- `WS_EX_TOPMOST` (`0x00000008`): Ensures toast visibility above full-screen windows.
- `WS_EX_TOOLWINDOW` (`0x00000080`): Prevents taskbar buttons and Alt+Tab inclusion.
- `WS_EX_NOACTIVATE` (`0x08000000`): Prevents keyboard focus transfer or full-screen game minimization.

---

## :memory-stick: Shared Memory IPC Channels

### 1. Live Dashboard Channel (`LiveTelemetryIpc`)
- **Memory-Mapped File:** `Local\LocalTelemetry_LiveTelemetry` (128 KB capacity)
- **Mutex:** `Local\LocalTelemetry_LiveTelemetry_Mutex`
- **Payload:** 4-byte length prefix + camelCase JSON (`{ "snapshot": TelemetrySnapshot, "probes": TelemetryProbeSnapshot }`)

### 2. Gaming OSD Frame Buffer (`OsdSharedMemoryPublisher`)
- **Memory-Mapped File:** `Local\LocalTelemetry_OsdSharedMem`
- **Header (24 bytes):** `Sequence`, `Visible` (bit 0: visible, bit 1: hide from screenshots), `Width`, `Height`, `PosX`, `PosY`
- **Pixel Buffer:** `Format32bppPArgb` bitmap bytes read by `LocalTelemetry.OsdHook.dll` (`SharedMemReader`)

### 3. RTSS Shared Memory (`RtssSharedMemoryWriter`)
- **Memory-Mapped File:** `RTSSSharedMemoryV2`
- **Owner ID:** `"LocalTelemetry"` (publishes formatted OSD text when RivaTuner Statistics Server is active)
