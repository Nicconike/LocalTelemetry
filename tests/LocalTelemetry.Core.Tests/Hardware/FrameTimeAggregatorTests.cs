using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Models;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public sealed class FrameTimeAggregatorTests
{
    [Fact]
    public void GetSnapshot_EmptyWhenNoFramesRecorded()
    {
        FrameTimeAggregator agg = new();

        FrameTimeSnapshot snap = agg.GetSnapshot(preferredProcessId: null, nowMs: 1000.0);

        Assert.False(snap.IsActive);
        Assert.Equal(0, snap.TargetProcessId);
        Assert.Equal(0f, snap.CurrentFps);
        Assert.Empty(snap.RecentFrameTimesMs);
    }

    [Fact]
    public void RecordPresent_ComputesFpsAndOnePercentLowAccurately()
    {
        FrameTimeAggregator agg = new(historyCapacity: 60);
        const int pid = 4242;

        // 10 frames at ~16.67ms (60 FPS) + 1 spike at 50ms
        double t = 1000.0;
        agg.RecordPresent(pid, "game", t);
        for (int i = 0; i < 9; i++)
        {
            t += 16.0;
            agg.RecordPresent(pid, "game", t);
        }
        t += 50.0;
        agg.RecordPresent(pid, "game", t);

        FrameTimeSnapshot snap = agg.GetSnapshot(pid, nowMs: t + 10.0);

        Assert.True(snap.IsActive);
        Assert.Equal(pid, snap.TargetProcessId);
        Assert.Equal("game", snap.TargetProcessName);
        Assert.Equal(10, snap.RecentFrameTimesMs.Length);
        Assert.InRange(snap.AverageFrameTimeMs, 19.3f, 19.5f);
        Assert.InRange(snap.CurrentFps, 51.0f, 52.0f);
        Assert.InRange(snap.OnePercentLowFps, 19.5f, 20.5f);
        Assert.InRange(snap.ZeroPointOnePercentLowFps, 19.5f, 20.5f);

        agg.ResetSessionStats();
        Assert.False(agg.GetSnapshot(pid, nowMs: t + 20.0).IsActive);
    }

    [Fact]
    public void GetSnapshot_PrioritizesPreferredProcessOverBusierBackgroundProcess()
    {
        FrameTimeAggregator agg = new();

        // Busy background process (120 FPS)
        for (int i = 0; i <= 20; i++)
        {
            agg.RecordPresent(100, "bg", 1000.0 + i * 8.33);
        }

        // Preferred game process (60 FPS)
        for (int i = 0; i <= 10; i++)
        {
            agg.RecordPresent(200, "mygame", 1000.0 + i * 16.67);
        }

        FrameTimeSnapshot snap = agg.GetSnapshot(preferredProcessId: 200, nowMs: 1200.0);

        Assert.Equal(200, snap.TargetProcessId);
        Assert.Equal("mygame", snap.TargetProcessName);
        Assert.InRange(snap.CurrentFps, 59.0f, 61.0f);
    }

    [Fact]
    public void GetSnapshot_PrunesStaleProcessesAfterTimeout()
    {
        FrameTimeAggregator agg = new();
        agg.RecordPresent(300, "oldgame", 1000.0);
        agg.RecordPresent(300, "oldgame", 1016.0);

        FrameTimeSnapshot snap = agg.GetSnapshot(300, nowMs: 5000.0);

        Assert.False(snap.IsActive);
        Assert.False(agg.IsProcessPresenting(300, 5000.0));
    }

    [Fact]
    public void RecordPresent_RespectsRingBufferCapacity()
    {
        FrameTimeAggregator agg = new(historyCapacity: 5);
        for (int i = 0; i < 12; i++)
        {
            agg.RecordPresent(500, "ring", 1000.0 + i * 10.0);
        }

        FrameTimeSnapshot snap = agg.GetSnapshot(500, nowMs: 1120.0);

        Assert.Equal(5, snap.RecentFrameTimesMs.Length);
    }

    [Fact]
    public void GetSnapshot_MinAvgMaxReflectWindowedFpsHistory()
    {
        FrameTimeAggregator agg = new();
        const int pid = 600;

        // First second: ~60 FPS
        double t = 1000.0;
        for (int i = 0; i <= 10; i++)
        {
            agg.RecordPresent(pid, "game", t + i * 16.67);
        }
        FrameTimeSnapshot first = agg.GetSnapshot(pid, nowMs: 1200.0);
        Assert.InRange(first.MinFps, 59.0f, 61.0f);
        Assert.InRange(first.MaxFps, 59.0f, 61.0f);

        // Next second (after >2s idle gap): ~100 FPS
        t = 3500.0;
        for (int i = 0; i <= 10; i++)
        {
            agg.RecordPresent(pid, "game", t + i * 10.0);
        }
        FrameTimeSnapshot second = agg.GetSnapshot(pid, nowMs: 3650.0);
        Assert.InRange(second.MinFps, 59.0f, 61.0f);
        Assert.InRange(second.MaxFps, 99.0f, 101.0f);
        Assert.InRange(second.AvgFps, 78.0f, 82.0f);
    }

    [Fact]
    public void RecordPresent_IgnoresInvalidInputs_AndBackfillsMetadata()
    {
        FrameTimeAggregator agg = new();
        agg.RecordPresent(0, "bad", 1000.0);
        agg.RecordPresent(-1, "bad", 1000.0);
        agg.RecordPresent(10, "bad", double.NaN);
        agg.RecordPresent(10, "bad", double.PositiveInfinity);

        agg.RecordPresent(42, string.Empty, 1000.0, "");
        agg.RecordPresent(42, "LateName", 1016.0, "DXGI");
        agg.RecordPresent(42, "LateName", 1032.0, "DXGI");
        agg.RecordPresent(42, "LateName", 1048.0, "DXGI");
        agg.RecordPresent(42, "LateName", 1064.0, "DXGI");

        Assert.True(agg.IsProcessPresenting(42, 1070.0));
        FrameTimeSnapshot snap = agg.GetSnapshot(null, 1070.0);
        Assert.Equal(42, snap.TargetProcessId);
        Assert.Equal("LateName", snap.TargetProcessName);
        Assert.Equal("DXGI", snap.PresentMode);
    }

    [Fact]
    public void ToggleBenchmarkRecording_WritesCsvOnStop()
    {
        FrameTimeAggregator agg = new();
        string tempDir = Path.Combine(Path.GetTempPath(), "LocalTelemetry_BenchTest_" + Guid.NewGuid().ToString("N"));

        try
        {
            Assert.False(agg.IsBenchmarkRecording);
            bool started = agg.ToggleBenchmarkRecording(777, "", tempDir, out string? startPath);
            Assert.True(started);
            Assert.Null(startPath);
            Assert.True(agg.IsBenchmarkRecording);

            agg.RecordPresent(777, "Cyberpunk2077", 1000.0, "DXGI");
            agg.RecordPresent(777, "Cyberpunk2077", 1016.0, "DXGI");
            agg.RecordPresent(777, "Cyberpunk2077", 1033.0, "DXGI");
            agg.RecordPresent(999, "OtherProc", 1020.0, "D3D9");

            bool stopped = agg.ToggleBenchmarkRecording(777, "Cyberpunk2077", tempDir, out string? savedPath);
            Assert.False(stopped);
            Assert.False(agg.IsBenchmarkRecording);
            Assert.NotNull(savedPath);
            Assert.True(File.Exists(savedPath));

            string content = File.ReadAllText(savedPath);
            Assert.Contains("# Process=Cyberpunk2077,Frames=2", content);
            Assert.Contains("TimestampMs,FrameTimeMs,InstantFps,PresentMode", content);

            // Empty process name fallback + empty outputDir skips CSV write
            _ = agg.ToggleBenchmarkRecording(777, "   ", string.Empty, out _);
            agg.RecordPresent(777, "   ", 2000.0, "DXGI");
            agg.RecordPresent(777, "   ", 2016.0, "DXGI");
            _ = agg.ToggleBenchmarkRecording(777, "   ", string.Empty, out string? skippedPath);
            Assert.Null(skippedPath);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void BuildSnapshot_CoversSingleFrameEmptyWindowAndSessionRingEviction()
    {
        FrameTimeAggregator agg = new(historyCapacity: 4);
        const int pid = 5150;

        // Single present leaves _windowSamples empty in BuildSnapshot
        agg.RecordPresent(pid, "solo", 1000.0);
        FrameTimeSnapshot singleSnap = agg.GetSnapshot(pid, 1010.0);
        Assert.Equal(pid, singleSnap.TargetProcessId);
        Assert.Equal(0f, singleSnap.CurrentFps);

        // Push 65 snapshot ticks separated by 500ms to hit _recentFpsSnapshots.Count >= 60 dequeue
        double t = 1000.0;
        for (int tick = 0; tick < 65; tick++)
        {
            for (int f = 0; f < 5; f++)
            {
                t += 16.0;
                agg.RecordPresent(pid, "solo", t);
            }
            FrameTimeSnapshot snap = agg.GetSnapshot(pid, t + 5.0);
            Assert.True(snap.CurrentFps > 0f);
            t += 450.0;
        }
    }
}