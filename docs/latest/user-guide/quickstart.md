# :rocket: Quickstart Guide

Configure and run **LocalTelemetry** in less than two minutes.

## :localtelemetry: Launching LocalTelemetry

Start LocalTelemetry from your desktop shortcut or run `LocalTelemetry.exe`:

- The **Settings Window** opens for initial configuration.
- The **LocalTelemetry Icon** appears in your Windows system tray.
- Hover over the tray icon to see live CPU, RAM, and GPU utilization.

![Tray Icon Tooltip](/images/tray-icon-tooltip.png)
*Hover over the system tray icon to view quick hardware utilization.*

> [!NOTE]
> LocalTelemetry requires Administrator rights to query CPU and GPU sensors. Windows displays a standard User Account Control (UAC) prompt on manual launch. To start silently at system boot without a UAC prompt, enable **Start with Windows** in Settings or at the time of installation.

## :panel-bottom: Enabling the Taskbar Overlay

The taskbar overlay is hidden by default on fresh installations. Enable the overlay using either method:

1. **Via System Tray**: Right-click the system tray icon and select **Show Overlay**.
2. **Via Settings**: Open Settings, go to **Overlay**, and switch on **Show Overlay**.

![System Tray Context Menu](/images/tray-menu-show.png)
*Right-click the tray icon to show the overlay, open settings, or exit.*

Once enabled, the overlay anchors directly onto your Windows taskbar.

## :settings: Basic Configuration

Tailor LocalTelemetry to your preferences in Settings:

### :layout-dashboard: Layout & Sensors
- In **Layout**, choose a preset layout or drag and drop metrics to change column order.
- In **Monitoring**, toggle hardware categories on or off to adjust background polling.

### :proportions: Position & Display
- In **Overlay**, choose overlay positioning (`Left Side` or `Right Side` on centered taskbars; `Next to Apps` or `Before System Tray` on left-aligned taskbars).
- Adjust **Scale** and **Opacity** to match your desktop style.
- Set **Double-click action** to `None`, `Open Task Manager`, or `Open Settings`.

### :paintbrush: Themes & Colors
- In **Appearance**, select a dark or light window theme.
- Customize individual metric colors or keep detected vendor brand colors.

### :power: Silent Startup
- In **General**, enable **Start with Windows**. This registers a scheduled task that starts the app silently with elevated rights at boot.

## :terminal: Command-Line Shortcuts

LocalTelemetry supports command-line arguments for scripts and Windows shortcuts:

```powershell
# Open the Settings window directly
LocalTelemetry.exe --settings

# Launch in hardware-free demo mode with sample telemetry
LocalTelemetry.exe --demo
```

- If LocalTelemetry is running in the background, `--settings` signals the primary process to foreground the Settings window.
- If LocalTelemetry is not running, `--settings` starts an isolated out-of-process Settings shell.
- Pass `--demo` to preview the Dashboard, Taskbar Overlay, and Gaming OSD with deterministic sample data.

## :sport-shoe: Next Steps

Explore the detailed feature guides:

- View live hardware sparklines and GPU processes in [Live Telemetry Dashboard](./dashboard.md).
- Configure overlay docking and multi-monitor setup in [System Tray & Taskbar Overlay](./tray-and-overlay.md).
- Set up in-game FPS and frame-time overlays in [Gaming OSD & FPS Overlay](./gaming-osd.md).
- Review all supported metrics and polling sources in [Telemetry Metrics & Sensors](./metrics-and-sensors.md).
- Track daily and monthly internet bandwidth in [Traffic & Network History](./network-history.md).
- Set thermal limits and alert popups in [Threshold Alerts & Toast Notifications](./alerts-and-notifications.md).
- Browse all configuration options in [Settings & Customization](./customization.md).
- Resolve common issues in [Troubleshooting & FAQ](./troubleshooting.md).
