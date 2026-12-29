# :file-cog: Configuration Settings Schema

This document specifies the complete configuration schema for LocalTelemetry's settings file (`settings.json`).

---

## :folder: Storage Locations & File Modes

- **Standard Mode (Installed):** `%LOCALAPPDATA%\LocalTelemetry\settings.json`
- **Portable Mode (Zero-Install):** `<AppDirectory>\settings.json`

The mode is determined at launch by checking for the `app.mode` marker file in the application directory.

---

## :file-code: Complete Default Configuration Example

```json
{
  "runAtStartup": false,
  "startMinimized": false,
  "minimizeToTrayOnClose": false,
  "showSystemTrayIcon": true,
  "enableFileLogging": true,
  "systemLogLevel": "Info",
  "windowTheme": "default",
  "monitoring": {
    "pollIntervalMs": 1000,
    "enableCpu": true,
    "enableGpu": true,
    "enableRam": true,
    "enableNet": true,
    "enableDisk": true,
    "enableBattery": true,
    "cpuFreqMode": "average",
    "cpuUsageMode": "overall",
    "useFahrenheit": false,
    "useNetBits": false,
    "preferredNic": "auto",
    "gpuUsageSource": "driver",
    "logCpuMode": 1,
    "logGpuMode": 1,
    "logRamMode": 1,
    "logNetMode": 1,
    "logDiskMode": 1,
    "logBatteryMode": 1
  },
  "overlay": {
    "visible": false,
    "displayMode": "primary",
    "enabledDisplays": [
      "primary"
    ],
    "placement": "left",
    "placementOffset": 0,
    "doubleClickAction": "settings",
    "opacity": 100,
    "scalePct": 100,
    "fontSizePx": 14.0,
    "fontBold": false,
    "labelColor": "#FFFFFF",
    "valueColor": "#FFFFFF",
    "bgColor": "#1c1b19",
    "metricColors": {
      "cpu_pct": "#00E5FF",
      "cpu_temp": "#00E5FF",
      "cpu_freq": "#00E5FF",
      "cpu_power": "#00E5FF",
      "ram_pct": "#A78BFA",
      "ram_used": "#A78BFA",
      "gpu_pct": "#88CCFF",
      "gpu_temp": "#88CCFF",
      "gpu_vram": "#88CCFF",
      "gpu_freq": "#88CCFF",
      "gpu_power": "#88CCFF",
      "net_down": "#38BDF8",
      "net_up": "#4ADE80",
      "net_total": "#FBBF24",
      "battery_pct": "#80E080",
      "battery_rate": "#80E080"
    },
    "groupColors": {},
    "followWindowsTheme": true,
    "userCustomizedMetricColors": [],
    "userCustomizedGroupColors": [],
    "layoutPreset": "default",
    "columns": [
      [
        "cpu_pct",
        "gpu_pct"
      ],
      [
        "cpu_temp",
        "gpu_temp"
      ],
      [
        "ram_pct",
        "ram_used"
      ],
      [
        "gpu_vram",
        "net_total"
      ],
      [
        "net_down",
        "net_up"
      ]
    ]
  },
  "alerts": {
    "enabled": false,
    "alertCpuTemp": false,
    "alertGpuTemp": false,
    "alertDiskTemp": false,
    "alertCpuUsage": false,
    "alertRamUsage": false,
    "alertGpuUsage": false,
    "alertGpuVram": false,
    "alertBatteryLow": false,
    "alertCpuFreq": false,
    "alertCpuPower": false,
    "alertGpuFreq": false,
    "alertGpuPower": false,
    "alertGpuAwakeOnBattery": false,
    "alertNetDaily": false,
    "alertNetMonthly": false,
    "cpuTempMaxC": 90.0,
    "gpuTempMaxC": 85.0,
    "diskTempMaxC": 70.0,
    "cpuUsageMaxPct": 95.0,
    "ramUsageMaxPct": 90.0,
    "gpuUsageMaxPct": 95.0,
    "gpuVramMaxMb": 6000.0,
    "batteryLowPct": 20.0,
    "cpuFreqMinMhz": 800.0,
    "cpuPowerMaxW": 65.0,
    "gpuFreqMinMhz": 300.0,
    "gpuPowerMaxW": 150.0,
    "netDailyMaxGb": 50.0,
    "netMonthlyMaxGb": 1000.0,
    "showToastNotif": true,
    "flashOverlay": true,
    "sustainedSecs": 3,
    "cooldownSecs": 60,
    "fireOncePerSession": false
  },
  "netUsage": {
    "enabled": true
  },
  "updates": {
    "checkFrequency": "manual",
    "includePrereleases": false,
    "userExplicitlySetIncludePrereleases": false,
    "lastCheckUtc": "0001-01-01T00:00:00Z"
  },
  "gamingOsd": {
    "enabled": false,
    "autoShowInGames": true,
    "previewOnDesktop": false,
    "preset": "compact",
    "refreshIntervalMs": 1000,
    "corner": "top-left",
    "layout": "vertical",
    "toggleHotkey": "Ctrl+Shift+O",
    "cyclePresetHotkey": "Ctrl+Shift+P",
    "resetStatsHotkey": "Ctrl+Shift+R",
    "toggleBenchmarkHotkey": "Ctrl+Shift+B",
    "enableExclusiveFullscreenHook": false,
    "hideFromScreenshots": false
  }
}
```

