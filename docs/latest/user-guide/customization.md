# :settings-2: Settings & Customization

LocalTelemetry features a modern settings interface built with **Svelte 5 Runes**, **TypeScript**, and **Vite** rendered inside a native Microsoft **WebView2** window.

The sidebar organizes settings across 12 pages: **Dashboard**, **General**, **Overlay**, **Gaming OSD**, **Monitoring**, **Layout**, **Network**, **Traffic**, **Alerts**, **System**, **Appearance**, and **About**.

## :mouse-pointer-click: Opening the Settings Window

- Double-click the **System Tray Icon**.
- Or right-click the tray icon and select **Open Settings**.
- Or right-click the taskbar overlay and select **Open Settings**.

---

## :layout-grid: Layout & Metric Sequencing

In the **Layout** tab, you can customize which metrics appear on your taskbar and arrange their column order:

![Layout Settings Tab](/images/layout-settings.png)
*Customize taskbar metrics, presets, column pairs, and ordering.*

### Layout Presets

Select from 11 curated layout presets or build a custom arrangement:

- **Default**: Balanced 5-column layout tracking core utilization, temperatures, memory, and network throughput.
- **Gaming**: CPU metrics on top paired with GPU metrics on the bottom, alongside RAM and network speeds.
- **Compact**: Minimalist single-row layout displaying core load percentages and network speed.
- **Micro**: Ultra-compact 2-column strip for narrow taskbars.
- **Thermals & Power**: Dedicated diagnostics for CPU/GPU temperatures, fan speeds, wattage, and clocks.
- **Cooling & Fans**: Focuses on CPU/GPU temperatures and fan RPM alongside core load.
- **Laptop & Battery**: Tracks battery charge %, wattage, time remaining, and core CPU/GPU/RAM metrics.
- **Storage & I/O**: Highlights NVMe/SATA drive throughput alongside CPU, GPU, memory, and network stats.
- **Workstation**: Highlights compute load, RAM usage, network, and storage drive I/O.
- **Network & Traffic**: Emphasizes live transfer rates and cumulative bandwidth.
- **Full Telemetry**: Expanded layout displaying all available hardware metrics.

### Column Pairing & Reordering

- **Swap Mode**: Click `⇅ Swap` to enter interactive swap mode, then click any two columns to exchange their positions.
- **Pairing Sensors**: Columns with an empty bottom row show a `+ Pair Metric` dropdown to add a paired sensor.
- **Shifting**: Use `◀` and `▶` buttons to move columns left or right.
- **Drag-and-Drop**: Drag metrics vertically to reorder the sequence on the overlay.
- **Reset Layout to Defaults**: Restores the standard 5-column default layout with one click.

---

## :swatch-book: Appearance & Themes

In the **Appearance** tab, choose your preferred window theme and customize taskbar metric colors:

<video controls autoplay loop muted playsinline style="width: 100%; max-width: 732px; border-radius: 8px; margin: 16px 0;">
    <source src="/videos/customization.mp4" type="video/mp4" />
    <img src="/videos/customization.gif" alt="Appearance and Theme Customization Walkthrough" />
</video>

*Select from 18 dark and light themes and customize metric accent colors.*

### Available Window Themes

LocalTelemetry includes 18 curated themes across 9 Dark and Light pairs:

| Theme | Background | Primary Accent | Secondary Accent |
| :--- | :--- | :--- | :--- |
| **Default Dark** | `#171614` | `#0099b8` | `#22d3ee` |
| **Default Light** | `#f5f4f0` | `#00738c` | `#0e7490` |
| **Midnight Blue** | `#0a0e17` | `#2563eb` | `#818cf8` |
| **Midnight Light** | `#f0f4f9` | `#1d4ed8` | `#6366f1` |
| **Forest Green** | `#0d1712` | `#16a34a` | `#84cc16` |
| **Forest Light** | `#f1f6f2` | `#15803d` | `#65a30d` |
| **Ocean Teal** | `#07151a` | `#0d9488` | `#2dd4bf` |
| **Ocean Light** | `#edf7f8` | `#0f766e` | `#14b8a6` |
| **Royal Purple** | `#130f1d` | `#9333ea` | `#c084fc` |
| **Royal Light** | `#f5f0fa` | `#7e22ce` | `#a855f7` |
| **Slate** | `#141517` | `#d97706` | `#ea580c` |
| **Slate Light** | `#f2f3f5` | `#b45309` | `#c2410c` |
| **OLED Black** | `#000000` | `#e11d48` | `#fb7185` |
| **OLED Light** | `#ffffff` | `#09090b` | `#71717a` |
| **Nord** | `#242933` | `#5e81ac` | `#88c0d0` |
| **Nord Light** | `#e5e9f0` | `#4c6e96` | `#81a1c1` |
| **Cyberpunk** | `#09090b` | `#ff0055` | `#e0e722` |
| **Cyberpunk Light** | `#fdf4f6` | `#c026d3` | `#ec4899` |

