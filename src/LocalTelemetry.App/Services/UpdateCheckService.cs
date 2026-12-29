using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.App.Services;

/// <summary>
/// Progress state reported during an in-app update download and verification.
/// </summary>
public sealed record UpdateDownloadProgress(
    string State,
    long BytesDownloaded,
    long? TotalBytes,
    int Percent,
    string? ErrorMessage = null);

/// <summary>
/// Checks GitHub Releases API for new application updates and downloads verified packages.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class UpdateCheckService(AppSettings cfg, HttpClient? httpClient = null)
{
    private readonly AppSettings _cfg = cfg;
    private readonly HttpClient _httpClient = httpClient ?? CreateDefaultHttpClient(TimeSpan.FromSeconds(8));
    private readonly HttpClient _downloadClient = httpClient ?? CreateDefaultHttpClient(TimeSpan.FromMinutes(10));
    private const string RepositoryPath = "Nicconike/LocalTelemetry";
    private const string InstallerAssetName = "LocalTelemetrySetup.exe";
    private const string PortableZipAssetName = "LocalTelemetry-win-x64.zip";
    private const string ChecksumsAssetName = "checksums.txt";
    private const string OfficialDownloadPrefix = $"https://github.com/{RepositoryPath}/releases/download/";
    private static readonly string GitHubReleasesUrl = $"https://api.github.com/repos/{RepositoryPath}/releases?per_page=3";
    private static readonly string GitHubReleasesWebUrl = $"https://github.com/{RepositoryPath}/releases";

    private static HttpClient CreateDefaultHttpClient(TimeSpan timeout)
    {
        HttpClient client = new()
        {
            Timeout = timeout
        };
        client.DefaultRequestHeaders.Add("User-Agent", "LocalTelemetry-App");
        client.DefaultRequestHeaders.Add("Accept", "application/vnd.github.v3+json");
        return client;
    }

    /// <summary>
    /// Evaluates whether a background update check is due based on configured frequency.
    /// </summary>
    public bool IsCheckDue()
    {
        string freq = _cfg.Updates.CheckFrequency?.ToLowerInvariant() ?? "weekly";
        if (freq == "manual")
        {
            return false;
        }

        DateTime last = _cfg.Updates.LastCheckUtc;
        if (last == DateTime.MinValue)
        {
            return true;
        }

        TimeSpan elapsed = DateTime.UtcNow - last;
        return freq switch
        {
            "monthly" => elapsed.TotalDays >= 30,
            _ => elapsed.TotalDays >= 7, // Default: weekly
        };
    }

    /// <summary>
    /// Checks GitHub for available releases and returns an <see cref="UpdateCheckResult"/>.
    /// </summary>
    /// <param name="force">If true, ignores frequency cache timers.</param>
    public async Task<UpdateCheckResult> CheckForUpdatesAsync(bool force = false)
    {
        string currentVer = GetCurrentVersionString();

        if (force)
        {
            Log.Info($"Manual update check requested by user (Current: v{currentVer})");
        }
        else
        {
            Log.Debug($"Background update check initiating (Current: v{currentVer})");
        }

        if (!force && !IsCheckDue())
        {
            Log.Debug("Background update check skipped (interval not due)");
            return new UpdateCheckResult
            {
                IsUpdateAvailable = false,
                CurrentVersion = currentVer,
                LatestVersion = currentVer,
                ErrorMessage = null
            };
        }

        try
        {
            _cfg.Updates.LastCheckUtc = DateTime.UtcNow;
            _cfg.Save();

            using HttpResponseMessage response = await _httpClient.GetAsync(GitHubReleasesUrl).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                string statusMsg = $"GitHub API returned HTTP {(int)response.StatusCode} ({response.StatusCode})";
                Log.Warn(statusMsg);
                return new UpdateCheckResult
                {
                    IsUpdateAvailable = false,
                    CurrentVersion = currentVer,
                    ErrorMessage = statusMsg
                };
            }

            List<GitHubReleaseDto>? releases = await response.Content.ReadFromJsonAsync<List<GitHubReleaseDto>>().ConfigureAwait(false);
            if (releases is null || releases.Count == 0)
            {
                Log.Warn("No releases found on GitHub repository");
                return new UpdateCheckResult
                {
                    IsUpdateAvailable = false,
                    CurrentVersion = currentVer,
                    ErrorMessage = "No releases found"
                };
            }

            bool includePrereleases = _cfg.Updates.IncludePrereleases;
            GitHubReleaseDto? targetRelease = includePrereleases
                ? releases.FirstOrDefault(r => !r.Draft)
                : releases.FirstOrDefault(r => !r.Draft && !r.Prerelease);

            if (targetRelease is null)
            {
                string desc = includePrereleases ? "No release version found" : "No stable release found";
                Log.Warn($"{desc} (Include Prereleases: {includePrereleases})");
                return new UpdateCheckResult
                {
                    IsUpdateAvailable = false,
                    CurrentVersion = currentVer,
                    ErrorMessage = desc
                };
            }

            if (string.IsNullOrWhiteSpace(targetRelease.TagName))
            {
                Log.Warn("No release version found on target release");
                return new UpdateCheckResult
                {
                    IsUpdateAvailable = false,
                    CurrentVersion = currentVer,
                    ErrorMessage = "No release version found"
                };
            }

            string latestVer = targetRelease.TagName.TrimStart('v', 'V');
            bool isNewer = IsVersionNewer(currentVer, latestVer);
            GitHubAssetDto? installerAsset = FindAsset(targetRelease.Assets, InstallerAssetName);
            GitHubAssetDto? portableAsset = FindAsset(targetRelease.Assets, PortableZipAssetName);
            GitHubAssetDto? checksumsAsset = FindAsset(targetRelease.Assets, ChecksumsAssetName);

            Log.Info($"Update check completed: Current=v{currentVer}, Latest=v{latestVer}, Update Available: {isNewer}, Pre-release: {targetRelease.Prerelease}");

            return new UpdateCheckResult
            {
                IsUpdateAvailable = isNewer,
                IsPrerelease = targetRelease.Prerelease,
                CurrentVersion = currentVer,
                LatestVersion = latestVer,
                ReleaseUrl = targetRelease.HtmlUrl ?? GitHubReleasesWebUrl,
                ReleaseNotes = targetRelease.Body ?? string.Empty,
                PublishedAt = targetRelease.PublishedAt ?? string.Empty,
                InstallerUrl = FilterOfficialUrl(installerAsset?.BrowserDownloadUrl),
                InstallerSize = installerAsset?.Size ?? 0,
                PortableZipUrl = FilterOfficialUrl(portableAsset?.BrowserDownloadUrl),
                PortableZipSize = portableAsset?.Size ?? 0,
                ChecksumsUrl = FilterOfficialUrl(checksumsAsset?.BrowserDownloadUrl),
                ErrorMessage = null
            };
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Request failed due to network or deserialization exception");
            return new UpdateCheckResult
            {
                IsUpdateAvailable = false,
                CurrentVersion = currentVer,
                ErrorMessage = "Could not connect to GitHub."
            };
        }
    }

    /// <summary>
    /// Gets current running assembly version string.
    /// </summary>
    public static string GetCurrentVersionString()
    {
        Assembly asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        AssemblyInformationalVersionAttribute? infoAttr = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        string ver = infoAttr?.InformationalVersion ?? asm.GetName().Version?.ToString() ?? "0.1.0";

        // Strip commit hash suffix e.g. "0.1.0+a3f910b" -> "0.1.0"
        int plusIdx = ver.IndexOf('+');
        if (plusIdx > 0)
        {
            ver = ver[..plusIdx];
        }

        return ver.TrimStart('v', 'V');
    }

    /// <summary>
    /// Checks whether the specified version or current application version is a pre-release or beta build.
    /// </summary>
    /// <param name="version">Optional version string to evaluate. If null, evaluates the current running assembly.</param>
    /// <returns>True if the version represents a pre-release or beta build; otherwise, false.</returns>
    public static bool IsPrereleaseVersion(string? version = null)
    {
        string ver = version ?? GetCurrentVersionString();
        return TryParseSemVer(ver, out ParsedSemVer parsed) ? parsed.Prerelease is not null : ver.Contains('-');
    }

    /// <summary>
    /// Robust version comparison logic supporting Semantic Versioning 2.0 &amp; standard System.Version.
    /// </summary>
    public static bool IsVersionNewer(string currentVerStr, string latestVerStr)
    {
        if (TryParseSemVer(currentVerStr, out ParsedSemVer currentVer) &&
            TryParseSemVer(latestVerStr, out ParsedSemVer latestVer))
        {
            return CompareSemVer(latestVer, currentVer) > 0;
        }

        string cleanCurrent = CleanVersionForParsing(currentVerStr);
        string cleanLatest = CleanVersionForParsing(latestVerStr);

        return Version.TryParse(cleanCurrent, out Version? cVer) &&
            Version.TryParse(cleanLatest, out Version? lVer)
            ? lVer > cVer
            : string.Compare(latestVerStr, currentVerStr, StringComparison.OrdinalIgnoreCase) > 0;
    }

    private readonly record struct ParsedSemVer(int Major, int Minor, int Patch, string? Prerelease);

    private static bool TryParseSemVer(string ver, out ParsedSemVer parsed)
    {
        parsed = default;
        ver = ver.Trim().TrimStart('v', 'V');

        int plusIdx = ver.IndexOf('+');
        if (plusIdx >= 0)
        {
            ver = ver[..plusIdx];
        }

        if (string.IsNullOrWhiteSpace(ver))
        {
            return false;
        }

        string? prerelease = null;
        int dashIdx = ver.IndexOf('-');
        if (dashIdx >= 0)
        {
            prerelease = ver[(dashIdx + 1)..];
            ver = ver[..dashIdx];
        }

        string[] parts = ver.Split('.');
        if (parts.Length is < 2 or > 4)
        {
            return false;
        }

        if (!int.TryParse(parts[0], out int major) ||
            !int.TryParse(parts[1], out int minor))
        {
            return false;
        }

        int patch = 0;
        if (parts.Length >= 3 && !int.TryParse(parts[2], out patch))
        {
            return false;
        }

        parsed = new ParsedSemVer(major, minor, patch, prerelease);
        return true;
    }

    private static int CompareSemVer(ParsedSemVer a, ParsedSemVer b)
    {
        if (a.Major != b.Major)
        {
            return a.Major.CompareTo(b.Major);
        }

        if (a.Minor != b.Minor)
        {
            return a.Minor.CompareTo(b.Minor);
        }

        if (a.Patch != b.Patch)
        {
            return a.Patch.CompareTo(b.Patch);
        }

        // A stable release without a prerelease has higher precedence than a prerelease build
        return (a.Prerelease, b.Prerelease) switch
        {
            (null, not null) => 1,
            (not null, null) => -1,
            (null, null) => 0,
            (string ap, string bp) => ComparePrereleaseSegments(ap, bp),
        };
    }

    private static int ComparePrereleaseSegments(string aPrerelease, string bPrerelease)
    {
        string[] aParts = aPrerelease.Split('.');
        string[] bParts = bPrerelease.Split('.');
        int minLen = Math.Min(aParts.Length, bParts.Length);

        for (int i = 0; i < minLen; i++)
        {
            int cmp = CompareIdentifier(aParts[i], bParts[i]);
            if (cmp != 0)
            {
                return cmp;
            }
        }

        return aParts.Length.CompareTo(bParts.Length);
    }

    private static int CompareIdentifier(string aPart, string bPart)
    {
        bool aIsNum = int.TryParse(aPart, out int aNum);
        bool bIsNum = int.TryParse(bPart, out int bNum);

        if (aIsNum && bIsNum)
        {
            return aNum.CompareTo(bNum);
        }

        if (aIsNum)
        {
            return -1; // Numeric identifiers have lower precedence than non-numeric
        }

        return bIsNum ? 1 : string.Compare(aPart, bPart, StringComparison.OrdinalIgnoreCase);
    }

    private static string CleanVersionForParsing(string ver)
    {
        ver = ver.TrimStart('v', 'V');
        int dashIdx = ver.IndexOf('-');
        if (dashIdx > 0)
        {
            ver = ver[..dashIdx];
        }

        int plusIdx = ver.IndexOf('+');
        if (plusIdx > 0)
        {
            ver = ver[..plusIdx];
        }

        return ver;
    }

    private sealed record GitHubReleaseDto
    {
        [JsonPropertyName("tag_name")]
        public string TagName { get; init; } = string.Empty;

        [JsonPropertyName("html_url")]
        public string HtmlUrl { get; init; } = string.Empty;

        [JsonPropertyName("body")]
        public string Body { get; init; } = string.Empty;

        [JsonPropertyName("published_at")]
        public string PublishedAt { get; init; } = string.Empty;

        [JsonPropertyName("prerelease")]
        public bool Prerelease { get; init; }

        [JsonPropertyName("draft")]
        public bool Draft { get; init; }

        [JsonPropertyName("assets")]
        public List<GitHubAssetDto>? Assets { get; init; }
    }

    private sealed record GitHubAssetDto
    {
        [JsonPropertyName("name")]
        public string Name { get; init; } = string.Empty;

        [JsonPropertyName("browser_download_url")]
        public string BrowserDownloadUrl { get; init; } = string.Empty;

        [JsonPropertyName("size")]
        public long Size { get; init; }
    }

    /// <summary>
    /// Returns true if the application appears to be installed via Inno Setup.
    /// </summary>
    public static bool IsInstalledViaInnoSetup(string? baseDirectory = null)
    {
        string dir = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
        return File.Exists(Path.Combine(dir, "unins000.exe"));
    }

    /// <summary>
    /// Validates that a download URL belongs to the official GitHub Releases repository.
    /// </summary>
    public static bool IsOfficialReleaseDownloadUrl(string? url)
    {
        return !string.IsNullOrWhiteSpace(url)
            && url.StartsWith(OfficialDownloadPrefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Parses a SHA-256 checksums.txt file and returns the expected lowercase hex hash for the given filename.
    /// </summary>
    public static string? ParseExpectedSha256(string checksumsContent, string fileName)
    {
        if (string.IsNullOrWhiteSpace(checksumsContent) || string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        string[] lines = checksumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            int spaceIdx = line.IndexOfAny([' ', '\t']);
            if (spaceIdx <= 0)
            {
                continue;
            }

            string hash = line[..spaceIdx].Trim();
            string name = line[spaceIdx..].Trim().TrimStart('*');
            string baseName = Path.GetFileName(name);
            if (string.Equals(baseName, fileName, StringComparison.OrdinalIgnoreCase) && hash.Length == 64)
            {
                return hash.ToLowerInvariant();
            }
        }

        return null;
    }

    /// <summary>
    /// Downloads an update asset to a temporary directory and verifies its SHA-256 checksum if available.
    /// </summary>
    public async Task<string> DownloadAndVerifyUpdateAsync(
        string downloadUrl,
        string? checksumsUrl,
        string fileName,
        IProgress<UpdateDownloadProgress>? progress = null,
        string? destinationDirectory = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsOfficialReleaseDownloadUrl(downloadUrl))
        {
            throw new InvalidOperationException("Untrusted update download URL.");
        }

        if (!string.IsNullOrWhiteSpace(checksumsUrl) && !IsOfficialReleaseDownloadUrl(checksumsUrl))
        {
            throw new InvalidOperationException("Untrusted checksums URL.");
        }

        string safeFileName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeFileName))
        {
            throw new ArgumentException("Invalid asset filename.", nameof(fileName));
        }

        string targetDir = string.IsNullOrWhiteSpace(destinationDirectory)
            ? Path.Combine(Path.GetTempPath(), "LocalTelemetryUpdate")
            : destinationDirectory;
        Directory.CreateDirectory(targetDir);

        string targetPath = Path.Combine(targetDir, safeFileName);
        string tempPartPath = targetPath + ".part";

        try
        {
            await DownloadFileWithProgressAsync(downloadUrl, tempPartPath, progress, cancellationToken).ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(checksumsUrl))
            {
                progress?.Report(new UpdateDownloadProgress("verifying", 0, null, 100));
                await VerifyDownloadedFileHashAsync(tempPartPath, checksumsUrl, safeFileName, cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPartPath, targetPath, overwrite: true);
            Log.Info($"Update package downloaded and verified: {targetPath}");
            return targetPath;
        }
        catch
        {
            TryDeleteFile(tempPartPath);
            throw;
        }
    }

    /// <summary>
    /// Builds a <see cref="ProcessStartInfo"/> to run the Inno Setup installer silently and relaunch the app.
    /// </summary>
    public static ProcessStartInfo BuildInstallerStartInfo(string installerPath)
    {
        return new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/SP- /SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /AUTOUPDATE",
            UseShellExecute = true,
            Verb = "runas"
        };
    }

    /// <summary>
    /// Writes a PowerShell helper script and returns a <see cref="ProcessStartInfo"/> to update a portable installation.
    /// </summary>
    public static ProcessStartInfo BuildPortableUpdaterStartInfo(
        string zipPath,
        string targetDirectory,
        int currentProcessId,
        string? updateTempDir = null)
    {
        string tempDir = string.IsNullOrWhiteSpace(updateTempDir)
            ? Path.Combine(Path.GetTempPath(), "LocalTelemetryUpdate")
            : updateTempDir;
        Directory.CreateDirectory(tempDir);

        string scriptPath = Path.Combine(tempDir, "apply_portable_update.ps1");
        string stagingDir = Path.Combine(tempDir, "staging").Replace("'", "''");
        string escapedZip = zipPath.Replace("'", "''");
        string escapedTarget = targetDirectory.TrimEnd('\\', '/').Replace("'", "''");
        string exePath = Path.Combine(targetDirectory, "LocalTelemetry.exe").Replace("'", "''");

        string script = $$"""
            $ErrorActionPreference = 'Stop'
            $pidToWait = {{currentProcessId}}
            for ($i = 0; $i -lt 30; $i++) {
                if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) { break }
                Start-Sleep -Milliseconds 500
            }
            # Stop main tray/overlay and notifier processes so no binaries or wwwroot files remain locked
            foreach ($procName in @('LocalTelemetry', 'LocalTelemetry.Notifier')) {
                Get-Process -Name $procName -ErrorAction SilentlyContinue | ForEach-Object {
                    try {
                        if (-not $_.CloseMainWindow()) { $_ | Stop-Process -Force -ErrorAction SilentlyContinue }
                    } catch {
                        $_ | Stop-Process -Force -ErrorAction SilentlyContinue
                    }
                }
            }
            for ($i = 0; $i -lt 20; $i++) {
                $remaining = @(Get-Process -Name 'LocalTelemetry', 'LocalTelemetry.Notifier' -ErrorAction SilentlyContinue)
                if ($remaining.Count -eq 0) { break }
                if ($i -eq 10) {
                    $remaining | Stop-Process -Force -ErrorAction SilentlyContinue
                }
                Start-Sleep -Milliseconds 250
            }
            if (Test-Path '{{stagingDir}}') {
                Remove-Item -LiteralPath '{{stagingDir}}' -Recurse -Force
            }
            Expand-Archive -LiteralPath '{{escapedZip}}' -DestinationPath '{{stagingDir}}' -Force
            Copy-Item -Path (Join-Path '{{stagingDir}}' '*') -Destination '{{escapedTarget}}' -Recurse -Force
            Remove-Item -LiteralPath '{{stagingDir}}' -Recurse -Force -ErrorAction SilentlyContinue
            if (Test-Path '{{exePath}}') {
                Start-Process -FilePath '{{exePath}}' -WorkingDirectory '{{escapedTarget}}'
            }
            """;

        File.WriteAllText(scriptPath, script);

        string powerShellExe = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            @"WindowsPowerShell\v1.0\powershell.exe");

        return new ProcessStartInfo
        {
            FileName = powerShellExe,
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        };
    }

    private async Task DownloadFileWithProgressAsync(
        string downloadUrl,
        string tempPartPath,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await _downloadClient
            .GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        long? totalBytes = response.Content.Headers.ContentLength;
        await using Stream contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using FileStream fileStream = new(tempPartPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

        byte[] buffer = new byte[81920];
        long totalRead = 0;
        int lastReportedPct = -1;
        long lastReportTicks = Environment.TickCount64;

        progress?.Report(new UpdateDownloadProgress("downloading", 0, totalBytes, 0));

        int bytesRead;
        while ((bytesRead = await contentStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
            totalRead += bytesRead;

            int pct = totalBytes is > 0
                ? (int)Math.Clamp(totalRead * 100L / totalBytes.Value, 0, 100)
                : 0;
            long nowTicks = Environment.TickCount64;
            if (pct != lastReportedPct || nowTicks - lastReportTicks >= 120)
            {
                lastReportedPct = pct;
                lastReportTicks = nowTicks;
                progress?.Report(new UpdateDownloadProgress("downloading", totalRead, totalBytes, pct));
            }
        }

        progress?.Report(new UpdateDownloadProgress("downloading", totalRead, totalBytes, 100));
    }

    private async Task VerifyDownloadedFileHashAsync(
        string filePath,
        string checksumsUrl,
        string assetFileName,
        CancellationToken cancellationToken)
    {
        string checksumsText = await _downloadClient.GetStringAsync(checksumsUrl, cancellationToken).ConfigureAwait(false);
        string? expectedHash = ParseExpectedSha256(checksumsText, assetFileName);
        if (string.IsNullOrEmpty(expectedHash))
        {
            throw new InvalidDataException($"SHA-256 checksum for '{assetFileName}' was not found in checksums.txt.");
        }

        await using FileStream fs = new(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        byte[] hashBytes = await SHA256.HashDataAsync(fs, cancellationToken).ConfigureAwait(false);
        string actualHash = Convert.ToHexStringLower(hashBytes);

        if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"SHA-256 verification failed for '{assetFileName}'.");
        }
    }

    private static GitHubAssetDto? FindAsset(List<GitHubAssetDto>? assets, string assetName)
    {
        return assets?.FirstOrDefault(a => string.Equals(a.Name, assetName, StringComparison.OrdinalIgnoreCase));
    }

    private static string FilterOfficialUrl(string? url)
    {
        return IsOfficialReleaseDownloadUrl(url) ? url! : string.Empty;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException ex)
        {
            Log.Debug(ex, $"Failed to clean up temporary update file: {path}");
        }
    }
}