---

## :list-checks: Configuration Key Specifications

### Root Application Properties

| Property | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `runAtStartup` | `boolean` | `false` | Registers the elevated `LocalTelemetry Startup` scheduled task. |
| `startMinimized` | `boolean` | `false` | Launches straight into the taskbar overlay and tray without opening settings. |
| `minimizeToTrayOnClose` | `boolean` | `false` | Minimizes settings to the system tray when closing the window. |
| `showSystemTrayIcon` | `boolean` | `true` | Controls system tray notification icon visibility. |
| `enableFileLogging` | `boolean` | `true` | Enables daily metric file logging (`logs/lt_DD-MM-YYYY.log`). System diagnostics remain enabled always. |
| `systemLogLevel` | `string` | `"Info"` | Threshold severity for system diagnostics (`"Off"`, `"Error"`, `"Warning"`, `"Info"`, `"Debug"`). |
| `windowTheme` | `string` | `"default"` | Sets settings UI window theme (`"default"`, `"default-light"`, `"midnight"`, `"midnight-light"`, `"emerald"`, `"emerald-light"`, `"amethyst"`, `"amethyst-light"`, `"rose"`, `"rose-light"`, `"amber"`, `"amber-light"`, `"oled"`, `"oled-light"`, `"nord"`, `"nord-light"`, `"cyberpunk"`, `"cyberpunk-light"`). |

---

### `monitoring` (Hardware Polling Configuration)

| Property | Type | Valid Range / Values | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| `pollIntervalMs` | `integer` | `1000` to `10000` | `1000` | Polling loop refresh timer in milliseconds. |
| `enableCpu` | `boolean` | `true`, `false` | `true` | Enables CPU telemetry polling. |
| `enableGpu` | `boolean` | `true`, `false` | `true` | Enables GPU telemetry polling. |
| `enableRam` | `boolean` | `true`, `false` | `true` | Enables RAM telemetry polling. |
| `enableNet` | `boolean` | `true`, `false` | `true` | Enables Network throughput polling. |
| `enableDisk` | `boolean` | `true`, `false` | `true` | Enables Storage disk throughput polling. |
| `enableBattery` | `boolean` | `true`, `false` | `true` | Enables Laptop battery telemetry polling. |
| `cpuFreqMode` | `string` | `"average"`, `"max"` | `"average"` | Effective frequency across all cores vs peak boosted core. |
| `cpuUsageMode` | `string` | `"overall"`, `"max"` | `"overall"` | System-wide utilization vs highest single thread load. |
| `useFahrenheit` | `boolean` | `true`, `false` | `false` | Displays temperatures in Fahrenheit instead of Celsius. |
| `useNetBits` | `boolean` | `true`, `false` | `false` | Displays network rates in bits/s instead of bytes/s. |
| `preferredNic` | `string` | `"auto"` or NIC name | `"auto"` | Selected network adapter for telemetry. |
| `gpuUsageSource` | `string` | `"driver"`, `"wddm"` | `"driver"` | NVML/ADL driver engine time vs Windows WDDM statistics. |
| `logCpuMode` | `integer` | `0` (Off), `1` (Errors), `2` (Full) | `1` | CPU sensor logging verbosity. |
| `logGpuMode` | `integer` | `0` (Off), `1` (Errors), `2` (Full) | `1` | GPU sensor logging verbosity. |
| `logRamMode` | `integer` | `0` (Off), `1` (Errors), `2` (Full) | `1` | RAM sensor logging verbosity. |
| `logNetMode` | `integer` | `0` (Off), `1` (Errors), `2` (Full) | `1` | Network sensor logging verbosity. |
| `logDiskMode` | `integer` | `0` (Off), `1` (Errors), `2` (Full) | `1` | Storage disk sensor logging verbosity. |
| `logBatteryMode` | `integer` | `0` (Off), `1` (Errors), `2` (Full) | `1` | Battery sensor logging verbosity. |

