# :bell-ring: Threshold Alerts & Toast Notifications

LocalTelemetry warns you when temperatures, power draw, memory limits, or bandwidth consumption exceed your safety thresholds.

## :package-check: Alert Delivery Channels

When a hardware metric crosses an enabled threshold, LocalTelemetry dispatches warnings through three coordinated channels:

1. **In-Overlay Highlight**: The overlay displays the breached metric value in Coral Red (`#FF4444`) until the value returns to safe levels.
2. **Visual Taskbar Flashing**: The overlay flashes briefly with a translucent orange tint (`rgba(255, 80, 0, 0.24)`) without taking window focus.
3. **Desktop Toast Notifications**: An animated toast notification slides in near the bottom-right corner of your screen via the standalone notifier helper (`LocalTelemetry.Notifier.exe`).

![Standalone Toast Alert Notification](/images/toast-alert.png)
*Desktop toast alert notifying about elevated hardware temperature.*

---

## :hat-glasses: Anti-Focus-Stealing Architecture

Desktop toasts are managed by a dedicated standalone process (`LocalTelemetry.Notifier.exe`):

- **No Game Interruptions**: Standard Windows toasts can minimize full-screen games. LocalTelemetry uses non-activating overlay windows so toasts never steal focus or interrupt games.
- **Independent Animations**: Slide-in and fade-out animations run on a separate UI thread, preventing frame drops in the core telemetry loop.
- **On-Demand Lifecycle**: The notifier helper launches only when alerts and toast popups are active. If alerts are disabled, the helper terminates to free system resources.

---

## :monitor-cog: Configuring Hardware Thresholds

In **Settings -> Alerts**, toggle **Enable Threshold Alerts** to customize warning limits:

![Alerts Configuration Interface](/images/alerts-settings.png)
*Configure hardware warning limits, bandwidth quotas, and notification preferences.*

### Supported Threshold Triggers

- **CPU Alerts**: Usage (`50%` to `100%`), Temperature (`60°C` to `100°C`), Low Clock Frequency (`200 MHz` to `2000 MHz`), and Package Power (`20 W` to `250 W`).
- **RAM Alerts**: System memory load percentage (`50%` to `100%`).
- **GPU Alerts**: Core Usage (`50%` to `100%`), Dedicated VRAM (`1 GB` to `32 GB`), Temperature (`60°C` to `100°C`), Low Core Frequency (`100 MHz` to `2000 MHz`), and Board Power (`20 W` to `400 W`).
- **Storage Alerts**: Physical drive temperature (`45°C` to `90°C`). The notification indicates the specific drive number.
- **Network Bandwidth Quotas**: Daily bandwidth limit (`5 GB` to `500 GB`) and monthly bandwidth limit (`100 GB` to `5000 GB`).
- **Battery Alerts**: Low battery charge percentage (`5%` to `50%`) while discharging on portable systems, plus **GPU Awake on Battery** warnings when a discrete GPU stays active on battery power.

---

## :octagon-exclamation-point: Anti-Spike Filtering & Hysteresis

To prevent false alarms and rapid notification flashing, LocalTelemetry applies two safeguards:

### Sustained Breach Duration Filter

Brief turbo boosts can momentarily exceed thermal targets for 1 to 2 seconds. The **Sustained breach duration** slider (`1 s` to `10 s`, default `3 s`) requires values to stay elevated before triggering notifications. Enable **Fire once per session** if you only want each alert to notify once per application run.

### Thermal Normalization Hysteresis

Once an alert triggers, the warning state remains active until the sensor cools down:

- **CPU & GPU Temperatures**: 10°C hysteresis band (for example, a 90°C alert clears when cooling to 80°C or below).
- **Disk Temperatures & RAM Usage**: 5°C (disk) and 5% (RAM) hysteresis bands.
- **CPU & GPU Usage / Power / VRAM / Clocks**: 8% usage, 10 W (CPU) / 15 W (GPU) power, 512 MB VRAM, and 200 MHz (CPU) / 150 MHz (GPU) hysteresis bands.
