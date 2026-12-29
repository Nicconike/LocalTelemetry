# :list-checks: Installation & Requirements

This page details system requirements, installation methods, administrative permissions, updates, and uninstallation for **LocalTelemetry**.

## :laptop-minimal-check: System Requirements

| Requirement | Minimum Specification | Recommended Specification |
| :--- | :--- | :--- |
| **Operating System** | Windows 10 (64-bit, v2004+ / build 19041) | Windows 11 (64-bit, v22H2 or newer) |
| **Architecture** | x86-64 / AMD64 (Intel or AMD) | x86-64 / AMD64 |
| **Permissions** | Administrator (required for hardware sensors) | Administrator (silent boot via Task Scheduler) |
| **Memory (RAM)** | 2 GB (Windows 10) / 4 GB (Windows 11) | 8 GB or higher |
| **App Footprint** | ~15–20 MB RAM (taskbar monitor only) | ~15–20 MB RAM |
| **Disk Space** | ~35 MB install footprint | 70 MB+ (for traffic history and logs) |
| **.NET Runtime** | Microsoft .NET 11 Desktop Runtime (x64) | .NET 11 Desktop Runtime (installed automatically) |
| **UI Runtime** | Microsoft Edge WebView2 Runtime | WebView2 Runtime (pre-installed on Windows 11) |
| **Sensor Driver** | PawnIO Kernel Driver (bundled) | PawnIO Kernel Driver (installed automatically) |

> [!WARNING]
> 32-bit (x86) Windows editions and ARM processors (such as Snapdragon X Elite) are **not supported**. Kernel-mode drivers cannot run under emulation on Windows.

---

## :settings: Installation Methods

### :sparkles: Method 1: Standard Inno Setup Installer (Recommended)

