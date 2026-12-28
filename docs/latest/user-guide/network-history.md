# :arrow-up-down: Traffic & Network History

LocalTelemetry records daily internet bandwidth, tracks live throughput, and provides multi-year usage history using Windows system diagnostics.

## :network: Network Configuration (Settings -> Network)

Configure real-time throughput display options and daily traffic recording under **Network**:

![Network Settings Tab](/images/network-settings.png)
*Select your preferred network adapter and enable daily traffic logging.*

- **Show Speed in Bits/s**: Toggle between bytes per second (`B/s`, `KB/s`, `MB/s`, `GB/s`) and bits per second (`b/s`, `Kb/s`, `Mb/s`, `Gb/s`).
- **Network Adapter**: Choose `Auto (Best Match)` to track your active default gateway, or select a specific physical adapter (`Ethernet` or `Wi-Fi`).
- **Record Daily Traffic History**: Toggle bandwidth logging. When enabled, daily upload and download totals are saved to `internet_usage.jsonl`.

---

## :calendar-days: Traffic History Calendar (Settings -> Traffic)

View historical bandwidth analytics, monthly navigation, and import tools under **Traffic**:

![Traffic History Calendar & Bandwidth Tracking](/images/traffic-settings.png)
*Monthly calendar heatmap showing daily upload and download totals.*

### Monthly Calendar & Usage Tiers

The calendar displays daily bandwidth color-coded into six volume tiers:

- **Tier 1 (`≤ 10 GB`)**: Cyan (`#00b7ee`)
- **Tier 2 (`≤ 50 GB`)**: Light Green (`#80c269`)
- **Tier 3 (`≤ 100 GB`)**: Yellow (`#ffd83a`)
- **Tier 4 (`≤ 150 GB`)**: Orange (`#ff8844`)
- **Tier 5 (`≤ 200 GB`)**: Coral Red (`#ff5f4a`)
- **Tier 6 (`> 200 GB`)**: Crimson (`#a61300`)

### Interface Filtering & Daily Drill-Down

- **Per-Adapter Filter**: Filter the calendar grid by **All** or any physical adapter discovered in the month's records.
- **Daily Drill-Down**: Click any date cell to view an itemized breakdown of download and upload volumes per network interface.

---

## :file-down: Windows History Backfill & Backups

### Automatic Windows SRUM Backfill

On startup, LocalTelemetry reads the Windows System Resource Usage Monitor database (`SRUDB.dat`) using an Extensible Storage Engine (ESE) reader. This imports daily usage back to your original Windows installation date without third-party tools.

### On-Demand Date Range Import

Under **Windows Network Usage** on the Traffic page, select quick presets (**Last 7 Days**, **Last 14 Days**, **Last 30 Days**, **Last 60 Days**) or custom date pickers. Click **Import from Windows** to backfill historical usage.

### Backup Export & Import

- **Export Database Backup**: Exports all historical traffic records to a standalone `.jsonl` file via a standard Windows Save File Dialog.
- **Import Backup File**: Restores native `.jsonl` backups or legacy plaintext `.dat` logs (`YYYY/MM/DD UpKB/DownKB`). Records merge safely into your local database.

---

## :lock: Privacy & Local Storage

All network records are stored strictly on your local machine:

- **Installer Mode**: `%LOCALAPPDATA%\LocalTelemetry\internet_usage.jsonl`.
- **Portable Mode**: Saved inside your application directory alongside `LocalTelemetry.exe`.

LocalTelemetry records numerical byte counts, interface names, and dates. It never inspects packet contents, URLs, or IP addresses.
