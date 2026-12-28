namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Classifies whether a foreground process is an active game using launcher-discovered
/// game executables, built-in non-game exclusions, user rules, and fullscreen heuristics.
/// </summary>
public sealed class GameDetector
{
    private static readonly HashSet<string> BuiltInIgnoredProcesses =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "explorer", "dwm", "ShellExperienceHost", "StartMenuExperienceHost",
        "SearchHost", "ApplicationFrameHost", "LocalTelemetry", "Taskmgr",
        "steam", "steamwebhelper", "epicgameslauncher", "epicwebhelper", "epiconlineservices",
        "riotclientservices", "riotclientux", "riotclientcrashhandler",
        "upc", "ubisoftconnect", "ubisoftgamelauncher", "ubisoftgamelauncher64", "uplaywebcore", "uplayservice",
        "eadesktop", "eabackgroundservice", "eacefsubprocess", "origin",
        "battle.net", "agent", "gog galaxy", "galaxyclient", "galaxyclientservice",
        "xboxapp", "gamingservices", "rockstarlauncher", "socialclubhelper",
        "discord", "devenv", "code", "antigravity", "cursor", "windsurf", "zed", "rider64", "idea64", "sublime_text", "notepad++", "crashpad_handler", "vconsole2", "dowser",
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi",
        "obs64", "obs32", "vlc", "mpv", "spotify", "windowsterminal", "pwsh", "cmd",
        "nvcontainer", "nvidia overlay", "nvidia app", "geforceexperience",
        "msedgewebview2", "webview2", "electron",
        "radeonsoftware", "amdrsserv", "wallpaper32", "wallpaper64", "photoshop", "blender",
        "legionspace", "lenovovantage", "armourycrate", "msicenter", "dragoncenter",
        "omencommandcenter", "icue", "lghub", "razercentral", "razersynapse",
        "systemsettings", "snippingtool", "screenclippinghost", "phoneexperiencehost",
    ];

    private static readonly string[] NonGameExecutableTokens =
    [
        "webhelper", "crashhandler", "crashpad", "cef", "subprocess", "updater",
        "launcher", "service", "helper", "overlay", "bootstrap", "prereq", "redist", "unins"
    ];

    private readonly Lock _syncLock = new();
    private HashSet<string> _discoveredGames = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Updates the cached set of launcher-discovered game process names.</summary>
    public void UpdateDiscoveredGames(IEnumerable<string> processNames)
    {
        lock (_syncLock)
        {
            _discoveredGames = new HashSet<string>(processNames, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Determines whether the foreground process should trigger the On-Screen Display (OSD).
    /// </summary>
    public bool IsGameProcess(
        string processName,
        bool isPresentingFrames,
        bool autoDetectInstalledGames,
        bool detectFullscreen3DApps,
        IEnumerable<string> includedProcesses,
        IEnumerable<string> excludedProcesses)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        string normalized = Path.GetFileNameWithoutExtension(processName.Trim());
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        if (excludedProcesses.Any(excluded =>
            string.Equals(Path.GetFileNameWithoutExtension(excluded.Trim()), normalized, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (includedProcesses.Any(included =>
            string.Equals(Path.GetFileNameWithoutExtension(included.Trim()), normalized, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (BuiltInIgnoredProcesses.Contains(normalized) ||
            NonGameExecutableTokens.Any(tok => normalized.Contains(tok, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (autoDetectInstalledGames)
        {
            lock (_syncLock)
            {
                if (_discoveredGames.Contains(normalized))
                {
                    return true;
                }
            }
        }

        return detectFullscreen3DApps && isPresentingFrames;
    }
}