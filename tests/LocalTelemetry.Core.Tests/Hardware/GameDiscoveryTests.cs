using LocalTelemetry.Core.Hardware;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public sealed class GameDiscoveryTests
{
    [Fact]
    public void DiscoverInstalledGames_ScansCustomFoldersAndFiltersExcludedExes()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "LocalTelemetry_GameDisc_" + Guid.NewGuid().ToString("N"));
        try
        {
            string gameDir = Path.Combine(tempRoot, "MyAwesomeGame");
            string nestedDir = Path.Combine(gameDir, "Binaries", "Win64");
            Directory.CreateDirectory(nestedDir);

            // Large game exe vs excluded helper/uninstaller
            byte[] dummyExe = new byte[4096];
            File.WriteAllBytes(Path.Combine(nestedDir, "MyAwesomeGame-Win64-Shipping.exe"), dummyExe);
            File.WriteAllBytes(Path.Combine(gameDir, "unins000.exe"), new byte[8192]);
            File.WriteAllBytes(Path.Combine(gameDir, "CrashReportClient.exe"), new byte[8192]);

            string missingDir = Path.Combine(tempRoot, "DoesNotExist");

            IReadOnlyList<DiscoveredGameInfo> discovered = GameDiscovery.DiscoverInstalledGames([tempRoot, missingDir, "   "]);
            HashSet<string> names = GameDiscovery.DiscoverGameProcessNames([tempRoot]);

            Assert.Contains(discovered, g => g.ProcessName.Equals("MyAwesomeGame-Win64-Shipping", StringComparison.OrdinalIgnoreCase) && g.Source == "Custom Folder");
            Assert.DoesNotContain(discovered, g => g.ProcessName.Equals("unins000", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(discovered, g => g.ProcessName.Equals("CrashReportClient", StringComparison.OrdinalIgnoreCase));
            Assert.Contains("MyAwesomeGame-Win64-Shipping", names);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void DiscoverLauncherHelpers_ParseSteamEpicRiotAndEaManifests()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "LocalTelemetry_Launchers_" + Guid.NewGuid().ToString("N"));
        try
        {
            // Steam: libraryfolders.vdf + appmanifest_730.acf
            string steamRoot = Path.Combine(tempRoot, "Steam");
            string steamApps = Path.Combine(steamRoot, "steamapps");
            string cs2Dir = Path.Combine(steamApps, "common", "Counter-Strike Global Offensive", "game");
            Directory.CreateDirectory(cs2Dir);
            File.WriteAllBytes(Path.Combine(cs2Dir, "cs2.exe"), new byte[1024]);
            File.WriteAllText(Path.Combine(steamApps, "libraryfolders.vdf"), $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{steamRoot.Replace("\\", "\\\\")}\" }} }}");
            File.WriteAllText(Path.Combine(steamApps, "appmanifest_730.acf"), "\"AppState\" { \"name\" \"Counter-Strike 2\" \"installdir\" \"Counter-Strike Global Offensive\" }");

            // Epic: .item manifest with LaunchExecutable + one with InstallLocation fallback
            string epicDir = Path.Combine(tempRoot, "EpicManifests");
            string epicGameDir = Path.Combine(tempRoot, "EpicFallbackGame");
            Directory.CreateDirectory(epicDir);
            Directory.CreateDirectory(epicGameDir);
            File.WriteAllBytes(Path.Combine(epicGameDir, "FallbackGame.exe"), new byte[1024]);
            File.WriteAllText(Path.Combine(epicDir, "game1.item"), "{\"DisplayName\":\"Rocket League\",\"LaunchExecutable\":\"Binaries/RocketLeague.exe\",\"InstallLocation\":\"\"}");
            File.WriteAllText(Path.Combine(epicDir, "game2.item"), $"{{\"DisplayName\":\"Fallback Game\",\"LaunchExecutable\":\"\",\"InstallLocation\":\"{epicGameDir.Replace("\\", "\\\\")}\"}}");

            // Riot: product_settings.yaml
            string riotDir = Path.Combine(tempRoot, "RiotMetadata");
            string riotGameDir = Path.Combine(tempRoot, "VALORANT");
            Directory.CreateDirectory(riotDir);
            Directory.CreateDirectory(riotGameDir);
            File.WriteAllBytes(Path.Combine(riotGameDir, "VALORANT.exe"), new byte[1024]);
            File.WriteAllText(Path.Combine(riotDir, "val.product_settings.yaml"), $"product_install_full_path: \"{riotGameDir}\"");

            // EA: installerdata.xml
            string eaDir = Path.Combine(tempRoot, "EaInstallData");
            string eaGameDir = Path.Combine(tempRoot, "Apex Legends");
            Directory.CreateDirectory(eaDir);
            Directory.CreateDirectory(eaGameDir);
            File.WriteAllBytes(Path.Combine(eaGameDir, "r5apex.exe"), new byte[1024]);
            File.WriteAllText(Path.Combine(eaDir, "installerdata.xml"), $"<DiPManifest><installDir>{eaGameDir}</installDir></DiPManifest>");

            Dictionary<string, DiscoveredGameInfo> found = [with(StringComparer.OrdinalIgnoreCase)];
            GameDiscovery.DiscoverSteamGamesFromPath(steamRoot, found);
            GameDiscovery.DiscoverEpicGamesFromDir(epicDir, found);
            GameDiscovery.DiscoverRiotGamesFromDir(riotDir, found);
            GameDiscovery.DiscoverEaGamesFromDir(eaDir, found);

            Assert.True(found.ContainsKey("cs2"));
            Assert.True(found.ContainsKey("RocketLeague"));
            Assert.True(found.ContainsKey("FallbackGame"));
            Assert.True(found.ContainsKey("VALORANT"));
            Assert.True(found.ContainsKey("r5apex"));

            // Subfolder fallback (bin / binaries) & excluded exe check
            string binSubDir = Path.Combine(tempRoot, "SubGame", "bin");
            Directory.CreateDirectory(binSubDir);
            File.WriteAllBytes(Path.Combine(binSubDir, "SubGame.exe"), new byte[1024]);
            GameDiscovery.AddPrimaryExecutable(Path.Combine(tempRoot, "SubGame"), "SubGame", "Custom", found);
            Assert.True(found.ContainsKey("SubGame"));
            Assert.True(GameDiscovery.IsExcludedExe("unins000"));
            Assert.True(GameDiscovery.IsExcludedExe("   "));
            Assert.False(GameDiscovery.IsExcludedExe("Cyberpunk2077"));

            // Null/missing inputs do not throw and return early cleanly
            _ = GameDiscovery.DiscoverInstalledGames(null);
            GameDiscovery.DiscoverEpicGamesFromDir(Path.Combine(tempRoot, "MissingEpic"), found);
            GameDiscovery.DiscoverRiotGamesFromDir(Path.Combine(tempRoot, "MissingRiot"), found);
            GameDiscovery.DiscoverEaGamesFromDir(Path.Combine(tempRoot, "MissingEa"), found);
            GameDiscovery.AddPrimaryExecutable(Path.Combine(tempRoot, "MissingGame"), "Missing", "Custom", found);

            // Empty installdir and missing steamapps/libraryfolders branches
            string emptySteam = Path.Combine(tempRoot, "EmptySteam");
            Directory.CreateDirectory(Path.Combine(emptySteam, "steamapps"));
            File.WriteAllText(Path.Combine(emptySteam, "steamapps", "appmanifest_999.acf"), "\"AppState\" { \"name\" \"NoDir\" }");
            GameDiscovery.DiscoverSteamGamesFromPath(emptySteam, found);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}