---

### `overlay` (Taskbar Overlay Appearance & Geometry)

| Property | Type | Valid Range / Values | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| `visible` | `boolean` | `true`, `false` | `false` | Controls taskbar overlay visibility. |
| `placement` | `string` | `"left"`, `"center"`, `"right"` | `"left"` | Taskbar anchor placement (`"left"` positions beside apps on left-aligned taskbars or next to widgets on centered taskbars). |
| `placementOffset` | `integer` | `0` to `200` | `0` | Horizontal pixel offset from anchor. |
| `doubleClickAction` | `string` | `"none"`, `"taskmanager"`, `"settings"` | `"settings"` | Overlay double-click trigger action. |
| `opacity` | `integer` | `0` to `100` (UI: `20` to `100`) | `100` | Layered window opacity percentage. |
| `scalePct` | `integer` | `75` to `200` (UI: `80` to `200`) | `100` | Geometry scaling percentage (`75%` available via Free Taskbar Space). |
| `fontSizePx` | `float` | `8.0` to `24.0` | `14.0` | Overlay typography size in pixels. |
| `fontBold` | `boolean` | `true`, `false` | `false` | Bold font weighting toggle. |
| `labelColor` | `string` | Hex string e.g. `"#FFFFFF"` | `"#FFFFFF"` | Base label text color. |
| `valueColor` | `string` | Hex string e.g. `"#FFFFFF"` | `"#FFFFFF"` | Default value text color. |
| `bgColor` | `string` | Hex string e.g. `"#1c1b19"` | `"#1c1b19"` | Layered background transparency color key. |
| `metricColors` | `object` | Key-value hex mapping | Brand defaults | Individual color overrides for each metric. |
| `groupColors` | `object` | Key-value hex mapping | Brand defaults (`BuildDefaultGroupColors`) | Group color overrides for entire component categories (`cpu`, `gpu`, `ram`, `network`, `battery`, `disk`). |
| `followWindowsTheme` | `boolean` | `true`, `false` | `true` | Dynamically adapts color key and luminosity to Windows theme. |
| `userCustomizedMetricColors` | `array` | Metric ID strings | `[]` | Metric IDs manually recolored by the user; preserved during vendor color updates. |
| `userCustomizedGroupColors` | `array` | Group key strings | `[]` | Group keys manually recolored by the user. |
| `layoutPreset` | `string` | `"default"`, `"gaming"`, `"compact"`, `"micro"`, `"thermals"`, `"cooling"`, `"laptop"`, `"storage"`, `"workstation"`, `"network"`, `"full"`, `"custom"` | `"default"` | Active overlay arrangement preset. |
| `columns` | `array` | 2D array of Metric ID strings (`string[][]`) | 5 default column pairs | Column list where each column contains 1 or 2 metric IDs (top and optional bottom row). |
| `displayMode` | `string` | `"primary"`, `"all"`, `"secondary"`, `"custom"` | `"primary"` | Target display mode for overlay instances. |
| `enabledDisplays` | `array` | Display ID strings | `["primary"]` | Enabled display identifiers when `displayMode` is `"custom"`. |

> [!NOTE] Runtime DTO Augmentation
> The settings serialization pipeline (`SettingsDtoMapping.ToDto`) augments the client DTO with runtime taskbar properties:
>
> - `taskbarSpaceConstrained`: `boolean` (`true` when the available taskbar slot is narrower than the overlay width).
> - `availableSlotWidth`: `integer` (measured width of the available taskbar slot in pixels).
> - `detectedDisplays`: `array` of `DetectedDisplayDto` (`id`, `name`, `isPrimary`, `hasTaskbar`) for display selection.

