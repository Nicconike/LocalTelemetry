# :activity: Live Telemetry Dashboard

The **Dashboard** page in Settings provides a real-time overview of your system hardware without leaving the configuration window.

![Live Telemetry Dashboard](/images/dashboard-settings.png)
*Live telemetry tiles, sparklines, and the selected hardware breakdown panel.*

## :layout-grid: Interactive Telemetry Tiles

The top grid displays six interactive hardware cards, each with a live sparkline of its recent activity. Click any tile to inspect its detailed breakdown below the grid.

<video controls autoplay loop muted playsinline style="width: 100%; max-width: 732px; border-radius: 8px; margin: 16px 0;">
    <source src="/videos/dashboard.mp4" type="video/mp4" />
</video>

*Click any hardware tile to inspect real-time breakdowns and live taskbar updates.*

| Tile | Primary Metrics |
| :--- | :--- |
| **CPU** | Usage %, package temperature, clock speed, power draw (W) |
| **GPU** | Usage %, core temperature, VRAM used, clock speed, power draw (W) |
| **RAM** | Memory usage %, active GB / total GB |
| **Storage** | Combined read and write throughput (MB/s) |
| **Network** | Live download and upload speeds, session total |
| **Battery** | Charge %, AC/battery state, charge or discharge rate (W) |

## :square-chart-gantt: Detailed Breakdown Panels

Selecting a tile reveals extra telemetry below the grid:

- **CPU**: Shows processor model, core/thread count, socket, and laptop fan speed (RPM) when supported.
- **GPU**: Lists active applications using your discrete GPU with process name, PID, and VRAM usage.
- **Storage**: Lists each physical drive with drive type (`NVMe`, `SATA`, `HDD`), temperature, drive health, remaining life %, and total data written/read.
- **Network**: Displays the active adapter name and today's cumulative upload and download totals.
