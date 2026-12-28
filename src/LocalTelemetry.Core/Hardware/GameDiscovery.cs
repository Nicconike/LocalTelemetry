using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LocalTelemetry.Core.Diagnostics;
using Microsoft.Win32;

namespace LocalTelemetry.Core.Hardware;

/// <summary>Represents a launcher-discovered game executable.</summary>
public sealed record DiscoveredGameInfo(string ProcessName, string DisplayName, string Source);

/// <summary>
/// Discovers installed games across major PC launchers (Steam, Epic, GOG, Xbox, Riot,
/// Ubisoft, EA) and Windows uninstall registry entries without hooking processes.
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class GameDiscovery
{
    private static readonly string[] ExcludedExeTokens =
    [
        "unins", "setup", "redist", "vcredist", "dxsetup", "crashhandler",
        "crashreport", "crashpad", "unitycrashhandler", "ue4prereq", "ueprereq",
        "easyanticheat", "battleye", "launcher", "updater", "dotnet", "webview",
        "vconsole", "dowser", "bootstrap", "overlay", "helper", "service", "bsvc",
        "node", "ffmpeg", "cef", "subprocess", "benchmark"
    ];

    private static readonly string[] ExcludedUninstallTokens =
    [
        "Launcher", "Client", "Redistributable", "Runtime", "DirectX", "Visual C++",
        "SDK", "Anti-Cheat", "EasyAntiCheat", "BattlEye", "Ubisoft Connect",
        "Epic Games", "Battle.net", "GOG Galaxy", "EA app", "Origin", "Riot Client"
    ];

    /// <summary>
    /// Scans all supported launchers, registry locations, and optional custom folders and returns discovered game metadata.
    /// </summary>
    public static IReadOnlyList<DiscoveredGameInfo> DiscoverInstalledGames(IEnumerable<string>? customFolders = null)
    {
        Dictionary<string, DiscoveredGameInfo> found = [with(StringComparer.OrdinalIgnoreCase)];

        DiscoverSteamGames(found);
        DiscoverEpicGames(found);
        DiscoverGogGames(found);
        DiscoverXboxGames(found);
        DiscoverRiotGames(found);
        DiscoverUbisoftGames(found);
        DiscoverEaGames(found);
        DiscoverUninstallRegistryGames(found);
        DiscoverCustomFolders(customFolders, found);

        Log.Debug($"GameDiscovery found {found.Count} installed game executables");
        return [.. found.Values.OrderBy(g => g.DisplayName, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Scans all supported launchers, registry locations, and optional custom folders and returns discovered game process names.
    /// </summary>
    public static HashSet<string> DiscoverGameProcessNames(IEnumerable<string>? customFolders = null)
    {
        return new(DiscoverInstalledGames(customFolders).Select(static g => g.ProcessName), StringComparer.OrdinalIgnoreCase);
    }

    private static void DiscoverCustomFolders(IEnumerable<string>? customFolders, Dictionary<string, DiscoveredGameInfo> found)
    {
        if (customFolders is null)
        {
            return;
        }

        foreach (string folder in customFolders)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                continue;
            }

            try
            {
                string rootName = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                AddPrimaryExecutable(folder, rootName, "Custom Folder", found);

                foreach (string subDir in Directory.EnumerateDirectories(folder))
                {
                    string displayName = Path.GetFileName(subDir);
                    AddPrimaryExecutable(subDir, displayName, "Custom Folder", found);

                    foreach (string nestedDir in Directory.EnumerateDirectories(subDir))
                    {
                        AddPrimaryExecutable(nestedDir, displayName, "Custom Folder", found);

                        foreach (string deepDir in Directory.EnumerateDirectories(nestedDir))
                        {
                            AddPrimaryExecutable(deepDir, displayName, "Custom Folder", found);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug($"GameDiscovery custom folder scan failed for '{folder}': {ex.Message}");
            }
        }
    }

    private static void DiscoverSteamGames(Dictionary<string, DiscoveredGameInfo> found)
    {
        try
        {
            string? steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;

            if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
            {
                return;
            }

            DiscoverSteamGamesFromPath(steamPath, found);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Steam game discovery skipped");
        }
    }

    internal static void DiscoverSteamGamesFromPath(string steamPath, Dictionary<string, DiscoveredGameInfo> found)
    {
        foreach (string lib in GetSteamLibraries(steamPath))
        {
            string steamApps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(steamApps))
            {
                continue;
            }

            foreach (string acfPath in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
            {
                string text = File.ReadAllText(acfPath);
                string? name = ExtractVdfValue(text, "name");
                string? installDir = ExtractVdfValue(text, "installdir");
                if (string.IsNullOrWhiteSpace(installDir))
                {
                    continue;
                }

                string fullDir = Path.Combine(steamApps, "common", installDir);
                AddPrimaryExecutable(fullDir, name ?? installDir, "Steam", found);
            }
        }
    }

    private static HashSet<string> GetSteamLibraries(string steamPath)
    {
        HashSet<string> libraries = [with(StringComparer.OrdinalIgnoreCase), steamPath];
        string vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdfPath))
        {
            return libraries;
        }

        string text = File.ReadAllText(vdfPath);
        foreach (Match m in SteamPathRegex().Matches(text))
        {
            string lib = m.Groups[1].Value.Replace(@"\\", @"\");
            if (Directory.Exists(lib))
            {
                libraries.Add(lib);
            }
        }

        return libraries;
    }

    private static void DiscoverEpicGames(Dictionary<string, DiscoveredGameInfo> found)
    {
        try
        {
            string manifestDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Manifests");
            DiscoverEpicGamesFromDir(manifestDir, found);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Epic game discovery skipped");
        }
    }

    internal static void DiscoverEpicGamesFromDir(string manifestDir, Dictionary<string, DiscoveredGameInfo> found)
    {
        if (!Directory.Exists(manifestDir))
        {
            return;
        }

        foreach (string itemPath in Directory.EnumerateFiles(manifestDir, "*.item"))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(itemPath));
            JsonElement root = doc.RootElement;
            string? installLoc = root.TryGetProperty("InstallLocation", out JsonElement il) ? il.GetString() : null;
            string? launchExe = root.TryGetProperty("LaunchExecutable", out JsonElement le) ? le.GetString() : null;
            string? displayName = root.TryGetProperty("DisplayName", out JsonElement dn) ? dn.GetString() : null;

            if (!string.IsNullOrWhiteSpace(launchExe))
            {
                string proc = Path.GetFileNameWithoutExtension(launchExe);
                if (!IsExcludedExe(proc))
                {
                    found.TryAdd(proc, new DiscoveredGameInfo(proc, displayName ?? proc, "Epic Games"));
                    continue;
                }
            }

            if (!string.IsNullOrWhiteSpace(installLoc))
            {
                AddPrimaryExecutable(installLoc, displayName ?? Path.GetFileName(installLoc), "Epic Games", found);
            }
        }
    }

    private static void DiscoverGogGames(Dictionary<string, DiscoveredGameInfo> found)
    {
        try
        {
            using RegistryKey? gogRoot = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
            if (gogRoot is null)
            {
                return;
            }

            foreach (string subName in gogRoot.GetSubKeyNames())
            {
                using RegistryKey? sub = gogRoot.OpenSubKey(subName);
                string? exe = sub?.GetValue("exe") as string;
                string? path = sub?.GetValue("path") as string;
                string? name = sub?.GetValue("gameName") as string;
                if (!string.IsNullOrWhiteSpace(exe))
                {
                    string proc = Path.GetFileNameWithoutExtension(exe);
                    if (!IsExcludedExe(proc))
                    {
                        found.TryAdd(proc, new DiscoveredGameInfo(proc, name ?? proc, "GOG"));
                    }
                }
                else if (!string.IsNullOrWhiteSpace(path))
                {
                    AddPrimaryExecutable(path, name ?? string.Empty, "GOG", found);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "GOG game discovery skipped");
        }
    }

    private static void DiscoverXboxGames(Dictionary<string, DiscoveredGameInfo> found)
    {
        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
                {
                    continue;
                }

                string xboxDir = Path.Combine(drive.RootDirectory.FullName, "XboxGames");
                if (!Directory.Exists(xboxDir))
                {
                    continue;
                }

                foreach (string gameDir in Directory.EnumerateDirectories(xboxDir))
                {
                    string contentDir = Path.Combine(gameDir, "Content");
                    string scanDir = Directory.Exists(contentDir) ? contentDir : gameDir;
                    AddPrimaryExecutable(scanDir, Path.GetFileName(gameDir), "Xbox", found);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Xbox game discovery skipped");
        }
    }

    private static void DiscoverRiotGames(Dictionary<string, DiscoveredGameInfo> found)
    {
        try
        {
            string riotDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Riot Games", "Metadata");
            DiscoverRiotGamesFromDir(riotDir, found);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Riot game discovery skipped");
        }
    }

    internal static void DiscoverRiotGamesFromDir(string riotDir, Dictionary<string, DiscoveredGameInfo> found)
    {
        if (!Directory.Exists(riotDir))
        {
            return;
        }

        foreach (string yamlPath in Directory.EnumerateFiles(riotDir, "*.product_settings.yaml", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(yamlPath);
            Match m = RiotInstallRegex().Match(text);
            if (m.Success)
            {
                string dir = m.Groups[1].Value.Trim().Trim('"');
                AddPrimaryExecutable(dir, Path.GetFileName(dir), "Riot", found);
            }
        }
    }

    private static void DiscoverUbisoftGames(Dictionary<string, DiscoveredGameInfo> found)
    {
        try
        {
            using RegistryKey? ubiRoot = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs");
            if (ubiRoot is null)
            {
                return;
            }

            foreach (string subName in ubiRoot.GetSubKeyNames())
            {
                using RegistryKey? sub = ubiRoot.OpenSubKey(subName);
                if (sub?.GetValue("InstallDir") is string dir)
                {
                    AddPrimaryExecutable(dir, Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)), "Ubisoft", found);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Ubisoft game discovery skipped");
        }
    }

    private static void DiscoverEaGames(Dictionary<string, DiscoveredGameInfo> found)
    {
        try
        {
            string eaDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "EA Desktop", "InstallData");
            DiscoverEaGamesFromDir(eaDir, found);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "EA game discovery skipped");
        }
    }

    internal static void DiscoverEaGamesFromDir(string eaDir, Dictionary<string, DiscoveredGameInfo> found)
    {
        if (!Directory.Exists(eaDir))
        {
            return;
        }

        foreach (string xmlPath in Directory.EnumerateFiles(eaDir, "installerdata.xml", SearchOption.AllDirectories))
        {
            XDocument doc = XDocument.Load(xmlPath);
            string? dir = doc.Descendants("installDir").FirstOrDefault()?.Value;
            if (!string.IsNullOrWhiteSpace(dir))
            {
                AddPrimaryExecutable(dir, Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)), "EA", found);
            }
        }
    }

    private static void DiscoverUninstallRegistryGames(Dictionary<string, DiscoveredGameInfo> found)
    {
        string[] uninstallRoots =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        ];

        foreach (string rootPath in uninstallRoots)
        {
            try
            {
                using RegistryKey? root = Registry.LocalMachine.OpenSubKey(rootPath);
                if (root is null)
                {
                    continue;
                }

                foreach (string subName in root.GetSubKeyNames())
                {
                    using RegistryKey? sub = root.OpenSubKey(subName);
                    if (sub is null)
                    {
                        continue;
                    }

                    string? displayName = sub.GetValue("DisplayName") as string;
                    string? installLoc = sub.GetValue("InstallLocation") as string;
                    if (string.IsNullOrWhiteSpace(displayName) || string.IsNullOrWhiteSpace(installLoc))
                    {
                        continue;
                    }

                    if (ExcludedUninstallTokens.Any(t => displayName.Contains(t, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    if (installLoc.Contains(@"\SteamApps\common\", StringComparison.OrdinalIgnoreCase) ||
                        installLoc.Contains(@"\Epic Games\", StringComparison.OrdinalIgnoreCase) ||
                        installLoc.Contains(@"\GOG Galaxy\Games\", StringComparison.OrdinalIgnoreCase))
                    {
                        AddPrimaryExecutable(installLoc, displayName, "Registry", found);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, $"Uninstall registry scan skipped for {rootPath}");
            }
        }
    }

    internal static void AddPrimaryExecutable(string directory, string title, string source, Dictionary<string, DiscoveredGameInfo> found)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return;
        }

        try
        {
            List<FileInfo> candidates = [];
            foreach (string exePath in Directory.EnumerateFiles(directory, "*.exe", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileNameWithoutExtension(exePath);
                if (!IsExcludedExe(name))
                {
                    candidates.Add(new FileInfo(exePath));
                }
            }

            if (candidates.Count == 0)
            {
                foreach (string sub in Directory.EnumerateDirectories(directory))
                {
                    string subName = Path.GetFileName(sub);
                    if (!subName.Equals("bin", StringComparison.OrdinalIgnoreCase) &&
                        !subName.Equals("binaries", StringComparison.OrdinalIgnoreCase) &&
                        !subName.Equals("game", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    foreach (string exePath in Directory.EnumerateFiles(sub, "*.exe", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileNameWithoutExtension(exePath);
                        if (!IsExcludedExe(name))
                        {
                            candidates.Add(new FileInfo(exePath));
                        }
                    }
                }
            }

            if (candidates.Count == 0)
            {
                return;
            }

            FileInfo best = candidates
                .OrderByDescending(f => !string.IsNullOrWhiteSpace(title) &&
                    Path.GetFileNameWithoutExtension(f.Name).Contains(title.Split(' ')[0], StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(f => f.Length)
                .First();

            string procName = Path.GetFileNameWithoutExtension(best.Name);
            string display = string.IsNullOrWhiteSpace(title) ? procName : title;
            found.TryAdd(procName, new DiscoveredGameInfo(procName, display, source));
        }
        catch (Exception ex)
        {
            Log.Debug(ex, $"Skipping executable scan in '{directory}'");
        }
    }

    internal static bool IsExcludedExe(string processName)
    {
        return string.IsNullOrWhiteSpace(processName) ||
            ExcludedExeTokens.Any(tok => processName.Contains(tok, StringComparison.OrdinalIgnoreCase));
    }

    private static string? ExtractVdfValue(string vdfText, string key)
    {
        Match m = Regex.Match(vdfText, $"\"{Regex.Escape(key)}\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200));
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex SteamPathRegex();

    [GeneratedRegex(@"product_install_full_path:\s*(.+)")]
    private static partial Regex RiotInstallRegex();
}