1. Download `LocalTelemetrySetup.exe` from the latest [GitHub Releases](https://github.com/Nicconike/LocalTelemetry/releases).
2. Run the installer executable and accept the Windows UAC elevation prompt.
3. If missing, the installer automatically downloads and installs the official Microsoft .NET 11 Desktop Runtime.
4. Select your installation folder (default: `C:\Program Files\LocalTelemetry`).
5. Choose shortcut options and startup preferences.
6. Click **Install**. The installer registers application files and starts the bundled PawnIO kernel driver.

User data and configuration files are saved to `%LOCALAPPDATA%\LocalTelemetry`.

### :inbox: Method 2: Scoop Package Manager

Install directly from the official repository bucket via Scoop:

```powershell
scoop bucket add localtelemetry https://github.com/Nicconike/LocalTelemetry
scoop install localtelemetry
```

To update LocalTelemetry to the latest release:

```powershell
scoop update localtelemetry
```

### :folder-archive: Method 3: Portable ZIP

The Portable ZIP already bundles the `PawnIO` sensor driver (`PawnIO_setup.exe`). Windows 11 also includes the WebView2 Runtime by default. You only need to install the .NET runtime if it is not already on your PC:

1. **Verify Runtime**: Ensure the [.NET 11 Desktop Runtime (x64)](https://aka.ms/dotnet/11.0/windowsdesktop-runtime-win-x64.exe) is installed. On Windows 10, also install the [Microsoft Edge WebView2 Runtime](https://go.microsoft.com/fwlink/p/?LinkId=2124703) if missing.
2. **Download Archive**: Download `LocalTelemetry-win-x64.zip` from [GitHub Releases](https://github.com/Nicconike/LocalTelemetry/releases).
3. **Extract to Writable Folder**: Extract the ZIP into a user-writable folder (such as `D:\Software\LocalTelemetry`). Avoid protected folders like `C:\Program Files` because portable mode stores settings, logs, and cache directly inside the application folder.
4. **Launch Application**: Double-click `LocalTelemetry.exe` and accept the standard Windows UAC prompt. The application requests elevation automatically to initialize the bundled `PawnIO` sensor driver.

In portable mode, all configuration (`settings.json`), traffic history (`internet_usage.jsonl`), diagnostic logs (`logs/`), and WebView2 data remain inside the application folder. To completely remove the application and its driver later, run `Uninstall.bat` as administrator before deleting the folder.

---

## :shield-check: Verifying Release Binaries

Each GitHub release publishes official SHA-256 hashes in `checksums.txt` and Sigstore Cosign signature bundles:

### Automated SHA-256 Checksum Verification

Run the following commands in PowerShell from the directory where you downloaded the release file. The script downloads the official `checksums.txt` from the latest release and verifies all matching files:

```powershell
# 1. Download official checksums.txt from the latest release
Invoke-WebRequest -Uri "https://github.com/Nicconike/LocalTelemetry/releases/latest/download/checksums.txt" -OutFile "checksums.txt"

# 2. Automatically verify downloaded release binaries against checksums.txt
Get-Content .\checksums.txt | ForEach-Object {
    $expectedHash, $filename = -split $_
    if (Test-Path $filename) {
        $actualHash = (Get-FileHash $filename -Algorithm SHA256).Hash
        [PSCustomObject]@{
            File   = $filename
            Status = if ($actualHash -eq $expectedHash) { "Verified (Match)" } else { "FAILED (Mismatch)" }
        }
    }
}
```

### Keyless Signature Verification (Cosign)

To verify the release binary signature with Sigstore Cosign, download the signature bundle and verify:

```powershell
# Download signature bundle for the installer
Invoke-WebRequest -Uri "https://github.com/Nicconike/LocalTelemetry/releases/latest/download/LocalTelemetrySetup.exe.sigstore.json" -OutFile "LocalTelemetrySetup.exe.sigstore.json"

# Verify signature
cosign verify-blob --bundle .\LocalTelemetrySetup.exe.sigstore.json `
    --certificate-identity-regexp "https://github.com/Nicconike/LocalTelemetry/.*" `
    --certificate-oidc-issuer "https://token.actions.githubusercontent.com" `
    .\LocalTelemetrySetup.exe
```

---

## :user-shield: Administrator Rights & Elevation

### Why Administrator Rights are Required

LocalTelemetry queries low-level processor registers (MSR and SMU) via the bundled `PawnIO` kernel driver. Windows restricts direct hardware register access to administrator accounts to protect operating system security.

Standard user accounts can read basic counters (CPU usage %, RAM load, network throughput), but cannot read CPU package temperatures, MSR core clocks, or package wattage without elevation.

### Silent Startup via Task Scheduler

When you enable **Start with Windows**, LocalTelemetry creates a Windows Task Scheduler task (`LocalTelemetry Startup`):

- Runs with elevated privileges to load the sensor driver silently.
- Starts in the background without showing a UAC prompt on login.
- Runs without opening the Settings window.
- Functions on both AC power and laptop battery.

---

## :refresh-cw: Updating LocalTelemetry

- **In-App Update & Restart**: Go to **Settings -> About** and click **Check for Updates**. When an update is available, click **Update & Restart** to download the installer or portable ZIP, verify its SHA-256 checksum against `checksums.txt`, apply the update, and relaunch automatically.
- **Manual Installer Update**: Download and run the newer `LocalTelemetrySetup.exe`. The installer closes running processes, updates application files, and preserves your settings and network history.
- **Manual Portable Update**: Extract the new ZIP archive over your existing folder. Replace old application binaries while keeping your `settings.json` and `internet_usage.jsonl` files.

---

## :shredder: Uninstallation & Driver Cleanup

### Installer Uninstallation

1. Open **Windows Settings -> Installed apps**.
2. Find **LocalTelemetry** and click **Uninstall**.
3. If the application is running, the uninstaller prompts you to close it:

![Running Process Detection Prompt](/images/uninstall.png)
*Prompt displayed if LocalTelemetry is active when uninstallation starts.*

4. The uninstaller terminates processes, stops the `PawnIO` service, and purges the driver package from the Windows DriverStore.
5. The uninstaller displays the user data cleanup dialog:

![Application Data Cleanup Options](/images/uninstall-options.png)
*Select which application data items to remove or preserve.*

- **Application Settings & Preferences**: Removes `settings.json`, custom layouts, and preferences.
- **Network Traffic History**: Unchecked by default to preserve recorded bandwidth usage databases.
- **Cache & Diagnostic Logs**: Removes log files and WebView2 cache.

6. If you choose to preserve network traffic history, the uninstaller displays a confirmation notice with the preserved data path:

![Data Preservation Notice](/images/uninstall-preserved.png)
*Notice confirming retained network history location when data preservation is selected.*

### Portable Mode Cleanup

1. Close LocalTelemetry (right-click the tray icon and select **Quit**).
2. Right-click **`Uninstall.bat`** in your portable folder and select **Run as administrator**.
3. The script stops and removes the `PawnIO` service, purges the driver from DriverStore, and removes temporary registry keys.
4. Delete the portable application folder from your disk.
