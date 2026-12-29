# :package: Building & Packaging (Inno Setup 7 & Scoop)

This guide explains how to produce production builds of **LocalTelemetry**, compile application binaries, configure Inno Setup 7, generate Scoop manifests, and execute cleanup scripts.

## :hammer: Building Production Binaries

### 1. Compile Svelte 5 Frontend

Compile the settings panel single-page application:

```powershell
cd src/LocalTelemetry.App/Settings/wwwroot
bun install
bun run build
cd ../../../..
```

### 2. Build Native Gaming OSD Hook (Optional)

Compile `LocalTelemetry.OsdHook.dll` with CMake for x64 Release:

```powershell
cmake -S src/LocalTelemetry.OsdHook -B src/LocalTelemetry.OsdHook/build -A x64
cmake --build src/LocalTelemetry.OsdHook/build --config Release
```

### 3. Compile Application & NuGet Binaries

`LocalTelemetry.App.csproj` automatically copies `LocalTelemetry.Notifier.exe`, embedded frontend assets from `wwwroot/dist`, `PawnIO_setup.exe`, and `Uninstall.bat`.
`.github/release/build.ps1` orchestrates the full release build, including `LocalTelemetry.Core` NuGet packaging (`dotnet pack`).

```powershell
# Framework-dependent build (requires .NET 11 Desktop Runtime, used in release pipeline)
dotnet publish src/LocalTelemetry.App/LocalTelemetry.App.csproj -c Release -r win-x64 --no-self-contained -p:PublishSingleFile=true -o ./publish/

# Self-contained build (bundles the full .NET 11 runtime)
dotnet publish src/LocalTelemetry.App/LocalTelemetry.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./publish/
```

This command outputs the deployment files to `./publish/`:

- `LocalTelemetry.exe`: Main host application.
- `LocalTelemetry.Notifier.exe`: Standalone toast notification helper.
- `LocalTelemetry.OsdHook.dll` & `LocalTelemetry_VulkanLayer.json`: Native Gaming OSD hook and Vulkan layer manifest (when built).
- `wwwroot/`: Embedded Svelte 5 frontend assets.
- `PawnIO_setup.exe`: Sensor driver installation package.
- `Uninstall.bat`: Driver and service cleanup script for portable installations.

---

## :hard-drive-download: Compiling the Inno Setup 7 Installer

LocalTelemetry uses **Inno Setup 7** to compile `LocalTelemetrySetup.exe` using [`setup.iss`](https://github.com/Nicconike/LocalTelemetry/blob/master/setup.iss):

### Installer Automation Features

- **Process Detection**: Prompts to close active `LocalTelemetry.exe` or `LocalTelemetry.Notifier.exe` processes before updating.
- **Silent Auto-Update Relaunch (`/AUTOUPDATE`)**: Supports the `/AUTOUPDATE` CLI flag (`IsAutoUpdate`) for in-app updates to relaunch `LocalTelemetry.exe` automatically after silent installation.
- **Runtime Bootstrapper**: Detects whether .NET 11 Desktop Runtime is present. If missing, downloads and installs it automatically with a progress bar.
- **Driver Provisioning**: Registers and starts the `PawnIO` service silently.
- **Scheduled Task Registration**: Uses Task Scheduler COM automation to create `LocalTelemetry Startup` with highest privileges.
- **Selective Data Cleanup**: Prompts the user during uninstallation to select whether configuration, logs, or traffic history should be deleted.

### Compiling via ISCC CLI

Compile the installer executable with the Inno Setup command-line compiler:

```powershell
& "C:\Program Files\Inno Setup 7\ISCC.exe" /DAppVersion=1.3.0 /DAppVersionInfoVersion=1.3.0.0 setup.iss
```

This compiles `LocalTelemetrySetup.exe` into the repository root.

---

## :trash-leaf: Portable Mode Cleanup (`Uninstall.bat`)

For portable installations, `Uninstall.bat` provides complete system cleanup:

1. **Auto-Elevation**: Requests administrator privileges via PowerShell `Start-Process -Verb RunAs`.
2. **Process Termination**: Stops `LocalTelemetry.exe` and `LocalTelemetry.Notifier.exe` via `taskkill /F`.
3. **Driver & Service Removal**: Stops and deletes the `PawnIO` service via `sc stop` and `sc delete`.
4. **DriverStore Purge**: Scans `pnputil.exe` for `pawnio.inf` and forces driver package deletion.
5. **Registry Cleanup**: Removes startup keys from Task Scheduler and `Run` registry keys.

---

## :package-2: Package Manager Manifests (Scoop & WinGet)

### Scoop Manifest (`bucket/localtelemetry.json`)

The repository includes a Scoop manifest at `bucket/localtelemetry.json`:

- Points to `LocalTelemetry-win-x64.zip` on GitHub Releases.
- Configures start menu shortcut generation and automated version tracking.
- Updates automatically during release workflows via `.github/release/build.ps1`.

### WinGet Manifests (`packaging/winget/`)

Multi-file Windows Package Manager (WinGet v1.28.0) manifests are maintained under `packaging/winget/`:

- `Nicconike.LocalTelemetry.yaml`: Package root metadata and schema version.
- `Nicconike.LocalTelemetry.installer.yaml`: Direct installer URL (`LocalTelemetrySetup.exe`), architecture, and SHA-256 installer hash.
- `Nicconike.LocalTelemetry.locale.en-US.yaml`: Package description, publisher details, tags, and license links.
- Updated automatically on stable releases via `.github/release/build.ps1`.
