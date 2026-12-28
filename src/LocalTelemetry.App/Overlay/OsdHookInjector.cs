using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using LocalTelemetry.Core.Diagnostics;
using Microsoft.Win32;

namespace LocalTelemetry.App.Overlay;

/// <summary>
/// Opt-in injector for <c>LocalTelemetry.OsdHook.dll</c> to composite the Gaming OSD
/// inside legacy Exclusive Fullscreen swapchains.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class OsdHookInjector
{
    private const string HookDllName = "LocalTelemetry.OsdHook.dll";
    private const string VulkanLayerJsonName = "LocalTelemetry_VulkanLayer.json";
    private const string VulkanImplicitLayersKey = @"SOFTWARE\Khronos\Vulkan\ImplicitLayers";
    private const uint ProcessAccessFlags = 0x043A; // CREATE_THREAD | QUERY_INFORMATION | VM_OPERATION | VM_WRITE | VM_READ
    private const uint MemCommitReserve = 0x3000;
    private const uint PageReadWrite = 0x04;

    private readonly Lock _syncLock = new();
    private readonly HashSet<int> _injectedPids = [];

    internal Func<bool>? DllExistsOverride { get; set; }
    internal Func<int, string, bool>? InjectActionOverride { get; set; }

    /// <summary>Gets the expected full path to <c>LocalTelemetry.OsdHook.dll</c>.</summary>
    public static string HookDllPath => Path.Combine(AppContext.BaseDirectory, HookDllName);

    /// <summary>Gets the expected full path to <c>LocalTelemetry_VulkanLayer.json</c>.</summary>
    public static string VulkanLayerJsonPath => Path.Combine(AppContext.BaseDirectory, VulkanLayerJsonName);

    /// <summary>
    /// Registers or unregisters the official Khronos Vulkan Implicit Layer for the current user.
    /// </summary>
    public void SyncVulkanImplicitLayer(bool enabled)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(VulkanImplicitLayersKey, writable: true);
            if (key is null)
            {
                return;
            }

            if (enabled && File.Exists(VulkanLayerJsonPath) && IsHookDllAvailable)
            {
                key.SetValue(VulkanLayerJsonPath, 0, RegistryValueKind.DWord);
            }
            else
            {
                key.DeleteValue(VulkanLayerJsonPath, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Unable to update Vulkan ImplicitLayers registry key");
        }
    }

    /// <summary>Gets whether the native hook DLL is present alongside the application.</summary>
    public bool IsHookDllAvailable => DllExistsOverride?.Invoke() ?? File.Exists(HookDllPath);

    /// <summary>Returns whether the given process ID has already been injected in this session.</summary>
    public bool IsInjected(int pid)
    {
        lock (_syncLock)
        {
            return _injectedPids.Contains(pid);
        }
    }

    /// <summary>
    /// Attempts to inject <c>LocalTelemetry.OsdHook.dll</c> into the target process once per PID.
    /// </summary>
    public bool TryEnsureInjected(int pid, string processName)
    {
        if (pid <= 4 || string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        lock (_syncLock)
        {
            if (_injectedPids.Contains(pid))
            {
                return true;
            }
        }

        if (!IsHookDllAvailable)
        {
            return false;
        }

        bool ok = InjectActionOverride is not null
            ? InjectActionOverride(pid, HookDllPath)
            : InjectRemoteDll(pid, HookDllPath);

        if (ok)
        {
            lock (_syncLock)
            {
                _injectedPids.Add(pid);
            }
            Log.Info($"Fullscreen OSD enabled for '{processName}'");
        }
        else
        {
            Log.Warn($"Could not attach fullscreen OSD to '{processName}' (anti-cheat or game protection may block it)");
        }

        return ok;
    }

    private static bool InjectRemoteDll(int pid, string dllPath)
    {
        IntPtr hProcess = OpenProcess(ProcessAccessFlags, false, (uint)pid);
        if (hProcess == IntPtr.Zero)
        {
            return false;
        }

        IntPtr remoteMem = IntPtr.Zero;
        IntPtr hThread = IntPtr.Zero;
        try
        {
            byte[] pathBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
            remoteMem = VirtualAllocEx(hProcess, IntPtr.Zero, (nuint)pathBytes.Length, MemCommitReserve, PageReadWrite);
            if (remoteMem == IntPtr.Zero)
            {
                return false;
            }

            if (!WriteProcessMemory(hProcess, remoteMem, pathBytes, (nuint)pathBytes.Length, out _))
            {
                return false;
            }

            IntPtr hKernel32 = GetModuleHandleW("kernel32.dll");
            IntPtr loadLibAddr = GetProcAddress(hKernel32, "LoadLibraryW");
            if (loadLibAddr == IntPtr.Zero)
            {
                return false;
            }

            hThread = CreateRemoteThread(hProcess, IntPtr.Zero, 0, loadLibAddr, remoteMem, 0, out _);
            if (hThread == IntPtr.Zero)
            {
                return false;
            }

            uint waitResult = WaitForSingleObject(hThread, 5000);
            return waitResult == 0 && GetExitCodeThread(hThread, out uint exitCode) && exitCode != 0;
        }
        finally
        {
            if (hThread != IntPtr.Zero)
            {
                CloseHandle(hThread);
            }
            if (remoteMem != IntPtr.Zero)
            {
                VirtualFreeEx(hProcess, remoteMem, 0, 0x8000);
            }
            CloseHandle(hProcess);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, nuint dwSize, uint flAllocationType, uint flProtect);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, nuint dwSize, uint dwFreeType);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesWritten);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial IntPtr GetModuleHandleW(string lpModuleName);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial IntPtr GetProcAddress(IntPtr hModule, string procName);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr CreateRemoteThread(IntPtr hProcess, IntPtr lpThreadAttributes, nuint dwStackSize, IntPtr lpStartAddress, IntPtr lpParameter, uint dwCreationFlags, out uint lpThreadId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeThread(IntPtr hThread, out uint lpExitCode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr hObject);
}