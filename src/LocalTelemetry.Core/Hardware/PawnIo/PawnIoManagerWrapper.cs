using System.Runtime.Versioning;

namespace LocalTelemetry.Core.Hardware.PawnIo;

[SupportedOSPlatform("windows")]
public sealed class PawnIoManagerWrapper : IPawnIoManager
{
    public IPawnIoTransport? TryCreate()
    {
        return PawnIoDevice.TryCreate();
    }

    public bool TryInstall()
    {
        return PawnIoDevice.TryInstall();
    }

    public bool StartDriverService()
    {
        return PawnIoDevice.StartDriverService();
    }

    public byte[]? LoadResourceBytes(string resourceName)
    {
        return PawnIoDevice.LoadResourceBytes(resourceName);
    }

    public bool LoadModule(IPawnIoTransport device, byte[] blob)
    {
        return device is PawnIoDevice pawnIoDevice && pawnIoDevice.LoadModule(blob);
    }
}

