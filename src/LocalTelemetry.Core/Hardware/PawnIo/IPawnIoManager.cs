using System.Runtime.Versioning;

namespace LocalTelemetry.Core.Hardware.PawnIo;

/// <summary>Abstraction for creating, installing, and loading PawnIO kernel driver modules.</summary>
[SupportedOSPlatform("windows")]
public interface IPawnIoManager
{
    /// <summary>Attempts to open a transport handle to the PawnIO driver.</summary>
    IPawnIoTransport? TryCreate();
    /// <summary>Attempts to install the PawnIO driver package.</summary>
    bool TryInstall();
    /// <summary>Starts the PawnIO kernel driver service if installed.</summary>
    bool StartDriverService();
    /// <summary>Loads an embedded PawnIO module binary by resource name.</summary>
    byte[]? LoadResourceBytes(string resourceName);
    /// <summary>Loads a compiled PawnIO module blob into the active driver handle.</summary>
    bool LoadModule(IPawnIoTransport device, byte[] blob);
}