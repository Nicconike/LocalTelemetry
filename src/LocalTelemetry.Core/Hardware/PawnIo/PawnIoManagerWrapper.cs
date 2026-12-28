using System.Runtime.Versioning;

namespace LocalTelemetry.Core.Hardware.PawnIo;

/// <summary>Default <see cref="IPawnIoManager"/> implementation delegating to <see cref="PawnIoDevice"/>.</summary>
[SupportedOSPlatform("windows")]
public sealed class PawnIoManagerWrapper : IPawnIoManager
{
    /// <inheritdoc />
    public IPawnIoTransport? TryCreate()
    {
        return PawnIoDevice.TryCreate();
    }

    /// <inheritdoc />
    public bool TryInstall()
    {
        return PawnIoDevice.TryInstall();
    }

    /// <inheritdoc />
    public bool StartDriverService()
    {
        return PawnIoDevice.StartDriverService();
    }

    /// <inheritdoc />
    public byte[]? LoadResourceBytes(string resourceName)
    {
        return PawnIoDevice.LoadResourceBytes(resourceName);
    }

    /// <inheritdoc />
    public bool LoadModule(IPawnIoTransport device, byte[] blob)
    {
        return device is PawnIoDevice pawnIoDevice && pawnIoDevice.LoadModule(blob);
    }
}