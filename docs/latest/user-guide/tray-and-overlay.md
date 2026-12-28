# :panel-bottom: System Tray & Taskbar Overlay

LocalTelemetry displays real-time hardware telemetry directly on the Windows taskbar and provides quick controls through the system tray.

## :dock: The Taskbar Overlay

The taskbar overlay is a borderless, layered transparent window docked directly into your Windows taskbar.

![Overlay Configuration Settings](/images/overlay-settings.png)
*Configure overlay positioning, taskbar side alignment, opacity, scale, and double-click actions.*

<video controls autoplay loop muted playsinline style="width: 100%; max-width: 800px; border-radius: 8px; margin: 16px 0;">
    <source src="/videos/default-overlay.mp4" type="video/mp4" />
    <img src="/videos/default-overlay.gif" alt="Live Taskbar Overlay" />
</video>

### Key Overlay Characteristics

- **Columnar Grid**: Metrics render in two rows per column with aligned labels, colons, and dynamic formatting.
- **ClearType Typography**: GDI+ sub-pixel rendering ensures high legibility against dark and light taskbars.
- **High-DPI Scaling**: Automatically adapts to display scaling levels (100% to 200%) and multi-monitor setups.
- **Visual Alert Highlighting**: Sustained threshold breaches highlight the affected metric in Coral Red (`#FF4444`).
- **Visual Alert Flash**: Alerts trigger an optional translucent orange flash across the overlay without stealing window focus.
- **Space Clamping & Free Taskbar Space**: Measures free taskbar width and clamps position to prevent overlapping open application buttons. When space is tight, **Settings -> Overlay** displays a **Free Taskbar Space** modal with one-click toggles for Windows Widgets, Task View, Search mode, button combining, Compact/Micro presets, 75% scale, and secondary display placement.

### Overlay Mouse Controls

- **Right-Click**: Opens a dark context menu directly on the overlay.
- **Double-Click**: Triggers your configured shortcut (`None`, `Open Task Manager`, or `Open Settings`).
- **Left-Click**: Passes through safely to the Windows taskbar shell.

![Overlay Right-Click Context Menu](/images/overlay-menu.png)
*Right-click context menu on the taskbar overlay.*

---

## :bell: System Tray Icon

The notification area icon provides system-wide status and quick configuration controls:

- **Hover Tooltip**: Displays a live summary of CPU, RAM, and GPU load when hovering over the tray icon.

![System Tray Tooltip](/images/tray-icon-tooltip.png)
*Hover over the tray icon to view quick hardware utilization.*

- **Double-Click**: Opens the Settings window.
- **Right-Click Context Menu**: Toggles the Taskbar Overlay or Gaming OSD (`Show Gaming OSD` / `Hide Gaming OSD` when enabled), opens settings, or exits the application cleanly.

![System Tray Context Menu](/images/tray-menu-show.png)
*Right-click the tray icon to toggle the overlay, open settings, or exit.*

> [!NOTE]
> You cannot hide both the system tray icon and the taskbar overlay at the same time. The application keeps at least one access point available to prevent interface lockout.

---

## :paintbrush-vertical: Default Layout & Brand Colors

On first launch, LocalTelemetry provides a balanced 5-column layout:

| Column | Top Row (Row 1) | Bottom Row (Row 2) | Telemetry Pairing |
| :--- | :--- | :--- | :--- |
| **Column 1** | `cpu_pct` (CPU Usage %) | `gpu_pct` (GPU Usage %) | CPU & GPU utilization |
| **Column 2** | `cpu_temp` (CPU Package Temp) | `gpu_temp` (GPU Core Temp) | CPU & GPU thermals |
| **Column 3** | `ram_pct` (RAM Usage %) | `ram_used` (Active RAM in GB) | System memory load & capacity |
| **Column 4** | `gpu_vram` (GPU VRAM Used) | `net_total` (Session Total Data) | Video memory & session traffic |
| **Column 5** | `net_down` (Download Speed) | `net_up` (Upload Speed) | Network ingress & egress rates |

### Automatic Hardware Brand Colors

LocalTelemetry detects installed hardware components at launch and applies official vendor colors:

| Category | Detected Vendor | Assigned Brand Color | Fallback Color |
| :--- | :--- | :--- | :--- |
| **CPU** | Intel, AMD | Intel Blue (`#0068B5`), AMD Red (`#ED1C24`) | Cyan (`#00E5FF`) |
| **GPU** | NVIDIA, AMD, Intel Arc | GeForce Green (`#76B900`), Radeon Red (`#ED1C24`), Arc Blue (`#0068B5`) | Sky Blue (`#88CCFF`) |
| **RAM** | Samsung, Crucial, Corsair, Kingston, G.Skill | Vendor brand hex | Lavender (`#A78BFA`) |
| **Storage** | Samsung, WD, Seagate, Crucial, Kioxia | Vendor brand hex | Gray (`#AAAAAA`) |
| **Network** | Intel, Realtek, Qualcomm, Broadcom | Vendor brand hex | Down: `#38BDF8`, Up: `#4ADE80` |
| **Battery** | Detected OEM / Manufacturer | Official OEM brand hex | Mint Green (`#80E080`) |

You can customize metric colors or theme palettes at any time in **Settings -> Appearance**. To build custom column sequences or select alternative layout presets, see [Layout & Metric Sequencing](./customization.md#layout-grid-layout-metric-sequencing).

---

## :monitor: Multi-Monitor Support

Configure display targeting in **Settings -> Overlay**:

- **Primary Display Only**: Displays only on the primary Windows taskbar (`Shell_TrayWnd`).
- **Secondary Display Only**: Displays on secondary taskbars (falls back to primary if no secondary display exists).
- **All Displays**: Renders an independent overlay instance on each connected display with an active taskbar.
- **Custom Selection**: Select specific displays from detected monitors.

Secondary displays require **Show my taskbar on all displays** enabled in Windows Taskbar Settings (`ms-settings:taskbar`).

---

## :folder-sync: Windows Explorer Restart Recovery

If Windows Explorer crashes or restarts, taskbar child windows are destroyed by the operating system:

1. **Watchdog Heartbeat**: A 5-second background watchdog monitors taskbar validity. When Explorer restarts, LocalTelemetry automatically re-embeds and redraws the overlay.
2. **Repositioning Loop**: A 1-second repositioning loop checks taskbar dimensions, screen resolution shifts, and app button movements to maintain accurate alignment.