---

### `alerts` (Threshold Warnings & Actions)

| Property | Type | Valid Range | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| `enabled` | `boolean` | `true`, `false` | `false` | Master toggle for all threshold alerts. |
| `alertCpuUsage` | `boolean` | `true`, `false` | `false` | High CPU usage alert toggle. |
| `cpuUsageMaxPct` | `float` | `10.0` to `100.0` | `95.0` | CPU usage threshold in %. |
| `alertCpuTemp` | `boolean` | `true`, `false` | `false` | High CPU temperature alert toggle. |
| `cpuTempMaxC` | `float` | `40.0` to `115.0` | `90.0` | CPU temperature threshold in °C. |
| `alertCpuFreq` | `boolean` | `true`, `false` | `false` | Low CPU frequency (throttling) alert toggle. |
| `cpuFreqMinMhz` | `float` | `200.0` to `5000.0` | `800.0` | CPU frequency low threshold in MHz. |
| `alertCpuPower` | `boolean` | `true`, `false` | `false` | High CPU package power alert toggle. |
| `cpuPowerMaxW` | `float` | `10.0` to `500.0` | `65.0` | CPU package power threshold in Watts. |
| `alertRamUsage` | `boolean` | `true`, `false` | `false` | High RAM usage alert toggle. |
| `ramUsageMaxPct` | `float` | `10.0` to `100.0` | `90.0` | RAM usage threshold in %. |
| `alertGpuUsage` | `boolean` | `true`, `false` | `false` | High GPU usage alert toggle. |
| `gpuUsageMaxPct` | `float` | `10.0` to `100.0` | `95.0` | GPU usage threshold in %. |
| `alertGpuVram` | `boolean` | `true`, `false` | `false` | High GPU VRAM usage alert toggle. |
| `gpuVramMaxMb` | `float` | `256.0` to `65536.0` | `6000.0` | GPU VRAM threshold in MB. |
| `alertGpuTemp` | `boolean` | `true`, `false` | `false` | High GPU temperature alert toggle. |
| `gpuTempMaxC` | `float` | `40.0` to `110.0` | `85.0` | GPU temperature threshold in °C. |
| `alertGpuFreq` | `boolean` | `true`, `false` | `false` | Low GPU frequency (throttling) alert toggle. |
| `gpuFreqMinMhz` | `float` | `100.0` to `3500.0` | `300.0` | GPU frequency low threshold in MHz. |
| `alertGpuPower` | `boolean` | `true`, `false` | `false` | High GPU power alert toggle. |
| `gpuPowerMaxW` | `float` | `20.0` to `700.0` | `150.0` | GPU power threshold in Watts. |
| `alertDiskTemp` | `boolean` | `true`, `false` | `false` | High disk temperature alert toggle. |
| `diskTempMaxC` | `float` | `45.0` to `90.0` | `70.0` | Disk temperature threshold in °C. |
| `alertBatteryLow` | `boolean` | `true`, `false` | `false` | Low battery charge alert toggle. |
| `batteryLowPct` | `float` | `5.0` to `50.0` | `20.0` | Low battery threshold in %. |
| `alertGpuAwakeOnBattery` | `boolean` | `true`, `false` | `false` | Alerts when a discrete GPU stays active on battery power. |
| `alertNetDaily` | `boolean` | `true`, `false` | `false` | Daily network bandwidth quota alert toggle. |
| `netDailyMaxGb` | `float` | `1.0` to `1000.0` | `50.0` | Daily data transfer limit in GB. |
| `alertNetMonthly` | `boolean` | `true`, `false` | `false` | Monthly network bandwidth quota alert toggle. |
| `netMonthlyMaxGb` | `float` | `10.0` to `10000.0` | `1000.0` | Monthly data transfer limit in GB. |
| `showToastNotif` | `boolean` | `true`, `false` | `true` | Shows standalone desktop toast popups on alerts. |
| `flashOverlay` | `boolean` | `true`, `false` | `true` | Flashes the taskbar overlay visually on alerts. |
| `sustainedSecs` | `integer` | `1` to `10` | `3` | Continuous breach duration in seconds before triggering notifications. |
| `cooldownSecs` | `integer` | `5` to `120` | `60` | Minimum seconds between repeat notifications. |
| `fireOncePerSession` | `boolean` | `true`, `false` | `false` | Alerts trigger only once per application run when true. |

