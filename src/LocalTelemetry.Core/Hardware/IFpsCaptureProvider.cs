using LocalTelemetry.Core.Models;

namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Provides real-time FPS and frame-time telemetry without invasive process hooking.
/// </summary>
public interface IFpsCaptureProvider : IDisposable
{
    /// <summary>Gets whether the capture session is currently active.</summary>
    bool IsRunning { get; }

    /// <summary>Starts capturing frame presentation events.</summary>
    void StartCapture();

    /// <summary>Stops capturing frame presentation events.</summary>
    void StopCapture();

    /// <summary>
    /// Gets the latest aggregated frame-time snapshot.
    /// </summary>
    /// <param name="preferredProcessId">Optional foreground process ID to prioritize.</param>
    /// <returns>Current frame-time metrics, or <see cref="FrameTimeSnapshot.Empty"/> if unavailable.</returns>
    FrameTimeSnapshot GetSnapshot(int? preferredProcessId = null);

    /// <summary>
    /// Returns whether the specified process is actively presenting frames.
    /// </summary>
    /// <param name="processId">OS process ID.</param>
    bool IsProcessPresenting(int processId);

    /// <summary>Resets accumulated frame-time statistics.</summary>
    void ResetStats();

    /// <summary>Gets whether CSV benchmark frame-time recording is currently active.</summary>
    bool IsBenchmarkRecording => false;

    /// <summary>Starts or stops benchmark frame-time CSV recording.</summary>
    bool ToggleBenchmarkRecording(int? targetProcessId, string processName, string outputDirectory, out string? savedCsvPath)
    {
        savedCsvPath = null;
        return false;
    }
}