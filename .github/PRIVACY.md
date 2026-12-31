# LocalTelemetry Privacy Policy

**Effective Date:** January 1, 2027
**Applies To:** LocalTelemetry (Windows Desktop Application) and `LocalTelemetry.Core`

LocalTelemetry is a local-first Windows hardware monitor. It never uploads hardware telemetry, network usage history, settings, or logs to any server. It has no user accounts, no analytics, and no advertising trackers.

---

## 1. Data Inventory & Purposes

LocalTelemetry processes the following data strictly on your local machine:

| Data Category | What Is Processed | Purpose | Storage Location |
| :--- | :--- | :--- | :--- |
| **Real-Time Hardware Sensors** | CPU, GPU, RAM, disk SMART/I/O, battery, fan speeds, and FPS/frame times. | Displayed in the taskbar overlay, dashboard, and Gaming OSD. | **In-memory only** (unless metric logging is enabled by the user). |
| **Network Traffic History** | Daily upload/download byte totals, dates, adapter names, and data sources. | Powers the monthly network usage calendar and statistics. | `internet_usage.jsonl` (never inspects packets, URLs, or IPs). |
| **Windows SRUM Import** | Historical network byte totals imported from Windows `SRUDB.dat` (when elevated). | Backfills past daily traffic totals into `internet_usage.jsonl`. | `internet_usage.jsonl`. |
| **Application Settings** | Layout, theme, alert thresholds, and update check preferences (`CheckFrequency`, `LastCheckUtc`). | Preserves user configuration across restarts. | `settings.json`. |
| **Hardware State** | Detected hardware capabilities and calibration state. | Avoids redundant hardware probing on startup. | `hardware_state.json`. |
| **Diagnostic & Metric Logs** | Application events (`lt_system.log`), notifier events (`lt_notifier.log`), and optional metric logs (`lt_DD-MM-YYYY.log`). | Local troubleshooting and diagnostics. | `logs/` directory. |
| **Settings UI Cache** | Microsoft Edge WebView2 browser cache and local storage for the Settings window. | Renders the local Svelte 5 Settings UI. | `webview2_data/` directory. |
| **Fonts** | Custom or cached font files used by the overlay. | Renders taskbar and OSD text. | `fonts/` directory. |

---

## 2. Persistence & Retention

LocalTelemetry stores all persisted files locally on your device:

- **Installer Mode:** `%LOCALAPPDATA%\LocalTelemetry\`
- **Portable Mode:** The same directory as `LocalTelemetry.exe`

**Retention:**
- **Settings, Hardware State, and Network History:** Retained locally until you overwrite, export/clear, or delete them.
- **Logs:** `lt_system.log` and `lt_DD-MM-YYYY.log` rotate automatically with up to 3 archived files (`.1.log`, `.2.log`, `.3.log`).
- **Diagnostic Reports:** The **Copy Diagnostic Report** feature uses `SanitizedReportExporter` to redact usernames, hostnames, user profile paths, and MAC addresses before copying Markdown text to your clipboard. Nothing is sent automatically.

---

## 3. Deletion & Uninstall Behavior

### Using the Windows Uninstaller
When you uninstall LocalTelemetry via Windows Settings or the Inno Setup uninstaller (`setup.iss`), it removes the application binaries, the `LocalTelemetry Startup` scheduled task, and the PawnIO kernel driver/service. It also shows three checkboxes for your local data:
- **Application Settings & Preferences** (`settings.json`, `hardware_state.json`, `.bak` backups) — **checked by default**.
- **Cache & Diagnostic Logs** (`logs/`, `webview2_data/`, `temp/`) — **checked by default**.
- **Network Traffic History** (`internet_usage.jsonl`, `.bak`, `.dat`) — **unchecked by default** so your historical data is preserved unless you opt to delete it.

### Manual Deletion (or Portable Mode)
You can delete all persisted data at any time by closing LocalTelemetry and deleting `%LOCALAPPDATA%\LocalTelemetry\` (or the portable application folder).

---

## 4. External Network Requests

LocalTelemetry separates local-only monitoring data from optional network requests:

1. **Monitored Data Is Never Uploaded:** Hardware metrics, SRUM imports, network byte totals, settings, and logs are never transmitted over the network.
2. **Application Update Checks (`UpdateCheckService`):**
   - By default, LocalTelemetry checks GitHub Releases weekly (configurable to **Weekly**, **Monthly**, or **Manual** in Settings).
   - It sends an HTTPS GET request to `https://api.github.com/repos/Nicconike/LocalTelemetry/releases?per_page=3`.
   - When you download an update, it fetches the verified installer or archive from `https://github.com/Nicconike/LocalTelemetry/releases/download/...`.
   - GitHub receives standard HTTP request metadata (your IP address and `User-Agent: LocalTelemetry-App`). No local telemetry or device identifiers are included.
3. **PawnIO Driver Fallback (`PawnIoDevice`):**
   - Standard releases bundle `PawnIO_setup.exe` locally.
   - If `PawnIO_setup.exe` is missing from the application directory during driver setup, LocalTelemetry falls back to downloading it from `https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe` (or a custom `PAWNIO_INSTALLER_URL` environment variable).
4. **User-Initiated Links:**
   - Clicking external links in the Settings UI (GitHub, Documentation, Discord, Sponsors) opens the URL in your default web browser.

---

## 5. Contact & Questions

For privacy questions or data-handling requests, open an issue on [GitHub Issues](https://github.com/Nicconike/LocalTelemetry/issues) or review the [Support Guide](SUPPORT.md).
