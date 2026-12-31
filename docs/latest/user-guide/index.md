# :book-open: Overview & Introduction

Welcome to the **LocalTelemetry User Guide**.

LocalTelemetry is a native hardware monitor for Windows 10 and 11. It reads hardware sensors and displays live system vitals directly on the Windows taskbar.

Instead of floating widgets or heavy overlays that obstruct games, LocalTelemetry docks directly into your taskbar. It operates as a lightweight background process. The embedded WebView2 engine loads only when you open the settings window.

To read the motivation and philosophy behind this project, see [**Why I Built LocalTelemetry**](/about/).

<video controls autoplay loop muted playsinline style="width: 100%; max-width: 732px; border-radius: 8px; margin: 16px 0;">
    <source src="/videos/LocalTelemetry.mp4" type="video/mp4" />
    <img src="/videos/LocalTelemetry.gif" alt="LocalTelemetry Application Walkthrough" />
</video>

## :zap: Core Capabilities

- :app-window: **Taskbar Overlay**: Displays live vitals directly on the Windows taskbar with high-DPI scaling and ClearType typography.
- :activity: **Live Dashboard**: Shows interactive CPU, GPU, RAM, storage, network, and battery cards with 40-point sparklines.
- :monitor-pc: **Gaming OSD**: Displays real-time FPS, 1% / 0.1% lows, frame-time graphs, and hardware stats in games.
- :cpu: **Kernel Sensor Polling**: Reads package wattage, clock speeds, and temperatures for Intel, AMD, and NVIDIA hardware.
- :calendar-days: **Network History**: Records daily bandwidth usage and imports past records from Windows System Resource Usage Monitor.
- :battery-plus: **Battery Telemetry**: Shows real-time battery percentage, charge rate in Watts, and battery health on portable devices.
- :bell-ring: **Safety Alerts**: Provides in-place taskbar flashing and desktop toast alerts without minimizing full-screen games.
- :palette: **Settings Dashboard**: Controls metric visibility, column layouts, custom colors, and warning limits.
- :shield-check: **Local-First & Private**: Stores all sensor data and traffic history locally without user accounts or tracking (optional GitHub update checks only; see the [Privacy Policy](https://github.com/Nicconike/LocalTelemetry/blob/master/.github/PRIVACY.md)).

## :book-open-text: User Guide Chapters

1. [**Installation & Requirements**](./installation.md)
   System specifications, installer options, and driver permissions.

2. [**Quickstart Guide**](./quickstart.md)
   First launch steps, enabling the overlay, and basic configuration.

3. [**Live Telemetry Dashboard**](./dashboard.md)
   Real-time hardware tiles, 40-point sparklines, GPU processes, and disk SMART details.

4. [**System Tray & Taskbar Overlay**](./tray-and-overlay.md)
   Tray controls, overlay positioning, mouse shortcuts, and multi-monitor setup.

5. [**Gaming OSD & FPS Overlay**](./gaming-osd.md)
   In-game FPS, frame-time graphs, presets, hotkeys, and game detection.

6. [**Telemetry Metrics & Sensors**](./metrics-and-sensors.md)
   Detailed list of supported hardware sensors, units, and calculation modes.

7. [**Threshold Alerts & Toast Notifications**](./alerts-and-notifications.md)
   Warning thresholds, taskbar flashing, and non-intrusive desktop toasts.

8. [**Settings & Customization**](./customization.md)
   Walkthrough of settings tabs, layout builder, and visual themes.

9. [**Traffic & Network History**](./network-history.md)
   Bandwidth tracking, monthly usage calendar, Windows SRUM import, and data backups.

10. [**Troubleshooting & FAQ**](./troubleshooting.md)
    Solutions for common questions, sensor diagnostics, and log files.