---

### `netUsage` (Network Usage Tracking Configuration)

| Property | Type | Valid Values | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| `enabled` | `boolean` | `true`, `false` | `true` | Enables daily and monthly network bandwidth logging to `internet_usage.jsonl`. |

---

### `updates` (GitHub Releases Client Configuration)

| Property | Type | Valid Values | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| `checkFrequency` | `string` | `"manual"`, `"weekly"`, `"monthly"` | `"manual"` | Interval for automated background update checks. |
| `includePrereleases` | `boolean` | `true`, `false` | `false` (stable) / `true` (beta) | Includes pre-release and beta builds when checking for updates. |
| `userExplicitlySetIncludePrereleases` | `boolean` | `true`, `false` | `false` | Indicates whether the user manually toggled pre-release updates in settings. |
| `lastCheckUtc` | `string` (ISO 8601) | Datetime string | MinValue | Timestamp of the last completed update check. |

---

### `gamingOsd` (Gaming OSD & FPS Overlay Configuration)

| Property | Type | Valid Range / Values | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| `enabled` | `boolean` | `true`, `false` | `false` | Master toggle for the Gaming OSD. |
| `autoShowInGames` | `boolean` | `true`, `false` | `true` | Automatically shows the OSD when a detected game is active. |
| `previewOnDesktop` | `boolean` | `true`, `false` | `false` | Keeps the OSD visible on the desktop for previewing. |
| `preset` | `string` | `"minimal"`, `"compact"`, `"esports"`, `"thermals"`, `"laptop"`, `"enthusiast"`, `"benchmark"`, `"custom"`, or a key from `savedPresets` | `"compact"` | Active Gaming OSD layout preset. |
| `refreshIntervalMs` | `integer` | `1000`, `2000`, `5000` | `1000` | OSD refresh interval in milliseconds. |
| `targetProcessName` | `string` | Process name or `""` | `""` | Fixed target process name, or empty for auto detection. |
| `autoDetectInstalledGames` | `boolean` | `true`, `false` | `true` | Scans installed Steam, Epic, Xbox, and GOG libraries. |
| `detectFullscreen3DApps` | `boolean` | `true`, `false` | `true` | Detects borderless or fullscreen 3D foreground applications. |
| `customGameFolders` | `array` | Folder paths | `[]` | Additional folders scanned for game executables. |
| `includedProcesses` | `array` | Executable names | `[]` | Processes forced to show the Gaming OSD. |
| `excludedProcesses` | `array` | Executable names | `[]` | Processes excluded from Gaming OSD attachment. |
| `corner` | `string` | `"top-left"`, `"top-center"`, `"top-right"`, `"bottom-left"`, `"bottom-center"`, `"bottom-right"` | `"top-left"` | Screen anchor corner. |
| `offsetX` / `offsetY` | `integer` | Pixel offsets | `0` | Horizontal and vertical pixel offsets from the anchor corner. |
| `layout` | `string` | `"vertical"`, `"horizontal"`, `"compact-grid"` | `"vertical"` | OSD metric arrangement style. |
| `scale` | `float` | `0.75` to `1.75` | `1.0` | OSD scale multiplier. |
| `paddingPx` / `cornerRadiusPx` | `integer` | Pixels | `0` / `8` | Inner padding and rounded corner radius in pixels. |
| `fontFamily` / `customFontPath` / `fontSizePt` | `string` / `float` | Font name / path / pt | `"Segoe UI"` / `""` / `11.0` | Typography family, optional imported `.ttf`/`.otf` font path, and point size. |
| `fontBold` / `textShadow` | `boolean` | `true`, `false` | `true` / `true` | Bold text and drop shadow toggles. |
| `backgroundColor` / `backgroundOpacity` / `borderOpacity` | `string` / `float` | Hex / `0.0` to `1.0` | `"#0E1117"` / `0.0` / `0.0` | Background color, fill opacity, and border opacity. |
| `labelColor` / `valueColor` / `groupColors` | `string` / `object` | Hex color / mapping | `"#FFFFFF"` / `"#E2E8F0"` / `{}` | Label, value, and per-group (`cpu`, `gpu`, `ram`, `network`, `battery`, `fps`, `frametime`) colors. |
| `toggleHotkey` / `cyclePresetHotkey` / `resetStatsHotkey` / `toggleBenchmarkHotkey` | `string` | Hotkey chord | `"Ctrl+Shift+O"` / `"P"` / `"R"` / `"B"` | Global hotkey bindings. |
| `useThresholdColors` | `boolean` | `true`, `false` | `true` | Colors FPS values using good, warning, and critical thresholds. |
| `fpsWarningThreshold` / `fpsCriticalThreshold` | `integer` | FPS | `40` / `30` | FPS warning and critical thresholds. |
| `thresholdGoodColor` / `thresholdWarningColor` / `thresholdCriticalColor` | `string` | Hex color | `"#4ADE80"` / `"#FACC15"` / `"#F87171"` | Threshold indicator colors. |
| `showFps` / `showOnePercentLow` / `showZeroPointOnePercentLow` | `boolean` | `true`, `false` | `true` / `false` / `false` | Current FPS and 1% / 0.1% low toggles. |
| `showMinFps` / `showAvgFps` / `showMaxFps` | `boolean` | `true`, `false` | `false` / `false` / `false` | Session minimum, average, and maximum FPS toggles. |
| `showPresentMode` / `showFrameTimeMs` / `showFrameTimeGraph` / `graphHeightPx` | `boolean` / `integer` | Toggles / px | `false` / `32` | Present mode, frame-time readout, and graph height. |
| `showGraphBackground` / `graphColor` / `graphBackgroundColor` | `boolean` / `string` | Toggle / Hex | `true` / `"#4ADE80"` / `"#000000"` | Frame-time sparkline fill toggle, line color, and background color. |
| `showGpuUsage` / `showGpuTemp` / `showGpuClock` / `showGpuMemClock` / `showGpuPower` / `showVram` / `showVramPct` / `showGpuFan` / `showGpuFanPct` | `boolean` | `true`, `false` | `true`, `true`, `false`, `false`, `true`, `false`, `false`, `false`, `false` | GPU sensor toggles. |
| `showCpuUsage` / `showCpuTemp` / `showCpuClock` / `showCpuPower` / `showCpuFan` | `boolean` | `true`, `false` | `true`, `true`, `false`, `true`, `false` | CPU sensor toggles. |
| `showRamUsed` / `showRamPct` / `showCommitUsed` / `showDiskIo` / `showDiskTemp` / `showNetDown` / `showNetUp` / `showBatteryPct` / `showBatteryPower` | `boolean` | `true`, `false` | `true`, `true`, `false`..`false` | RAM, commit charge, disk I/O & temp, network, and battery sensor toggles. |
| `showSystemClock` / `clockFormat` | `boolean` / `string` | `"system"`, `"24h"`, `"12h"` | `false` / `"system"` | In-OSD clock display and format. |
| `showTargetProcess` / `showInlineBars` / `showHardwareNames` / `showLimitIndicators` | `boolean` | `true`, `false` | `false` | Extra OSD layout and diagnostic indicators. |
| `enableExclusiveFullscreenHook` / `hideFromScreenshots` | `boolean` | `true`, `false` | `false` / `false` | Enables `LocalTelemetry.OsdHook.dll` injection and hides OSD from screenshots. |
| `savedPresets` / `perGamePresets` / `hotkeyCyclePresets` | `object` / `object` / `string[]` | Preset maps / keys | `{}` / `{}` / `[]` | User-saved custom OSD presets, per-game preset overrides, and hotkey cycle filter list. |

---

## :database-check: Schema Migration & Corruption Safeguards

1. **Schema Migration (`MigrateConfig`)**:
   When new versions add configuration keys, missing keys are dynamically populated with hardware-detected brand defaults and saved back to disk.
2. **Corrupted Configuration Fallback**:
   If `settings.json` fails JSON deserialization:
   - The file is backed up immediately to `settings.json.corrupt`.
   - An error is logged to `logs/lt_system.log`.
   - A fresh default configuration is generated and saved automatically.
