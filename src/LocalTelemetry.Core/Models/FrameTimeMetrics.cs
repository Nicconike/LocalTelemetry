namespace LocalTelemetry.Core.Models;

/// <summary>
/// Immutable snapshot of FPS and frame-time metrics for the active target process.
/// </summary>
public sealed record FrameTimeSnapshot
{
    /// <summary>Process ID of the tracked rendering process, or 0 if none.</summary>
    public int TargetProcessId { get; init; }

    /// <summary>Process name of the tracked rendering process, or empty if none.</summary>
    public string TargetProcessName { get; init; } = string.Empty;

    /// <summary>Current rolling frames per second.</summary>
    public float CurrentFps { get; init; }

    /// <summary>1% Low FPS computed from the 99th percentile worst frame time.</summary>
    public float OnePercentLowFps { get; init; }

    /// <summary>0.1% Low FPS computed from the 99.9th percentile worst frame time.</summary>
    public float ZeroPointOnePercentLowFps { get; init; }

    /// <summary>Average frame time in milliseconds over the rolling window.</summary>
    public float AverageFrameTimeMs { get; init; }

    /// <summary>Session minimum FPS since stats were last reset.</summary>
    public float MinFps { get; init; }

    /// <summary>Session average FPS since stats were last reset.</summary>
    public float AvgFps { get; init; }

    /// <summary>Session maximum FPS since stats were last reset.</summary>
    public float MaxFps { get; init; }

    /// <summary>Detected presentation source (<c>DXGI</c>, <c>DxgKrnl</c>, or <c>D3D9</c>).</summary>
    public string PresentMode { get; init; } = string.Empty;

    /// <summary>Recent frame times in milliseconds for sparkline rendering.</summary>
    public float[] RecentFrameTimesMs { get; init; } = [];

    /// <summary>Whether the tracked process has presented frames recently.</summary>
    public bool IsActive { get; init; }

    /// <summary>Singleton empty snapshot when no active presentation is tracked.</summary>
    public static readonly FrameTimeSnapshot Empty = new();
}