### Metric Colors

- Customize colors for individual metrics or whole hardware groups.
- Enable **Follow Windows taskbar theme (auto background/text)** to adjust contrast automatically when Windows switches between light and dark modes.
- Click **Reset All to Defaults** to restore detected hardware manufacturer brand colors.

---

## :computer: System Information

The **System** tab displays a comprehensive diagnostic overview of your hardware:

![System Information Tab](/images/system-settings.png)
*Detailed hardware discovery specs, memory timings, drive health, and driver versions.*

- **System & Motherboard**: Computer model, motherboard manufacturer, BIOS version, UEFI boot mode, and power supply rating.
- **Processor (CPU)**: Model, vendor brand, core/thread count, base and turbo boost clocks, socket type, and TDP.
- **Memory (RAM)**: Total capacity, module slots, manufacturer, generation (DDR4/DDR5), and rated SPD vs. configured clock speeds.
- **Graphics (GPU)**: Detected graphics adapters (Dedicated/Integrated), VRAM capacity, driver version, and board power limit.
- **Storage Drives**: Discovered physical drives with bus badges (`[NVMe]`, `[SATA]`), health status, remaining endurance %, and lifetime writes (TBW).
- **Battery (Laptops)**: Battery manufacturer, designed capacity, full charge capacity, health %, and charge cycle count.
- **Compatibility Matrix & Diagnostics**: Displays active sensor backend status (`Active`, `Fallback`, `Unavailable`) and lets you copy a sanitized Markdown diagnostic report for GitHub issues.

---

## :info: General Preferences & Updates

The **General** and **About** tabs manage application lifecycle, updates, and directory shortcuts:

![General Preferences Tab](/images/general-settings.png)
*Configure Windows startup registration, polling intervals, and temperature display units.*

![About Settings Tab](/images/about-settings.png)
*View application version, check for updates, and open data folders.*

- **Start with Windows**: Registers an elevated Windows Task Scheduler task for silent launch at login without UAC prompts.
- **Polling Interval**: Switch sensor refresh rates between `1 s` and `5 s`.
- **Temperature Scale**: Switch between Celsius (`°C`) and Fahrenheit (`°F`).
- **Software Updates**: Check for new releases on GitHub on demand or configure automatic weekly/monthly checks, and click **Update & Restart** to download, SHA-256 verify, and install updates in-app.
- **Directory Shortcuts**: Direct "→" buttons open the **Installation Folder** (or **Portable Application Folder**), **Settings & Data Folder**, and **Logs Folder** in Windows File Explorer.

---

## :notebook-tabs: Dedicated Feature Guides

For in-depth configuration of functional tabs, see the dedicated guides:

- **Live Telemetry Dashboard**: [Live Telemetry Dashboard Guide](./dashboard.md)
- **Overlay Placement & Multi-Monitor**: [System Tray & Taskbar Overlay Guide](./tray-and-overlay.md)
- **Gaming OSD & FPS Overlay**: [Gaming OSD & FPS Overlay Guide](./gaming-osd.md)
- **Sensor Calculation Modes**: [Telemetry Metrics & Sensors Guide](./metrics-and-sensors.md)
- **Warning Thresholds & Desktop Alerts**: [Threshold Alerts & Toast Notifications Guide](./alerts-and-notifications.md)
- **Network Adapters & Bandwidth Tracking**: [Traffic & Network History Guide](./network-history.md)
