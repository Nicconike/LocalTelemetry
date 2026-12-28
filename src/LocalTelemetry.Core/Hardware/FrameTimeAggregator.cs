using System.Globalization;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Aggregates per-process frame presentation timestamps into FPS, 1% Low FPS,
/// average frame time, and recent frame-time history.
/// </summary>
public sealed class FrameTimeAggregator
{
    private const int DefaultHistoryCapacity = 60;
    private const double RollingWindowMs = 1000.0;
    private const double StaleProcessTimeoutMs = 3500.0;
    private const double MinFrameTimeMs = 0.5;
    private const double MaxFrameTimeMs = 2000.0;

    private readonly int _historyCapacity;
    private readonly Lock _syncLock = new();
    private readonly Dictionary<int, ProcessFrameState> _processes = [];
    private bool _isBenchmarkRecording;
    private int? _benchmarkTargetPid;
    private string _benchmarkProcessName = string.Empty;
    private readonly List<(double TimestampMs, float FrameTimeMs, string PresentMode)> _benchmarkSamples = [];

    /// <summary>Gets whether a CSV benchmark recording session is currently active.</summary>
    public bool IsBenchmarkRecording
    {
        get
        {
            lock (_syncLock)
            {
                return _isBenchmarkRecording;
            }
        }
    }

    /// <summary>
    /// Initializes a new instance of <see cref="FrameTimeAggregator"/>.
    /// </summary>
    /// <param name="historyCapacity">Number of recent frame-time samples retained for sparklines.</param>
    public FrameTimeAggregator(int historyCapacity = DefaultHistoryCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(historyCapacity, 1);
        _historyCapacity = historyCapacity;
    }

    /// <summary>
    /// Records a frame presentation timestamp for a process.
    /// </summary>
    /// <param name="processId">OS process ID.</param>
    /// <param name="processName">Process name without extension.</param>
    /// <param name="timestampMs">Monotonic timestamp in milliseconds.</param>
    /// <param name="presentMode">Optional presentation API identifier (e.g. DXGI, DxgKrnl, D3D9).</param>
    public void RecordPresent(int processId, string processName, double timestampMs, string presentMode = "")
    {
        if (processId <= 0 || double.IsNaN(timestampMs) || double.IsInfinity(timestampMs))
        {
            return;
        }

        lock (_syncLock)
        {
            if (!_processes.TryGetValue(processId, out ProcessFrameState? state))
            {
                state = new ProcessFrameState(processId, processName, _historyCapacity);
                _processes[processId] = state;
            }
            else if (!string.IsNullOrEmpty(processName) && string.IsNullOrEmpty(state.ProcessName))
            {
                state.ProcessName = processName;
            }

            if (!string.IsNullOrEmpty(presentMode))
            {
                state.PresentMode = presentMode;
            }

            float recordedDelta = state.AddPresent(timestampMs);
            if (_isBenchmarkRecording && recordedDelta > 0f &&
                (!_benchmarkTargetPid.HasValue || _benchmarkTargetPid.Value == processId))
            {
                if (string.IsNullOrEmpty(_benchmarkProcessName) && !string.IsNullOrEmpty(state.ProcessName))
                {
                    _benchmarkProcessName = state.ProcessName;
                }

                if (_benchmarkSamples.Count < 360_000)
                {
                    _benchmarkSamples.Add((timestampMs, recordedDelta, state.PresentMode));
                }
            }
        }
    }

    /// <summary>
    /// Computes a <see cref="FrameTimeSnapshot"/> for the preferred process, or the most active process if none is specified.
    /// </summary>
    /// <param name="preferredProcessId">Optional foreground process ID to prioritize.</param>
    /// <param name="nowMs">Current monotonic timestamp in milliseconds.</param>
    /// <returns>Aggregated frame-time metrics, or <see cref="FrameTimeSnapshot.Empty"/> if no active process exists.</returns>
    public FrameTimeSnapshot GetSnapshot(int? preferredProcessId, double nowMs)
    {
        lock (_syncLock)
        {
            PruneStaleProcesses(nowMs);

            ProcessFrameState? target = null;
            if (preferredProcessId.HasValue &&
                _processes.TryGetValue(preferredProcessId.Value, out ProcessFrameState? preferred) &&
                preferred.IsActive(nowMs))
            {
                target = preferred;
            }
            else
            {
                int bestCount = 0;
                foreach (ProcessFrameState candidate in _processes.Values)
                {
                    if (!candidate.IsActive(nowMs))
                    {
                        continue;
                    }

                    int count = candidate.CountInWindow(nowMs);
                    if (count > bestCount)
                    {
                        bestCount = count;
                        target = candidate;
                    }
                }
            }

            return target is null ? FrameTimeSnapshot.Empty : target.BuildSnapshot(nowMs);
        }
    }

