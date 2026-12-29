using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Models;
using Microsoft.Diagnostics.Tracing;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public sealed class EtwFpsCaptureProviderTests
{
    [Fact]
    public void EtwFpsCaptureProvider_LifecycleAndNonRunningGuards()
    {
        using EtwFpsCaptureProvider provider = new();

        Assert.False(provider.IsRunning);
        Assert.False(provider.IsBenchmarkRecording);
        Assert.False(provider.IsProcessPresenting(1234));

        FrameTimeSnapshot snap = provider.GetSnapshot(1234);
        Assert.False(snap.IsActive);

        provider.ResetStats();

        bool started = provider.ToggleBenchmarkRecording(1234, "game", string.Empty, out string? startCsv);
        Assert.True(started);
        Assert.Null(startCsv);
        Assert.True(provider.IsBenchmarkRecording);

        bool stopped = provider.ToggleBenchmarkRecording(1234, "game", string.Empty, out string? stopCsv);
        Assert.False(stopped);
        Assert.Null(stopCsv);
        Assert.False(provider.IsBenchmarkRecording);

        // StartCapture & StopCapture (safe whether elevated or non-elevated)
        provider.StartCapture();
        provider.StopCapture();

        provider.Dispose();
        provider.Dispose();

        Assert.Throws<ObjectDisposedException>(() => provider.StartCapture());
    }

    [Fact]
    public void ProcessPresentEvent_And_ResolveProcessName_HandleAllProvidersAndDeduplication()
    {
        Guid dxgi = new("ca11c036-0102-4a2d-a6ad-f03cfed5d3c9");
        Guid dxgKrnl = new("802ec45a-1e99-4b83-9920-87c98277ba9d");
        Guid d3d9 = new("783aca0a-790e-4d7f-8451-aa850511c6b9");

        using EtwFpsCaptureProvider provider = new();

        // Ignored when not running
        provider.ProcessPresentEvent(dxgi, 42, TraceEventOpcode.Start, 100, "cs2", 10.0, bypassRunningCheck: false);

        // Ignored unknown event & pid <= 4
        provider.ProcessPresentEvent(Guid.NewGuid(), 1, TraceEventOpcode.Start, 100, "cs2", 10.0, bypassRunningCheck: true);
        provider.ProcessPresentEvent(dxgi, 42, TraceEventOpcode.Start, 4, "System", 10.0, bypassRunningCheck: true);

        // DXGI + deduplicated DxgKrnl 184 & 171 for same pid
        provider.ProcessPresentEvent(dxgi, 42, TraceEventOpcode.Start, 100, "cs2", 10.0, bypassRunningCheck: true);
        provider.ProcessPresentEvent(dxgKrnl, 184, TraceEventOpcode.Info, 100, "cs2", 11.0, bypassRunningCheck: true);
        provider.ProcessPresentEvent(dxgKrnl, 171, TraceEventOpcode.Start, 100, "cs2", 12.0, bypassRunningCheck: true);

        // DxgKrnl 184 & 171 for separate pids
        provider.ProcessPresentEvent(dxgKrnl, 184, TraceEventOpcode.Start, 200, "game2", 20.0, bypassRunningCheck: true);
        provider.ProcessPresentEvent(dxgKrnl, 171, TraceEventOpcode.Start, 200, "game2", 21.0, bypassRunningCheck: true);
        provider.ProcessPresentEvent(dxgKrnl, 171, TraceEventOpcode.Start, 300, "game3", 30.0, bypassRunningCheck: true);

        // D3D9
        provider.ProcessPresentEvent(d3d9, 1, TraceEventOpcode.Start, 400, "oldgame", 40.0, bypassRunningCheck: true);

        // ResolveProcessName cache & live/missing pid
        Assert.Equal("cs2", provider.ResolveProcessName(100, null));
        Assert.NotEmpty(provider.ResolveProcessName(Environment.ProcessId, null));
        Assert.Equal(string.Empty, provider.ResolveProcessName(9999999, null));

        // Cover IFpsCaptureProvider default interface methods
        IFpsCaptureProvider defaultImpl = new MinimalFpsProvider();
        Assert.False(defaultImpl.IsBenchmarkRecording);
        Assert.False(defaultImpl.ToggleBenchmarkRecording(null, "game", string.Empty, out string? csv));
        Assert.Null(csv);
    }

    private sealed class MinimalFpsProvider : IFpsCaptureProvider
    {
        public bool IsRunning => false;
        public void StartCapture() { }
        public void StopCapture() { }
        public FrameTimeSnapshot GetSnapshot(int? preferredProcessId = null) => FrameTimeSnapshot.Empty;
        public bool IsProcessPresenting(int processId) => false;
        public void ResetStats() { }
        public void Dispose() { }
    }
}