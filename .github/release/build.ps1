param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [Parameter(Mandatory = $false)]
    [string]$Tag
)

$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true

$actualTag = if ($Tag) { $Tag } else { "v$Version" }
$repo = $env:GITHUB_REPOSITORY
if (-not $repo) { $repo = "Nicconike/LocalTelemetry" }

Write-Host "=========================================="
Write-Host "Building LocalTelemetry Release: $Version ($actualTag)"
Write-Host "=========================================="

# 1. Build Frontend
Write-Host "Building Svelte frontend assets with Bun..."
Push-Location "src/LocalTelemetry.App/Settings/wwwroot"
try {
    bun install --frozen-lockfile --ignore-scripts
    bun run build
}
finally {
    Pop-Location
}

# 2. Build Native OSD Hook (C++)
Write-Host "Building native LocalTelemetry.OsdHook.dll with CMake..."
cmake -S src/LocalTelemetry.OsdHook -B src/LocalTelemetry.OsdHook/build -A x64
cmake --build src/LocalTelemetry.OsdHook/build --config Release

# 3. Build .NET Executable
Write-Host "Compiling .NET application binary..."
$numVer = ($Version -split '-')[0]
if ($numVer.Split('.').Count -eq 3) { $numVer = "$numVer.0" }

dotnet publish src/LocalTelemetry.App/LocalTelemetry.App.csproj `
    -c Release `
    -r win-x64 `
    --no-self-contained `
    -p:PublishSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -p:MinVerVersionOverride=$Version `
    -o ./publish

Get-ChildItem -Path ./publish -Include *.pdb, *.xml -Recurse -File | Remove-Item -Force

Write-Host "Packing LocalTelemetry.Core NuGet package..."
$nupkgDir = if ($env:RUNNER_TEMP) { Join-Path $env:RUNNER_TEMP "nupkg" } else { "./nupkg" }
dotnet pack src/LocalTelemetry.Core/LocalTelemetry.Core.csproj `
    -c Release `
    -p:Version=$Version `
    -p:MinVerVersionOverride=$Version `
    -p:ContinuousIntegrationBuild=true `
    -p:PackageReleaseNotes="https://github.com/$repo/releases/tag/$actualTag" `
    -o $nupkgDir

# 3. Download PawnIO Kernel Driver Setup
Write-Host "Downloading PawnIO driver setup..."
$pawnUrl = "https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe"
Invoke-WebRequest -Uri $pawnUrl -OutFile "./publish/PawnIO_setup.exe"

# Ensure WebView2Loader.dll native interop is present in publish directory
$wv2Paths = @(
    "src/LocalTelemetry.App/bin/Release/net11.0-windows10.0.19041.0/win-x64/WebView2Loader.dll",
    "src/LocalTelemetry.App/bin/Debug/net11.0-windows10.0.19041.0/win-x64/WebView2Loader.dll"
)
foreach ($wv2 in $wv2Paths) {
    if (Test-Path $wv2) {
        Copy-Item $wv2 -Destination "./publish/WebView2Loader.dll" -Force
        $nativeDir = "./publish/runtimes/win-x64/native"
        if (-not (Test-Path $nativeDir)) { New-Item -ItemType Directory -Path $nativeDir -Force | Out-Null }
        Copy-Item $wv2 -Destination "$nativeDir/WebView2Loader.dll" -Force
        break
    }
}

# 4. Locate ISCC.exe and Compile Inno Setup Windows Installer
Write-Host "Compiling Inno Setup Windows installer with Inno Setup 7..."
$inno7Paths = @(
    "C:\Program Files\Inno Setup 7\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 7\ISCC.exe"
)
$iscc = $null
foreach ($p in $inno7Paths) {
    if (Test-Path $p) {
        $iscc = $p
        break
    }
}

if (-not $iscc -or -not (Test-Path $iscc)) {
    throw "Inno Setup 7 compiler (ISCC.exe) not found. Inno Setup 7 must be installed prior to running build.ps1."
}

Write-Host "Updating setup.iss version definitions"
$setupIssFile = "setup.iss"
if (Test-Path $setupIssFile) {
    (Get-Content $setupIssFile -Raw) `
        -replace '(?m)^#define AppVersion\s+".*"$', "#define AppVersion `"$Version`"" `
        -replace '(?m)^#define AppVersionInfoVersion\s+".*"$', "#define AppVersionInfoVersion `"$numVer`"" |
        Set-Content $setupIssFile -Encoding utf8 -NoNewline
    Write-Host "Updated $setupIssFile with version $Version ($numVer)."
}

& $iscc /DAppVersion=$Version /DAppVersionInfoVersion=$numVer setup.iss

# 5. Package Portable Zip Archive and SHA-256 Checksums
Write-Host "Packaging portable zip archive and computing checksums..."
Compress-Archive -Path ./publish/* -DestinationPath ./LocalTelemetry-win-x64.zip -Force

$hashes = Get-FileHash -Path ./LocalTelemetrySetup.exe, ./LocalTelemetry-win-x64.zip -Algorithm SHA256
$hashes | ForEach-Object { "{0}  {1}" -f $_.Hash, (Split-Path $_.Path -Leaf) } | Set-Content -Path ./checksums.txt -Encoding utf8

# Sign release artifacts with Cosign (Sigstore keyless OIDC) if available
if (Get-Command cosign -ErrorAction SilentlyContinue) {
    Write-Host "Signing release artifacts with Cosign (Sigstore keyless OIDC)..."
    & cosign sign-blob --yes --bundle ./checksums.txt.sigstore.json ./checksums.txt
    & cosign sign-blob --yes --bundle ./LocalTelemetrySetup.exe.sigstore.json ./LocalTelemetrySetup.exe
    & cosign sign-blob --yes --bundle ./LocalTelemetry-win-x64.zip.sigstore.json ./LocalTelemetry-win-x64.zip
    Write-Host "Artifact signing complete."
}
else {
    Write-Host "Cosign not detected on PATH. Skipping artifact signing."
}

$setupHash = ($hashes | Where-Object { $_.Path -like "*LocalTelemetrySetup.exe" }).Hash.ToUpperInvariant()
$zipHash = ($hashes | Where-Object { $_.Path -like "*LocalTelemetry-win-x64.zip" }).Hash.ToLowerInvariant()

if ($env:GITHUB_ENV) {
    "SETUP_HASH=$setupHash" | Out-File -FilePath $env:GITHUB_ENV -Append
    "ZIP_HASH=$zipHash" | Out-File -FilePath $env:GITHUB_ENV -Append
    "RELEASE_VERSION=$Version" | Out-File -FilePath $env:GITHUB_ENV -Append
    "RELEASE_TAG=$actualTag" | Out-File -FilePath $env:GITHUB_ENV -Append
}

$isPrerelease = $Version.Contains('-')

if (-not $isPrerelease) {
    # 6. Update Scoop Bucket Manifest
    Write-Host "Updating Scoop bucket manifest..."
    $manifestFile = "bucket/localtelemetry.json"
    if (Test-Path $manifestFile) {
        $zipUrl = "https://github.com/$repo/releases/download/$actualTag/LocalTelemetry-win-x64.zip"
        $node = [System.Text.Json.Nodes.JsonNode]::Parse((Get-Content $manifestFile -Raw))
        $node["version"] = $Version
        $node["architecture"]["64bit"]["url"] = $zipUrl
        $node["architecture"]["64bit"]["hash"] = $zipHash
        $jsonOptions = [System.Text.Json.JsonSerializerOptions]::new()
        $jsonOptions.WriteIndented = $true
        $jsonOptions.IndentSize = 4
        $node.ToJsonString($jsonOptions) | Set-Content $manifestFile -Encoding utf8
        Write-Host "Updated $manifestFile with version $Version."
    }
    else {
        Write-Warning "Manifest file $manifestFile not found."
    }

    # 7. Update WinGet Package Manifests (Multi-file v1.12.0)
    Write-Host "Updating WinGet package manifests..."
    $wingetVersionFile = "packaging/winget/Nicconike.LocalTelemetry.yaml"
    $wingetInstallerFile = "packaging/winget/Nicconike.LocalTelemetry.installer.yaml"
    $wingetLocaleFile = "packaging/winget/Nicconike.LocalTelemetry.locale.en-US.yaml"

    if (Test-Path $wingetVersionFile) {
        (Get-Content $wingetVersionFile -Raw) -replace '(?m)^PackageVersion:\s*.*$', "PackageVersion: $Version" |
            Set-Content $wingetVersionFile -Encoding utf8 -NoNewline
        Write-Host "Updated $wingetVersionFile with version $Version."
    }

    if (Test-Path $wingetInstallerFile) {
        $setupUrl = "https://github.com/$repo/releases/download/$actualTag/LocalTelemetrySetup.exe"
        (Get-Content $wingetInstallerFile -Raw) `
            -replace '(?m)^PackageVersion:\s*.*$', "PackageVersion: $Version" `
            -replace '(?m)^\s*InstallerUrl:\s*.*$', "    InstallerUrl: $setupUrl" `
            -replace '(?m)^\s*InstallerSha256:\s*.*$', "    InstallerSha256: $setupHash" |
            Set-Content $wingetInstallerFile -Encoding utf8 -NoNewline
        Write-Host "Updated $wingetInstallerFile with version $Version and hash $setupHash."
    }

    if (Test-Path $wingetLocaleFile) {
        (Get-Content $wingetLocaleFile -Raw) -replace '(?m)^PackageVersion:\s*.*$', "PackageVersion: $Version" |
            Set-Content $wingetLocaleFile -Encoding utf8 -NoNewline
        Write-Host "Updated $wingetLocaleFile with version $Version."
    }
}
else {
    Write-Host "Pre-release version detected ($Version). Skipping Scoop and WinGet package manifest updates."
}

# 8. Synchronize Package Versions (Docs and Frontend UI)
Write-Host "Synchronizing package.json versions..."
$packageFiles = @(
    "docs/package.json",
    "src/LocalTelemetry.App/Settings/wwwroot/package.json"
)
foreach ($pkgFile in $packageFiles) {
    if (Test-Path $pkgFile) {
        (Get-Content $pkgFile -Raw) -replace '(?m)^(\s*"version":\s*")[^"]*(")', "`${1}$Version`${2}" |
            Set-Content $pkgFile -Encoding utf8 -NoNewline
        Write-Host "Updated $pkgFile with version $Version."
    }
}

# 9. Update Documentation Release Versions
Write-Host "Updating documentation versions for $actualTag..."
node docs/scripts/build-versions.mjs --tag $actualTag

Write-Host "Build and packaging complete for version $Version."
