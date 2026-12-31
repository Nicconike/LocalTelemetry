# :wrench: Troubleshooting & FAQ

Solutions for common questions, configuration steps, and diagnostic procedures for **LocalTelemetry**.

## :circle-question-mark: Frequently Asked Questions

### Why does LocalTelemetry require Administrator privileges?

LocalTelemetry requires administrative rights to communicate with the bundled `PawnIO` kernel driver. The driver reads CPU hardware registers (Intel MSRs, AMD SMU) and storage controllers. Windows prevents standard user accounts from accessing these registers.

### Why does the overlay not appear immediately after install?

On a fresh installation, the taskbar overlay is hidden by default:

1. Right-click the **LocalTelemetry system tray icon** and select **Show Overlay**.
2. Or open Settings, navigate to **Overlay**, and switch on **Show Overlay**.

### Does LocalTelemetry impact gaming or system performance?

No. Background resource usage is minimal:

- Hardware sensors poll on asynchronous background worker threads.
- In background mode (overlay only), RAM usage is approximately **15-30 MB**.
- When the Settings window is open, Microsoft WebView2 loads the Svelte 5 UI with active memory trimming.
- Closing the Settings window unloads WebView2 and returns memory usage to baseline.

### Is LocalTelemetry compatible with Windows 11?

Yes. LocalTelemetry fully supports both **Windows 10** (build 19041+) and **Windows 11** (including 22H2, 23H2, and later).

### Are competitive game anti-cheats (Vanguard, BattlEye, Easy Anti-Cheat) compatible?

Yes. LocalTelemetry operates safely alongside competitive kernel anti-cheat systems (Riot Vanguard, BattlEye, Easy Anti-Cheat, and Ricochet):

- The bundled `PawnIO` driver holds a verified Microsoft WHQL digital signature.
- LocalTelemetry reads only standard CPU model-specific registers (MSRs) and SMU power tables.
- It never injects code into foreign game processes, modifies memory, or hooks system calls.

### Why do CPU or GPU readings differ from Task Manager?

- **CPU Frequency**: LocalTelemetry reads effective core clocks using APERF/MPERF MSR hardware deltas. Switch between `Average` and `Max Active Core` in **Settings -> Monitoring**.
- **CPU Utilization**: LocalTelemetry defaults to overall system utilization matching Task Manager. You can switch to `Max Thread (Gaming)` in **Settings -> Monitoring** to monitor the single highest loaded thread.
- **GPU Utilization**: LocalTelemetry defaults to reading actual GPU engine busy time from vendor drivers (NVML/ADL), matching tools like MSI Afterburner. You can switch to `WDDM (Task Manager)` in **Settings -> Monitoring**.

### Why do sensors take ~3 seconds to update after waking from sleep?

LocalTelemetry includes an automatic hardware stabilization delay. When your computer resumes from sleep or hibernation, `HardwareMonitor` waits 3 seconds before polling. This delay allows PCIe buses and graphics drivers to reach full operational power states without crashing.

---

## :waypoints: Common Troubleshooting Steps

### CPU metrics display `--`

- **Check Elevation**: Ensure LocalTelemetry runs with Administrator privileges.
- **Check Anti-Cheat or Virtualization**: Aggressive anti-cheat systems or virtual machine hypervisors may block MSR register access.
- **Supported Architecture**: Verify your system uses a supported x86-64 Intel or AMD processor. ARM processors are not supported.

### GPU metrics display `--` or `0%`

- **NVIDIA GeForce**: Ensure official NVIDIA drivers are installed (`nvml.dll` in `C:\Windows\System32`).
- **AMD Radeon**: Ensure AMD Adrenalin software and drivers (`atiadlxx.dll`) are installed.
- **Intel Arc**: Ensure Intel Graphics drivers (`ControlLib.dll`) are installed.
- **Hybrid Laptops**: Discrete GPUs enter a deep sleep power state (`0 W` / `0%`) when idle on battery until a 3D application runs.

### Network speed or traffic history is not recording

- **Check Monitoring Toggle**: In **Settings -> Monitoring**, ensure **Network** is toggled on under **Active Trackers**.
- **Select Active Adapter**: In **Settings -> Network**, verify the preferred adapter is set to `Auto (Best Match)` or your active physical connection (`Ethernet` or `Wi-Fi`).
- **Verify Traffic Toggle**: In **Settings -> Network**, confirm that **Record Daily Traffic History** is enabled.

