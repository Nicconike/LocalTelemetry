using LocalTelemetry.Core.Hardware;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public sealed class GameDetectorTests
{
    [Theory]
    [InlineData("chrome")]
    [InlineData("msedge")]
    [InlineData("discord")]
    [InlineData("explorer")]
    [InlineData("steamwebhelper")]
    [InlineData("unitycrashhandler64")]
    public void IsGameProcess_RejectsIgnoredAndHelperProcesses(string processName)
    {
        GameDetector detector = new();
        detector.UpdateDiscoveredGames([processName]);

        bool result = detector.IsGameProcess(
            processName,
            isPresentingFrames: true,
            autoDetectInstalledGames: true,
            detectFullscreen3DApps: true,
            includedProcesses: [],
            excludedProcesses: []);

        Assert.False(result);
    }

    [Fact]
    public void IsGameProcess_MatchesLauncherDiscoveredGame()
    {
        GameDetector detector = new();
        detector.UpdateDiscoveredGames(["cs2", "eldenring"]);

        bool result = detector.IsGameProcess(
            "cs2",
            isPresentingFrames: false,
            autoDetectInstalledGames: true,
            detectFullscreen3DApps: false,
            includedProcesses: [],
            excludedProcesses: []);

        Assert.True(result);
    }

    [Fact]
    public void IsGameProcess_RespectsUserExcludeOverIncludeAndDiscovery()
    {
        GameDetector detector = new();
        detector.UpdateDiscoveredGames(["cs2"]);

        bool result = detector.IsGameProcess(
            "cs2",
            isPresentingFrames: true,
            autoDetectInstalledGames: true,
            detectFullscreen3DApps: true,
            includedProcesses: ["cs2"],
            excludedProcesses: ["cs2.exe"]);

        Assert.False(result);
    }

    [Fact]
    public void IsGameProcess_UsesActive3DPresentingFallbackWhenEnabled()
    {
        GameDetector detector = new();

        bool presentingActive = detector.IsGameProcess(
            "customgame",
            isPresentingFrames: true,
            autoDetectInstalledGames: true,
            detectFullscreen3DApps: true,
            includedProcesses: [],
            excludedProcesses: []);

        bool idleNotDiscovered = detector.IsGameProcess(
            "customgame",
            isPresentingFrames: false,
            autoDetectInstalledGames: true,
            detectFullscreen3DApps: true,
            includedProcesses: [],
            excludedProcesses: []);

        Assert.True(presentingActive);
        Assert.False(idleNotDiscovered);
    }
}