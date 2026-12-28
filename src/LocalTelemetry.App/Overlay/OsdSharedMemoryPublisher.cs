using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.App.Overlay;

/// <summary>
/// Publishes the rendered ARGB Gaming OSD frame buffer to a named shared-memory region
/// (<c>LocalTelemetry_OsdSharedMem</c>) so an optional native Exclusive Fullscreen hook DLL
/// can composite the exact same OSD without duplicating rendering logic.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class OsdSharedMemoryPublisher : IDisposable
{
    public const string MapName = @"Local\LocalTelemetry_OsdSharedMem";
    private const int HeaderSizeBytes = 24; // Sequence(4), Visible(4), Width(4), Height(4), PosX(4), PosY(4)
    private const int MaxBitmapBytes = 1920 * 1080 * 4;
    private const int TotalCapacity = HeaderSizeBytes + MaxBitmapBytes;
    private const uint PageReadWrite = 0x04;
    private const uint FileMapAllAccess = 0xF001F;
    private const string SharedMemSddl = "D:(A;;GA;;;BA)(A;;GA;;;SY)(A;;GR;;;WD)S:(ML;;NW;;;LW)";

    private IntPtr _mappingHandle;
    private IntPtr _viewPtr;
    private int _sequence;
    private bool _disposed;

    /// <summary>Publishes a rendered ARGB bitmap frame to shared memory.</summary>
    public void PublishFrame(Bitmap bmp, int posX, int posY, bool hideFromScreenshots = false)
    {
        if (_disposed || !EnsureMapped())
        {
            return;
        }

        int byteCount = bmp.Width * bmp.Height * 4;
        if (byteCount is <= 0 or > MaxBitmapBytes)
        {
            return;
        }

        try
        {
            BitmapData data = bmp.LockBits(
                new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppPArgb);
            try
            {
                byte[] pixels = new byte[byteCount];
                Marshal.Copy(data.Scan0, pixels, 0, byteCount);

                _sequence++;
                Marshal.WriteInt32(_viewPtr, 0, _sequence);
                int visibleFlags = 1 | (hideFromScreenshots ? 2 : 0);
                Marshal.WriteInt32(_viewPtr, 4, visibleFlags); // bit 0: Visible, bit 1: HideFromScreenshots
                Marshal.WriteInt32(_viewPtr, 8, bmp.Width);
                Marshal.WriteInt32(_viewPtr, 12, bmp.Height);
                Marshal.WriteInt32(_viewPtr, 16, posX);
                Marshal.WriteInt32(_viewPtr, 20, posY);
                Marshal.Copy(pixels, 0, IntPtr.Add(_viewPtr, HeaderSizeBytes), byteCount);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to publish OSD frame to shared memory");
        }
    }

    /// <summary>Marks the shared-memory OSD frame as hidden.</summary>
    public void PublishHidden()
    {
        if (_disposed || _viewPtr == IntPtr.Zero)
        {
            return;
        }

        try
        {
            _sequence++;
            Marshal.WriteInt32(_viewPtr, 0, _sequence);
            Marshal.WriteInt32(_viewPtr, 4, 0); // Visible = 0
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to clear OSD shared memory state");
        }
    }

    private bool EnsureMapped()
    {
        if (_mappingHandle != IntPtr.Zero && _viewPtr != IntPtr.Zero)
        {
            return true;
        }

        IntPtr secDesc = IntPtr.Zero;
        IntPtr saPtr = IntPtr.Zero;
        try
        {
            if (ConvertStringSecurityDescriptorToSecurityDescriptor(SharedMemSddl, 1, out secDesc, IntPtr.Zero))
            {
                SecurityAttributes sa = new()
                {
                    nLength = Marshal.SizeOf<SecurityAttributes>(),
                    lpSecurityDescriptor = secDesc,
                    bInheritHandle = 0,
                };
                saPtr = Marshal.AllocHGlobal(sa.nLength);
                Marshal.StructureToPtr(sa, saPtr, false);
            }

            _mappingHandle = CreateFileMapping(
                new IntPtr(-1),
                saPtr,
                PageReadWrite,
                0,
                (uint)TotalCapacity,
                MapName);

            if (_mappingHandle == IntPtr.Zero)
            {
                Log.Debug($"Unable to create OSD shared memory mapping (Win32={Marshal.GetLastWin32Error()})");
                return false;
            }

            _viewPtr = MapViewOfFile(_mappingHandle, FileMapAllAccess, 0, 0, (nuint)TotalCapacity);
            if (_viewPtr == IntPtr.Zero)
            {
                Log.Debug($"Unable to map OSD shared memory view (Win32={Marshal.GetLastWin32Error()})");
                CloseHandle(_mappingHandle);
                _mappingHandle = IntPtr.Zero;
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Unable to create OSD shared memory mapping");
            return false;
        }
        finally
        {
            if (saPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(saPtr);
            }
            if (secDesc != IntPtr.Zero)
            {
                LocalFree(secDesc);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PublishHidden();
        if (_viewPtr != IntPtr.Zero)
        {
            UnmapViewOfFile(_viewPtr);
            _viewPtr = IntPtr.Zero;
        }
        if (_mappingHandle != IntPtr.Zero)
        {
            CloseHandle(_mappingHandle);
            _mappingHandle = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int nLength;
        public IntPtr lpSecurityDescriptor;
        public int bInheritHandle;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptor(
        string StringSecurityDescriptor,
        uint StringSDRevision,
        out IntPtr SecurityDescriptor,
        IntPtr SecurityDescriptorSize);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileMappingW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateFileMapping(
        IntPtr hFile,
        IntPtr lpFileMappingAttributes,
        uint flProtect,
        uint dwMaximumSizeHigh,
        uint dwMaximumSizeLow,
        string lpName);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr MapViewOfFile(
        IntPtr hFileMappingObject,
        uint dwDesiredAccess,
        uint dwFileOffsetHigh,
        uint dwFileOffsetLow,
        nuint dwNumberOfBytesToMap);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnmapViewOfFile(IntPtr lpBaseAddress);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr hObject);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr LocalFree(IntPtr hMem);
}

/// <summary>
/// Reads in-hook frame-rate telemetry published by <c>LocalTelemetry.OsdHook.dll</c>
/// when kernel ETW capture has no active samples for the hooked game.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class HookFpsReader : IDisposable
{
    public const string FpsMapName = @"Local\LocalTelemetry_OsdHookFps";
    private const uint FileMapRead = 0x0004;
    private const int StructSizeBytes = 32;

    private readonly Queue<float> _recentFps = new();
    private int _trackedPid;
    private IntPtr _mappingHandle;
    private IntPtr _viewPtr;
    private bool _disposed;

    internal string FpsMapNameOverride { get; set; } = FpsMapName;

    /// <summary>Returns a <see cref="FrameTimeSnapshot"/> if the hook updated FPS within the last 3 seconds for <paramref name="processId"/>.</summary>
    public FrameTimeSnapshot ReadIfFresh(int processId)
    {
        if (_disposed || processId <= 0 || !EnsureMapped())
        {
            return FrameTimeSnapshot.Empty;
        }

        try
        {
            int pid = Marshal.ReadInt32(_viewPtr, 0);
            if (pid != processId)
            {
                return FrameTimeSnapshot.Empty;
            }

            long lastUpdateMs = Marshal.ReadInt64(_viewPtr, 12);
            if (Environment.TickCount64 - lastUpdateMs > 3000)
            {
                return FrameTimeSnapshot.Empty;
            }

            float fps = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(_viewPtr, 4));
            float frameMs = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(_viewPtr, 8));
            if (fps <= 0f)
            {
                return FrameTimeSnapshot.Empty;
            }

            byte[] apiBytes = new byte[12];
            Marshal.Copy(IntPtr.Add(_viewPtr, 20), apiBytes, 0, apiBytes.Length);
            int nul = Array.IndexOf(apiBytes, (byte)0);
            string api = Encoding.ASCII.GetString(apiBytes, 0, nul >= 0 ? nul : apiBytes.Length);

            if (pid != _trackedPid)
            {
                _trackedPid = pid;
                _recentFps.Clear();
            }
            if (_recentFps.Count >= 60)
            {
                _recentFps.Dequeue();
            }
            _recentFps.Enqueue(fps);

            float minFps = float.MaxValue;
            float maxFps = 0f;
            double fpsSum = 0;
            foreach (float sample in _recentFps)
            {
                if (sample < minFps)
                {
                    minFps = sample;
                }

                if (sample > maxFps)
                {
                    maxFps = sample;
                }

                fpsSum += sample;
            }

            return new FrameTimeSnapshot
            {
                IsActive = true,
                TargetProcessId = pid,
                PresentMode = string.IsNullOrWhiteSpace(api) ? "Hook" : api,
                CurrentFps = fps,
                AverageFrameTimeMs = frameMs,
                AvgFps = (float)(fpsSum / _recentFps.Count),
                MinFps = minFps,
                MaxFps = maxFps,
            };
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read in-hook FPS shared memory");
            return FrameTimeSnapshot.Empty;
        }
    }

    private bool EnsureMapped()
    {
        if (_viewPtr != IntPtr.Zero)
        {
            return true;
        }

        _mappingHandle = OpenFileMapping(FileMapRead, false, FpsMapNameOverride);
        if (_mappingHandle == IntPtr.Zero)
        {
            return false;
        }

        _viewPtr = MapViewOfFile(_mappingHandle, FileMapRead, 0, 0, StructSizeBytes);
        if (_viewPtr == IntPtr.Zero)
        {
            CloseHandle(_mappingHandle);
            _mappingHandle = IntPtr.Zero;
            return false;
        }

        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        if (_viewPtr != IntPtr.Zero)
        {
            UnmapViewOfFile(_viewPtr);
            _viewPtr = IntPtr.Zero;
        }
        if (_mappingHandle != IntPtr.Zero)
        {
            CloseHandle(_mappingHandle);
            _mappingHandle = IntPtr.Zero;
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "OpenFileMappingW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenFileMapping(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, string lpName);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr MapViewOfFile(IntPtr hFileMappingObject, uint dwDesiredAccess, uint dwFileOffsetHigh, uint dwFileOffsetLow, nuint dwNumberOfBytesToMap);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnmapViewOfFile(IntPtr lpBaseAddress);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr hObject);
}