### Toast notifications do not appear for threshold alerts

- **Check Notifier Process**: Verify `LocalTelemetry.Notifier.exe` is running in Windows Task Manager.
- **Check Alert Settings**: In **Settings -> Alerts**, ensure **Show Toast Notifications** (`showToastNotif`) is enabled.
- **Startup Grace Period**: Alerts are suppressed for the first 10 seconds after application startup while sensors stabilize.
- **Cooldown & Hysteresis**: Alerts respect an alert cooldown timer (default: 60 seconds) and must drop below the hysteresis buffer before triggering again.

### Battery metrics are missing or display `--`

- **Desktop Systems**: Battery metrics are automatically hidden on desktop computers without a physical battery.
- **Laptops**: Ensure **Battery** is enabled under **Settings -> Monitoring -> Active Trackers**. Low battery alerts evaluate only when discharging on battery power.

### Taskbar Space Constrained Warning

If open application buttons fill the taskbar, the Overlay tab displays a space constraint warning and a **Free Taskbar Space** helper modal:

- Use the **Free Taskbar Space** modal to toggle Windows Widgets, Task View, Search mode, or button combining, or switch to Compact/Micro layout, 75% scale, or a secondary display.
- Reduce displayed metrics in **Settings -> Layout**.
- Lower the **Scale** slider in **Settings -> Overlay**.

### Settings window opens to a blank screen

- **Install WebView2**: Windows 11 includes WebView2 by default. On Windows 10, install the free **Microsoft Edge WebView2 Evergreen Runtime**.
- **Clear WebView2 Cache**:
    - Installer Mode: Delete `%LOCALAPPDATA%\LocalTelemetry\webview2_data\`.
    - Portable Mode: Delete `webview2_data\` inside your application directory.

### Resetting corrupted settings to default

If your configuration file becomes damaged:

1. Exit LocalTelemetry (right-click the tray icon and select **Quit**).
2. Open Windows File Explorer and navigate to `%LOCALAPPDATA%\LocalTelemetry` (or your portable folder).
3. Delete `settings.json`.
4. Relaunch `LocalTelemetry.exe` to generate a fresh default configuration.

### Windows 11 Memory Integrity (HVCI) & Driver Blocklist

Windows 11 Memory Integrity (Hypervisor-Enforced Code Integrity) blocks known vulnerable kernel drivers:

- LocalTelemetry uses a signed PawnIO driver compliant with Microsoft Core Isolation standards.
- If Windows displays a "Driver cannot load" warning, update LocalTelemetry to the latest release.
- Ensure your system BIOS/UEFI firmware is up to date, and verify that Virtualization Technology (Intel VT-x / AMD-V) is enabled.

---

## :logs: Log File Locations & Diagnostic Report

In **Settings -> System**, check the **Compatibility Matrix** to see if each hardware sensor source is **Active**, **Fallback**, or **Unavailable**.
Click **Copy Diagnostic Report** to copy a privacy-safe Markdown report for GitHub issues. LocalTelemetry automatically redacts usernames, computer names, user folder paths, and MAC addresses.

Attach log files when reporting issues on GitHub. Click the **→** arrow button next to **Logs Folder** in **Settings -> About**:

- **System Diagnostics**: `%LOCALAPPDATA%\LocalTelemetry\logs\lt_system.log` (rotates at 5 MB, up to 3 archive files).
- **Daily Metrics Log**: `%LOCALAPPDATA%\LocalTelemetry\logs\lt_DD-MM-YYYY.log` (when enabled in Settings).
- **Notifier Process Log**: `%LOCALAPPDATA%\LocalTelemetry\lt_notifier.log` (records toast alert lifecycle and IPC events).

---

## :heart-handshake: Getting Help

- **Discord Server**: Join the [Discord Community](https://discord.gg/M2QevSgW3S) for live chat and troubleshooting.
- **GitHub Discussions**: Ask questions or share custom setups on [GitHub Discussions](https://github.com/Nicconike/LocalTelemetry/discussions).
- **GitHub Issues**: Report bugs with log files on [GitHub Issues](https://github.com/Nicconike/LocalTelemetry/issues).