    /// <summary>
    /// Returns whether the specified process has presented frames within the active window.
    /// </summary>
    /// <param name="processId">OS process ID.</param>
    /// <param name="nowMs">Current monotonic timestamp in milliseconds.</param>
    public bool IsProcessPresenting(int processId, double nowMs)
    {
        lock (_syncLock)
        {
            return _processes.TryGetValue(processId, out ProcessFrameState? state)
                && state.IsActive(nowMs)
                && state.CountInWindow(state.LastPresentMs) >= 4;
        }
    }

    /// <summary>
    /// Clears all tracked process state and resets benchmark statistics.
    /// </summary>
    public void Clear()
    {
        lock (_syncLock)
        {
            _processes.Clear();
        }
    }

    /// <summary>Resets all accumulated frame-time samples for a fresh benchmark window.</summary>
    public void ResetSessionStats()
    {
        Clear();
    }

    /// <summary>Starts or stops benchmark frame-time CSV recording and writes the CSV file on stop.</summary>
    public bool ToggleBenchmarkRecording(int? targetPid, string processName, string outputDir, out string? savedCsvPath)
    {
        savedCsvPath = null;
        List<(double TimestampMs, float FrameTimeMs, string PresentMode)>? samplesToSave = null;
        string savedName;

        lock (_syncLock)
        {
            if (!_isBenchmarkRecording)
            {
                _benchmarkSamples.Clear();
                _benchmarkTargetPid = targetPid;
                _benchmarkProcessName = processName;
                _isBenchmarkRecording = true;
                return true;
            }

            _isBenchmarkRecording = false;
            savedName = string.IsNullOrWhiteSpace(_benchmarkProcessName) ? "session" : _benchmarkProcessName;
            if (_benchmarkSamples.Count > 0)
            {
                samplesToSave = [.. _benchmarkSamples];
            }
            _benchmarkSamples.Clear();
        }

        if (samplesToSave is not null && !string.IsNullOrWhiteSpace(outputDir))
        {
            savedCsvPath = WriteBenchmarkCsv(outputDir, savedName, samplesToSave);
        }

        return false;
    }

    private static string? WriteBenchmarkCsv(
        string outputDir,
        string processName,
        List<(double TimestampMs, float FrameTimeMs, string PresentMode)> samples)
    {
        try
        {
            Directory.CreateDirectory(outputDir);
            string safeName = string.Concat(processName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            string filePath = Path.Combine(outputDir, $"benchmark_{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");

            float[] deltas = [.. samples.Select(static s => s.FrameTimeMs)];
            double totalMs = deltas.Sum(static d => (double)d);
            float avgFps = totalMs > 0 ? (float)(1000.0 * deltas.Length / totalMs) : 0f;
            Array.Sort(deltas);
            float minFps = deltas[^1] > 0 ? 1000f / deltas[^1] : 0f;
            float maxFps = deltas[0] > 0 ? 1000f / deltas[0] : 0f;
            float p99Ms = deltas[Math.Clamp((int)Math.Ceiling(deltas.Length * 0.99) - 1, 0, deltas.Length - 1)];
            float onePercentLow = p99Ms > 0 ? 1000f / p99Ms : 0f;

            using StreamWriter writer = new(filePath);
            writer.WriteLine(string.Create(CultureInfo.InvariantCulture, $"# Process={processName},Frames={samples.Count},AvgFps={avgFps:F2},MinFps={minFps:F2},MaxFps={maxFps:F2},OnePercentLowFps={onePercentLow:F2}"));
            writer.WriteLine("TimestampMs,FrameTimeMs,InstantFps,PresentMode");

            double baseTs = samples[0].TimestampMs;
            foreach ((double ts, float ft, string mode) in samples)
            {
                float fps = ft > 0 ? 1000f / ft : 0f;
                writer.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{ts - baseTs:F3},{ft:F3},{fps:F2},{mode}"));
            }

            return filePath;
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"Failed to write benchmark CSV: {ex.Message}");
            return null;
        }
    }

    private void PruneStaleProcesses(double nowMs)
    {
        if (_processes.Count == 0)
        {
            return;
        }

        List<int>? staleIds = null;
        foreach ((int pid, ProcessFrameState state) in _processes)
        {
            if (nowMs - state.LastPresentMs > StaleProcessTimeoutMs)
            {
                staleIds ??= [];
                staleIds.Add(pid);
            }
        }

        if (staleIds is not null)
        {
            foreach (int pid in staleIds)
            {
                _processes.Remove(pid);
            }
        }
    }

    private sealed class ProcessFrameState(int processId, string processName, int historyCapacity)
    {
        private readonly Queue<FrameSample> _windowSamples = new();
        private readonly Queue<float> _recentFpsSnapshots = new();
        private readonly float[] _historyRing = new float[historyCapacity];
        private int _historyWriteIndex;
        private int _historyCount;
        private double _lastTimestampMs = double.NaN;
        private double _lastSnapshotSampleMs = double.MinValue;

        public string ProcessName { get; set; } = processName;
        public string PresentMode { get; set; } = string.Empty;
        public double LastPresentMs { get; private set; } = double.MinValue;

