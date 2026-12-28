using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using System.Text;
using LocalTelemetry.Core.Diagnostics;

namespace LocalTelemetry.App.Overlay;

/// <summary>
/// Writes formatted OSD text into RivaTuner Statistics Server (<c>RTSSSharedMemoryV2</c>)
/// when RTSS is running, enabling Exclusive Fullscreen rendering via RTSS's EV-signed hook.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RtssSharedMemoryWriter : IDisposable
{
    private const string MapName = "RTSSSharedMemoryV2";
    private const uint RtssSignature = 0x52545353; // 'RTSS'
    private const string OwnerId = "LocalTelemetry";

    private MemoryMappedFile? _mmf;
    private MemoryMappedViewAccessor? _view;
    private bool _disposed;

    internal string MapNameOverride { get; set; } = MapName;

    /// <summary>Publishes OSD text to RTSS shared memory if RTSS is active. Returns true if published.</summary>
    public bool TryPublish(string text)
    {
        if (_disposed || !EnsureConnected())
        {
            return false;
        }

        try
        {
            uint sig = _view!.ReadUInt32(0);
            if (sig != RtssSignature)
            {
                Disconnect();
                return false;
            }

            uint version = _view.ReadUInt32(4);
            uint osdEntrySize = _view.ReadUInt32(20);
            uint osdArrOffset = _view.ReadUInt32(24);
            uint osdArrSize = _view.ReadUInt32(28);
            uint osdFrame = _view.ReadUInt32(32);

            if (version < 0x00020000 || osdEntrySize < 512 || osdArrSize == 0)
            {
                return false;
            }

            int targetSlot = FindOrClaimSlot(osdArrOffset, osdEntrySize, osdArrSize);
            if (targetSlot < 0)
            {
                return false;
            }

            long slotOffset = osdArrOffset + (long)targetSlot * osdEntrySize;
            WriteAsciiZ(slotOffset, text, 256);
            WriteAsciiZ(slotOffset + 256, OwnerId, 256);
            if (osdEntrySize >= 4608)
            {
                WriteAsciiZ(slotOffset + 512, text, 4096);
            }

            _view.Write(32, osdFrame + 1);
            return true;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "RTSS shared memory write failed");
            Disconnect();
            return false;
        }
    }

    /// <summary>Clears LocalTelemetry's slot in RTSS shared memory.</summary>
    public void Clear()
    {
        if (_view is null)
        {
            return;
        }

        try
        {
            uint sig = _view.ReadUInt32(0);
            if (sig != RtssSignature)
            {
                return;
            }

            uint osdEntrySize = _view.ReadUInt32(20);
            uint osdArrOffset = _view.ReadUInt32(24);
            uint osdArrSize = _view.ReadUInt32(28);
            uint osdFrame = _view.ReadUInt32(32);

            for (int i = 0; i < osdArrSize; i++)
            {
                long slotOffset = osdArrOffset + (long)i * osdEntrySize;
                if (string.Equals(ReadAsciiZ(slotOffset + 256, 256), OwnerId, StringComparison.Ordinal))
                {
                    WriteAsciiZ(slotOffset, string.Empty, 256);
                    WriteAsciiZ(slotOffset + 256, string.Empty, 256);
                    if (osdEntrySize >= 4608)
                    {
                        WriteAsciiZ(slotOffset + 512, string.Empty, 4096);
                    }
                    _view.Write(32, osdFrame + 1);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "RTSS shared memory clear skipped");
        }
    }

    private int FindOrClaimSlot(uint osdArrOffset, uint osdEntrySize, uint osdArrSize)
    {
        int freeSlot = -1;
        for (int i = 0; i < osdArrSize; i++)
        {
            long slotOffset = osdArrOffset + (long)i * osdEntrySize;
            string owner = ReadAsciiZ(slotOffset + 256, 256);
            if (string.Equals(owner, OwnerId, StringComparison.Ordinal))
            {
                return i;
            }

            if (freeSlot < 0 && string.IsNullOrEmpty(owner))
            {
                freeSlot = i;
            }
        }

        return freeSlot;
    }

    private string ReadAsciiZ(long offset, int maxLen)
    {
        byte[] buf = new byte[maxLen];
        _view!.ReadArray(offset, buf, 0, maxLen);
        int nul = Array.IndexOf(buf, (byte)0);
        return Encoding.ASCII.GetString(buf, 0, nul >= 0 ? nul : maxLen);
    }

    private void WriteAsciiZ(long offset, string text, int maxLen)
    {
        byte[] buf = new byte[maxLen];
        int len = Math.Min(Encoding.ASCII.GetByteCount(text), maxLen - 1);
        _ = Encoding.ASCII.GetBytes(text, 0, text.Length, buf, 0);
        buf[len] = 0;
        _view!.WriteArray(offset, buf, 0, maxLen);
    }

    private bool EnsureConnected()
    {
        if (_mmf is not null && _view is not null)
        {
            return true;
        }

        try
        {
            _mmf = MemoryMappedFile.OpenExisting(MapNameOverride, MemoryMappedFileRights.ReadWrite);
            _view = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.ReadWrite);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Unable to open RTSSSharedMemoryV2");
            return false;
        }
    }

    private void Disconnect()
    {
        _view?.Dispose();
        _view = null;
        _mmf?.Dispose();
        _mmf = null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Clear();
        Disconnect();
    }
}