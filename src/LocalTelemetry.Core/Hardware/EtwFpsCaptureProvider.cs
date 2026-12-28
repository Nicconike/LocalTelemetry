using System.Diagnostics;
using System.Runtime.Versioning;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Models;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Captures real-time frame presentation timestamps from the Windows
/// <c>Microsoft-Windows-DxgKrnl</c> ETW provider without hooking game processes.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class EtwFpsCaptureProvider : IFpsCaptureProvider
{
    private const string SessionName = "LocalTelemetry_DxgKrnl_FPS";
    private static readonly Guid DxgKrnlProviderGuid = new("802ec45a-1e99-4b83-9920-87c98277ba9d");
    private static readonly Guid DxgiProviderGuid = new("ca11c036-0102-4a2d-a6ad-f03cfed5d3c9");
    private static readonly Guid D3d9ProviderGuid = new("783aca0a-790e-4d7f-8451-aa850511c6b9");

    // DxgKrnl Performance (0x4000000000000000) | Present (0x08000000) | Base (0x1).
    private const ulong DxgKrnlPresentKeywords = 0x4000000008000001;
    // DXGI: match all keywords so Present Start (0x8000000000000002) is always delivered.
    private const ulong DxgiPresentKeywords = ulong.MaxValue;
    private const int DxgKrnlPresentStartEventId = 184;
    private const int DxgKrnlPresentHistoryStartEventId = 171;
    private const int DxgiPresentStartEventId = 42;
    private const int D3d9PresentStartEventId = 1;

    private readonly FrameTimeAggregator _aggregator = new();
    private readonly HashSet<int> _loggedPids = [];
    private readonly HashSet<int> _dxgiActivePids = [];
    private readonly HashSet<int> _dxgKrnlPresentActivePids = [];
    private readonly Dictionary<int, string> _processNameCache = [];
    private readonly Lock _lifecycleLock = new();
    private TraceEventSession? _session;
    private Thread? _processingThread;
    private double _timestampOffsetMs;
    private bool _hasTimestampOffset;
    private volatile bool _isRunning;
    private bool _disposed;

    /// <inheritdoc/>
    public bool IsRunning => _isRunning;

    /// <inheritdoc/>
    public void StartCapture()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_lifecycleLock)
        {
            if (_isRunning)
            {
                return;
            }

            if (!(TraceEventSession.IsElevated() ?? false))
            {
                Log.Warn("ETW FPS capture requires Administrator privileges; FPS metrics will be unavailable.");
                return;
            }

            try
            {
                CleanupOrphanedSession();

                TraceEventSession session = new(SessionName)
                {
                    StopOnDispose = true,
                };

                session.EnableProvider(
                    DxgiProviderGuid,
                    TraceEventLevel.Verbose,
                    matchAnyKeywords: DxgiPresentKeywords);

                session.EnableProvider(
                    DxgKrnlProviderGuid,
                    TraceEventLevel.Informational,
                    matchAnyKeywords: DxgKrnlPresentKeywords);

                session.EnableProvider(
                    D3d9ProviderGuid,
                    TraceEventLevel.Informational,
                    matchAnyKeywords: 0x1);

                session.Source.Dynamic.All += OnTraceEvent;

                _session = session;
                _timestampOffsetMs = GetMonotonicMs();
                _hasTimestampOffset = false;
                _isRunning = true;

                _processingThread = new Thread(() => RunEventLoop(session))
                {
                    Name = "LocalTelemetry.EtwFps",
                    IsBackground = true,
                    Priority = ThreadPriority.BelowNormal,
                };
                _processingThread.Start();

                Log.Info("ETW frame-timing monitor started (DXGI/DxgKrnl)");
            }
            catch (Exception ex)
            {
                Log.Warn($"Failed to start ETW frame-timing monitor: {ex.Message}");
                StopInternal();
            }
        }
    }

    /// <inheritdoc/>
    public void StopCapture()
    {
        lock (_lifecycleLock)
        {
            StopInternal();
        }
    }

    /// <inheritdoc/>
    public FrameTimeSnapshot GetSnapshot(int? preferredProcessId = null)
    {
        if (!_isRunning)
        {
            return FrameTimeSnapshot.Empty;
        }

        double nowMs = GetMonotonicMs();
        return _aggregator.GetSnapshot(preferredProcessId, nowMs);
    }

    /// <inheritdoc/>
    public bool IsProcessPresenting(int processId)
    {
        return _isRunning && processId > 0 && _aggregator.IsProcessPresenting(processId, GetMonotonicMs());
    }

    /// <inheritdoc/>
    public void ResetStats()
    {
        _aggregator.ResetSessionStats();
    }

    /// <inheritdoc/>
    public bool IsBenchmarkRecording => _aggregator.IsBenchmarkRecording;

    /// <inheritdoc/>
    public bool ToggleBenchmarkRecording(int? targetProcessId, string processName, string outputDirectory, out string? savedCsvPath)
    {
        return _aggregator.ToggleBenchmarkRecording(targetProcessId, processName, outputDirectory, out savedCsvPath);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopCapture();
    }

    private void OnTraceEvent(TraceEvent data)
    {
        ProcessPresentEvent(data.ProviderGuid, (int)data.ID, data.Opcode, data.ProcessID, data.ProcessName, data.TimeStampRelativeMSec);
    }

    internal void ProcessPresentEvent(
        Guid providerGuid,
        int eventId,
        TraceEventOpcode opcode,
        int pid,
        string? traceProcessName,
        double timeStampRelativeMs,
        bool bypassRunningCheck = false)
    {
        if (!bypassRunningCheck && !_isRunning)
        {
            return;
        }

        bool isDxgiPresent = providerGuid == DxgiProviderGuid &&
            opcode == TraceEventOpcode.Start &&
            eventId == DxgiPresentStartEventId;

        bool isDxgKrnl184 = providerGuid == DxgKrnlProviderGuid &&
            eventId == DxgKrnlPresentStartEventId &&
            (opcode == TraceEventOpcode.Info || opcode == TraceEventOpcode.Start);

        bool isDxgKrnl171 = providerGuid == DxgKrnlProviderGuid &&
            eventId == DxgKrnlPresentHistoryStartEventId &&
            opcode == TraceEventOpcode.Start;

        bool isDxgKrnlPresent = isDxgKrnl184 || isDxgKrnl171;

        bool isD3d9Present = providerGuid == D3d9ProviderGuid &&
            eventId == D3d9PresentStartEventId &&
            opcode == TraceEventOpcode.Start;

        if (!isDxgiPresent && !isDxgKrnlPresent && !isD3d9Present)
        {
            return;
        }

        if (pid <= 4)
        {
            return;
        }

        if (isDxgiPresent)
        {
            _dxgiActivePids.Add(pid);
        }
        else if (isDxgKrnl184)
        {
            if (_dxgiActivePids.Contains(pid))
            {
                // DXGI Present Start and DxgKrnl Present both fire for the same DX11/DX12 frame.
                return;
            }
            _dxgKrnlPresentActivePids.Add(pid);
        }
        else if (isDxgKrnl171 && (_dxgiActivePids.Contains(pid) || _dxgKrnlPresentActivePids.Contains(pid)))
        {
            return;
        }

        if (!_hasTimestampOffset)
        {
            _timestampOffsetMs = GetMonotonicMs() - timeStampRelativeMs;
            _hasTimestampOffset = true;
        }

        string presentMode = "D3D9";
        if (isDxgiPresent)
        {
            presentMode = "DXGI";
        }
        else if (isDxgKrnlPresent)
        {
            presentMode = "DxgKrnl";
        }
        string processName = ResolveProcessName(pid, traceProcessName);
        if (_loggedPids.Add(pid))
        {
            string displayName = string.IsNullOrEmpty(processName) ? $"PID {pid}" : processName;
            Log.Debug($"ETW FPS tracking active for '{displayName}' (PID {pid}, {presentMode}, id={eventId})");
        }

        _aggregator.RecordPresent(pid, processName, _timestampOffsetMs + timeStampRelativeMs, presentMode);
    }

    internal string ResolveProcessName(int pid, string? traceProcessName)
    {
        if (!string.IsNullOrEmpty(traceProcessName))
        {
            _processNameCache[pid] = traceProcessName;
            return traceProcessName;
        }

        if (_processNameCache.TryGetValue(pid, out string? cached))
        {
            return cached;
        }

        string resolved = string.Empty;
        try
        {
            using Process proc = Process.GetProcessById(pid);
            resolved = proc.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Log.Debug(ex, $"Unable to resolve process name for PID {pid}");
        }

        if (_processNameCache.Count > 512)
        {
            _processNameCache.Clear();
        }

        _processNameCache[pid] = resolved;
        return resolved;
    }

    private void RunEventLoop(TraceEventSession session)
    {
        try
        {
            session.Source.Process();
        }
        catch (Exception ex) when (!_isRunning || _disposed)
        {
            Log.Debug(ex, "ETW FPS event loop stopped during shutdown.");
        }
        catch (Exception ex)
        {
            Log.Warn($"ETW FPS event loop terminated unexpectedly: {ex.Message}");
        }
        finally
        {
            _isRunning = false;
        }
    }

    private void StopInternal()
    {
        _isRunning = false;

        TraceEventSession? session = _session;
        _session = null;

        if (session is not null)
        {
            try
            {
                session.Stop(noThrow: true);
                session.Dispose();
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Error disposing ETW FPS session.");
            }
        }

        Thread? thread = _processingThread;
        _processingThread = null;
        if (thread is not null && thread != Thread.CurrentThread && thread.IsAlive)
        {
            thread.Join(TimeSpan.FromMilliseconds(500));
        }

        _aggregator.Clear();
        _loggedPids.Clear();
        _dxgiActivePids.Clear();
        _dxgKrnlPresentActivePids.Clear();
        _processNameCache.Clear();
        _hasTimestampOffset = false;
    }

    private static void CleanupOrphanedSession()
    {
        try
        {
            TraceEventSession? existing = TraceEventSession.GetActiveSession(SessionName);
            if (existing is not null)
            {
                existing.Stop(noThrow: true);
                existing.Dispose();
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Ignoring error while cleaning up orphaned ETW FPS session.");
        }
    }

    private static double GetMonotonicMs()
    {
        return (double)Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    }
}