        public float AddPresent(double timestampMs)
        {
            LastPresentMs = timestampMs;
            float recordedDelta = 0f;

            if (!double.IsNaN(_lastTimestampMs))
            {
                double delta = timestampMs - _lastTimestampMs;
                if (delta is >= MinFrameTimeMs and <= MaxFrameTimeMs)
                {
                    float deltaF = (float)delta;
                    recordedDelta = deltaF;
                    _windowSamples.Enqueue(new FrameSample(timestampMs, deltaF));
                    _historyRing[_historyWriteIndex] = deltaF;
                    _historyWriteIndex = (_historyWriteIndex + 1) % _historyRing.Length;
                    if (_historyCount < _historyRing.Length)
                    {
                        _historyCount++;
                    }
                }
            }

            _lastTimestampMs = timestampMs;
            TrimWindow(timestampMs);
            return recordedDelta;
        }

        public bool IsActive(double nowMs)
        {
            return nowMs - LastPresentMs <= StaleProcessTimeoutMs;
        }

        public int CountInWindow(double nowMs)
        {
            TrimWindow(nowMs);
            return _windowSamples.Count;
        }

        public FrameTimeSnapshot BuildSnapshot(double nowMs)
        {
            TrimWindow(LastPresentMs);

            if (_windowSamples.Count == 0)
            {
                return new FrameTimeSnapshot
                {
                    TargetProcessId = processId,
                    TargetProcessName = ProcessName,
                    IsActive = IsActive(nowMs),
                };
            }

            float[] deltas = [.. _windowSamples.Select(static sample => sample.FrameTimeMs)];
            double sum = 0;
            for (int i = 0; i < deltas.Length; i++)
            {
                sum += deltas[i];
            }

            double avgMs = sum / deltas.Length;
            float currentFps = avgMs > 0 ? (float)(1000.0 / avgMs) : 0f;

            Array.Sort(deltas);
            int p99Index = Math.Clamp((int)Math.Ceiling(deltas.Length * 0.99) - 1, 0, deltas.Length - 1);
            float p99Ms = deltas[p99Index];
            float onePercentLowFps = p99Ms > 0 ? 1000f / p99Ms : 0f;

            int p999Index = Math.Clamp((int)Math.Ceiling(deltas.Length * 0.999) - 1, 0, deltas.Length - 1);
            float p999Ms = deltas[p999Index];
            float zeroPointOnePercentLowFps = p999Ms > 0 ? 1000f / p999Ms : 0f;

            float[] history = new float[_historyCount];
            int start = (_historyWriteIndex - _historyCount + _historyRing.Length) % _historyRing.Length;
            for (int i = 0; i < _historyCount; i++)
            {
                history[i] = _historyRing[(start + i) % _historyRing.Length];
            }

            if (currentFps > 0f && deltas.Length >= 4 && (nowMs - _lastSnapshotSampleMs >= 450.0 || _recentFpsSnapshots.Count == 0))
            {
                _lastSnapshotSampleMs = nowMs;
                if (_recentFpsSnapshots.Count >= 60)
                {
                    _recentFpsSnapshots.Dequeue();
                }
                _recentFpsSnapshots.Enqueue(currentFps);
            }

            float avgSessionFps = currentFps;
            float minSessionFps = currentFps;
            float maxSessionFps = currentFps;
            if (_recentFpsSnapshots.Count > 0)
            {
                float minVal = float.MaxValue;
                float maxVal = 0f;
                double fpsSum = 0;
                foreach (float sampleFps in _recentFpsSnapshots)
                {
                    if (sampleFps < minVal)
                    {
                        minVal = sampleFps;
                    }

                    if (sampleFps > maxVal)
                    {
                        maxVal = sampleFps;
                    }

                    fpsSum += sampleFps;
                }
                minSessionFps = minVal;
                maxSessionFps = maxVal;
                avgSessionFps = (float)(fpsSum / _recentFpsSnapshots.Count);
            }

            return new FrameTimeSnapshot
            {
                TargetProcessId = processId,
                TargetProcessName = ProcessName,
                CurrentFps = currentFps,
                OnePercentLowFps = onePercentLowFps,
                ZeroPointOnePercentLowFps = zeroPointOnePercentLowFps,
                AverageFrameTimeMs = (float)avgMs,
                MinFps = minSessionFps,
                AvgFps = avgSessionFps,
                MaxFps = maxSessionFps,
                PresentMode = PresentMode,
                RecentFrameTimesMs = history,
                IsActive = true,
            };
        }

        private void TrimWindow(double referenceMs)
        {
            double anchor = Math.Max(referenceMs, LastPresentMs);
            while (_windowSamples.Count > 0 && anchor - _windowSamples.Peek().TimestampMs > RollingWindowMs)
            {
                _windowSamples.Dequeue();
            }
        }
    }

    private readonly record struct FrameSample(double TimestampMs, float FrameTimeMs);
}