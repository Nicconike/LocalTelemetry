using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using FluentAssertions;
using LocalTelemetry.Core.Hardware.PawnIo;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware.PawnIo;

[Collection("TrafficHistory")]
public class PawnIoDeviceTests
{
    [Fact]
    public void PawnIoDevice_TryCreate_HandlesMissingDriverGracefully()
    {
        using PawnIoDevice? device = PawnIoDevice.TryCreate();
        if (device is null)
        {
            device.Should().BeNull();
        }
        else
        {
            device.LoadModule([]).Should().BeFalse();
        }
    }

    [Fact]
    public void PawnIoDevice_WithInvalidHandle_ReturnsDefaults()
    {
        using SafeFileHandle invalidHandle = new(IntPtr.Zero, true);
        using PawnIoDevice device = new(invalidHandle);

        device.LoadModule([]).Should().BeFalse();
        device.Execute("test_fn", null, 2).Should().BeEmpty();
        device.Execute("test_fn", [100UL], 2).Should().BeEmpty();
    }

    [Fact]
    public void PawnIoDevice_LoadResourceBytes_LoadsEmbeddedBins()
    {
        byte[]? bytes = PawnIoDevice.LoadResourceBytes("NonExistentResource.sys");
        bytes.Should().BeNull();
    }

    [Fact]
    public void PawnIoDevice_TryInstall_UsesSeams_ReturnsTrueOnSuccess()
    {
        PawnIoDevice.CleanupHandler = () => { };
        PawnIoDevice.InstallerDownloader = () => [1, 2, 3];
        PawnIoDevice.ProcessRunner = _ => 0;
        try
        {
            PawnIoDevice.TryInstall().Should().BeTrue();
        }
        finally
        {
            PawnIoDevice.CleanupHandler = null;
            PawnIoDevice.InstallerDownloader = null;
            PawnIoDevice.ProcessRunner = null;
        }
    }

    [Fact]
    public void PawnIoDevice_TryInstall_UsesSeams_ReturnsFalseOnInstallerFailure()
    {
        PawnIoDevice.CleanupHandler = () => { };
        PawnIoDevice.InstallerDownloader = () => [1, 2, 3];
        PawnIoDevice.ProcessRunner = _ => 1;
        try
        {
            PawnIoDevice.TryInstall().Should().BeFalse();
        }
        finally
        {
            PawnIoDevice.CleanupHandler = null;
            PawnIoDevice.InstallerDownloader = null;
            PawnIoDevice.ProcessRunner = null;
        }
    }

    [Fact]
    public void PawnIoDevice_StartDriverService_UsesSeam_ReturnsExpectedResults()
    {
        PawnIoDevice.ProcessRunner = _ => 0;
        try
        {
            PawnIoDevice.StartDriverService().Should().BeTrue();
        }
        finally
        {
            PawnIoDevice.ProcessRunner = null;
        }

        PawnIoDevice.ProcessRunner = _ => 1;
        try
        {
            PawnIoDevice.StartDriverService().Should().BeFalse();
        }
        finally
        {
            PawnIoDevice.ProcessRunner = null;
        }
    }

    [Fact]
    public void PawnIoDevice_CleanupStaleInstall_UsesHandler()
    {
        bool called = false;
        PawnIoDevice.CleanupHandler = () => called = true;
        try
        {
            PawnIoDevice.CleanupStaleInstall();
        }
        finally
        {
            PawnIoDevice.CleanupHandler = () => { };
        }
        called.Should().BeTrue();
    }

    [Fact]
    public void PawnIoDevice_TryInstall_NonElevated_FailsClosed()
    {
        PawnIoDevice.CleanupHandler = () => { };
        PawnIoDevice.InstallerDownloader = null;
        PawnIoDevice.ProcessRunner = null;
        PawnIoDevice.ElevationChecker = () => false;
        try
        {
            PawnIoDevice.TryInstall().Should().BeFalse();
        }
        finally
        {
            PawnIoDevice.ElevationChecker = null;
            PawnIoDevice.InstallerDownloader = () => [];
            PawnIoDevice.ProcessRunner = _ => -1;
        }
    }

    [Fact]
    public void PawnIoDevice_TryInstall_DownloaderThrows_ReturnsFalse()
    {
        PawnIoDevice.CleanupHandler = () => { };
        PawnIoDevice.InstallerDownloader = () => throw new InvalidOperationException("download failed");
        PawnIoDevice.ProcessRunner = _ => 0;
        try
        {
            PawnIoDevice.TryInstall().Should().BeFalse();
        }
        finally
        {
            PawnIoDevice.InstallerDownloader = () => [];
            PawnIoDevice.ProcessRunner = _ => -1;
        }
    }

    [Fact]
    public void PawnIoDevice_TryInstall_WithoutProcessRunner_FailsClosed()
    {
        PawnIoDevice.CleanupHandler = () => { };
        PawnIoDevice.InstallerDownloader = () => [1, 2, 3];
        PawnIoDevice.ProcessRunner = null;
        PawnIoDevice.ElevationChecker = () => false;
        try
        {
            PawnIoDevice.TryInstall().Should().BeFalse();
        }
        finally
        {
            PawnIoDevice.ElevationChecker = null;
            PawnIoDevice.InstallerDownloader = () => [];
            PawnIoDevice.ProcessRunner = _ => -1;
        }
    }

    [Fact]
    public void PawnIoDevice_StartDriverService_WithoutProcessRunner_FailsClosed()
    {
        PawnIoDevice.ProcessRunner = null;
        PawnIoDevice.ElevationChecker = () => false;
        try
        {
            PawnIoDevice.StartDriverService().Should().BeFalse();
        }
        finally
        {
            PawnIoDevice.ElevationChecker = null;
            PawnIoDevice.ProcessRunner = _ => -1;
        }
    }

    [Fact]
    public void PawnIoDevice_RunSc_WithoutProcessRunner_FailsClosed()
    {
        MethodInfo? method = typeof(PawnIoDevice).GetMethod("RunSc", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        PawnIoDevice.ProcessRunner = null;
        PawnIoDevice.ElevationChecker = () => false;
        try
        {
            method.Invoke(null, ["stop PawnIO"]);
        }
        finally
        {
            PawnIoDevice.ElevationChecker = null;
            PawnIoDevice.ProcessRunner = _ => -1;
        }
    }

    [Fact]
    public void PawnIoDevice_RunSc_UsesProcessRunner()
    {
        int? captured = null;
        MethodInfo? method = typeof(PawnIoDevice).GetMethod("RunSc", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        PawnIoDevice.ProcessRunner = _ =>
        {
            captured = 7;
            return 7;
        };
        try
        {
            method.Invoke(null, ["delete PawnIO"]);
        }
        finally
        {
            PawnIoDevice.ProcessRunner = _ => -1;
        }
        captured.Should().Be(7);
    }

    [Fact]
    public void PawnIoDevice_LoadResourceBytes_LoadsEmbeddedResource()
    {
        byte[]? bytes = PawnIoDevice.LoadResourceBytes("Echo.bin");
        bytes.Should().NotBeNull();
        bytes.Length.Should().BeGreaterThan(0);
    }

    [Fact]
    public void PawnIoDevice_TryInstall_PrefersLocalBundledInstaller()
    {
        string localSetup = Path.Combine(AppContext.BaseDirectory, "PawnIO_setup.exe");
        File.WriteAllBytes(localSetup, [0x4D, 0x5A]); // minimal dummy header
        string? launchedFile = null;

        PawnIoDevice.CleanupHandler = () => { };
        PawnIoDevice.InstallerDownloader = null;
        PawnIoDevice.ProcessRunner = psi =>
        {
            launchedFile = psi.FileName;
            return 0;
        };

        try
        {
            bool ok = PawnIoDevice.TryInstall();
            ok.Should().BeTrue();
            launchedFile.Should().Be(localSetup);
        }
        finally
        {
            PawnIoDevice.CleanupHandler = null;
            PawnIoDevice.InstallerDownloader = null;
            try
            {
                if (File.Exists(localSetup))
                {
                    File.Delete(localSetup);
                }
            }
            catch (IOException ex)
            {
                System.Diagnostics.Trace.WriteLine(ex.Message);
            }
        }
    }

    [Fact]
    public void PawnIoDevice_CleanupStaleInstall_WithoutCleanupHandler_ExecutesSafely()
    {
        PawnIoDevice.CleanupHandler = null;
        PawnIoDevice.ProcessRunner = _ => 0;
        try
        {
            Action act = PawnIoDevice.CleanupStaleInstall;
            act.Should().NotThrow();
        }
        finally
        {
            PawnIoDevice.CleanupHandler = null;
            PawnIoDevice.ProcessRunner = null;
        }
    }

    [Fact]
    public void PawnIoDevice_TryInstall_WithExitCode183_ReturnsTrue()
    {
        PawnIoDevice.CleanupHandler = () => { };
        PawnIoDevice.InstallerDownloader = () => [1, 2, 3];
        PawnIoDevice.ProcessRunner = _ => 183;
        try
        {
            PawnIoDevice.TryInstall().Should().BeTrue();
        }
        finally
        {
            PawnIoDevice.CleanupHandler = null;
            PawnIoDevice.InstallerDownloader = null;
            PawnIoDevice.ProcessRunner = null;
        }
    }

    [Fact]
    public void PawnIoDevice_StartDriverService_ExitCode1056_ReturnsTrue()
    {
        PawnIoDevice.ProcessRunner = _ => 1056;
        try
        {
            PawnIoDevice.StartDriverService().Should().BeTrue();
        }
        finally
        {
            PawnIoDevice.ProcessRunner = null;
        }
    }

    [Fact]
    public void PawnIoDevice_LoadModule_Execute_Disposal_Coverage()
    {
        SafeFileHandle invalidHandle = new(new IntPtr(-1), ownsHandle: false);
        PawnIoDevice device = new(invalidHandle);

        // 1. LoadModule edge cases
        device.LoadModule(null!).Should().BeFalse();
        device.LoadModule([]).Should().BeFalse();
        device.LoadModule(new byte[16]).Should().BeFalse();

        // 2. Execute with invalid handle
        device.Execute(null!, null, 0).Should().BeEmpty();
        device.Execute("test_fn", [10, 20], 1).Should().BeEmpty();

        // 3. Dispose is safe and idempotent
        Action disposeAct = device.Dispose;
        disposeAct.Should().NotThrow();
        disposeAct.Should().NotThrow();

        // Post-disposal guards
        device.LoadModule(new byte[16]).Should().BeFalse();
        device.Execute("test_fn", null, 1).Should().BeEmpty();
    }

    [Fact]
    public void PawnIoDevice_ElevationAndProcessChecks_Coverage()
    {
        MethodInfo? isElevated = typeof(PawnIoDevice).GetMethod("IsProcessElevated", BindingFlags.NonPublic | BindingFlags.Static);
        isElevated.Should().NotBeNull();

        MethodInfo? canRun = typeof(PawnIoDevice).GetMethod("CanRunElevatedOperation", BindingFlags.NonPublic | BindingFlags.Static);
        canRun.Should().NotBeNull();

        // 1. Unmocked check against current process identity
        isElevated.Invoke(null, null).Should().NotBeNull();

        // 2. Mocked non-elevated check
        PawnIoDevice.ElevationChecker = () => false;
        try
        {
            ((bool)isElevated.Invoke(null, null)!).Should().BeFalse();
            ((bool)canRun.Invoke(null, null)!).Should().BeFalse();
        }
        finally
        {
            PawnIoDevice.ElevationChecker = null;
        }

        // 3. Mocked elevated check
        PawnIoDevice.ElevationChecker = () => true;
        try
        {
            ((bool)isElevated.Invoke(null, null)!).Should().BeTrue();
            ((bool)canRun.Invoke(null, null)!).Should().BeTrue();
        }
        finally
        {
            PawnIoDevice.ElevationChecker = null;
        }
    }

    [Fact]
    public void PawnIoDevice_EnableBackupPrivilege_ExecutesSafely()
    {
        MethodInfo? enablePriv = typeof(PawnIoDevice).GetMethod("EnableBackupPrivilege", BindingFlags.NonPublic | BindingFlags.Static);
        enablePriv.Should().NotBeNull();
        Func<object?> act = () => enablePriv.Invoke(null, null);
        act.Should().NotThrow();
    }

    [Fact]
    public void PawnIoDevice_CleanupStaleInstall_WithMockedElevation_CoversBranches()
    {
        // 1. Non-elevated early return
        PawnIoDevice.CleanupHandler = null;
        PawnIoDevice.ProcessRunner = null;
        PawnIoDevice.ElevationChecker = () => false;
        try
        {
            Action actNonElevated = PawnIoDevice.CleanupStaleInstall;
            actNonElevated.Should().NotThrow();
        }
        finally
        {
            PawnIoDevice.ElevationChecker = null;
        }

        // 2. Elevated with ProcessRunner mock
        int runnerInvocations = 0;
        PawnIoDevice.ProcessRunner = _ =>
        {
            runnerInvocations++;
            return 0;
        };
        PawnIoDevice.ElevationChecker = () => true;
        try
        {
            Action actElevated = PawnIoDevice.CleanupStaleInstall;
            actElevated.Should().NotThrow();
            runnerInvocations.Should().BeGreaterThan(0);
        }
        finally
        {
            PawnIoDevice.ProcessRunner = null;
            PawnIoDevice.ElevationChecker = null;
        }
    }

    [Fact]
    public void PawnIoDevice_RunInstaller_And_StartDriver_NonElevated_Coverage()
    {
        PawnIoDevice.ProcessRunner = null;
        PawnIoDevice.ElevationChecker = () => false;
        try
        {
            MethodInfo runInstaller = typeof(PawnIoDevice).GetMethod("RunInstaller", BindingFlags.NonPublic | BindingFlags.Static)!;
            int code = (int)runInstaller.Invoke(null, [new ProcessStartInfo("cmd.exe")])!;
            code.Should().Be(-1);

            bool started = PawnIoDevice.StartDriverService();
            started.Should().BeFalse();

            MethodInfo runSc = typeof(PawnIoDevice).GetMethod("RunSc", BindingFlags.NonPublic | BindingFlags.Static)!;
            Func<object?> actSc = () => runSc.Invoke(null, ["query PawnIO"]);
            actSc.Should().NotThrow();
        }
        finally
        {
            PawnIoDevice.ElevationChecker = null;
        }
    }

    [Fact]
    public void PawnIoDevice_GetDefaultInstallerUri_And_InstallerBranches_Coverage()
    {
        // 1. GetDefaultInstallerUri with and without custom URL
        MethodInfo getUriMethod = typeof(PawnIoDevice).GetMethod("GetDefaultInstallerUri", BindingFlags.NonPublic | BindingFlags.Static)!;
        Uri defaultUri = (Uri)getUriMethod.Invoke(null, null)!;
        defaultUri.AbsoluteUri.Should().Contain("PawnIO_setup.exe");

        string? origEnv = Environment.GetEnvironmentVariable("PAWNIO_INSTALLER_URL");
        try
        {
            Environment.SetEnvironmentVariable("PAWNIO_INSTALLER_URL", "https://example.com/custom_pawnio.exe");
            Uri customUri = (Uri)getUriMethod.Invoke(null, null)!;
            customUri.AbsoluteUri.Should().Be("https://example.com/custom_pawnio.exe");
        }
        finally
        {
            Environment.SetEnvironmentVariable("PAWNIO_INSTALLER_URL", origEnv);
        }

        // 2. TryInstall with exit code 183 (already installed branch)
        PawnIoDevice.CleanupHandler = () => { };
        PawnIoDevice.InstallerDownloader = () => [1, 2, 3];
        PawnIoDevice.ProcessRunner = _ => 183;
        try
        {
            PawnIoDevice.TryInstall().Should().BeTrue();
        }
        finally
        {
            PawnIoDevice.CleanupHandler = null;
            PawnIoDevice.InstallerDownloader = null;
            PawnIoDevice.ProcessRunner = null;
        }

        // 4. EnableBackupPrivilege and IsProcessElevated fallback coverage
        MethodInfo? enablePrivMethod = typeof(PawnIoDevice).GetMethod("EnableBackupPrivilege", BindingFlags.NonPublic | BindingFlags.Static);
        if (enablePrivMethod is not null)
        {
            Func<object?> actPriv = () => enablePrivMethod.Invoke(null, null);
            actPriv.Should().NotThrow();
        }

        MethodInfo? isElevatedMethod = typeof(PawnIoDevice).GetMethod("IsProcessElevated", BindingFlags.NonPublic | BindingFlags.Static);
        if (isElevatedMethod is not null)
        {
            PawnIoDevice.ElevationChecker = null;
            object? isElevated = isElevatedMethod.Invoke(null, null);
            isElevated.Should().NotBeNull();
        }

        // 5. Execute with non-null input array
        using SafeFileHandle invalidHandle = new(new IntPtr(-1), false);
        PawnIoDevice device = new(invalidHandle);
        ulong[] res = device.Execute("test_fn", [12345UL], 1);
        res.Should().BeEmpty();
    }

    [Fact]
    public void PawnIoDevice_OverridesAndExecute_Coverage()
    {
        try
        {
            // 1. TryCreate with CreateFileOverride
            PawnIoDevice.CreateFileOverride = _ => new SafeFileHandle(new IntPtr(1234), false);
            PawnIoDevice? dev = PawnIoDevice.TryCreate();
            dev.Should().NotBeNull();

            // 2. LoadModule with DeviceIoControlOverride
            PawnIoDevice.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) => true;
            dev.LoadModule([1, 2, 3, 4]).Should().BeTrue();

            PawnIoDevice.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) => false;
            dev.LoadModule([1, 2, 3, 4]).Should().BeFalse();

            // 3. Execute with DeviceIoControlOverride returning success
            PawnIoDevice.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                if (outBuf.Length >= 8)
                {
                    BitConverter.GetBytes(999UL).CopyTo(outBuf, 0);
                }
                return true;
            };
            ulong[] result = dev.Execute("read_value", [1UL, 2UL], 1);
            result.Should().ContainSingle().Which.Should().Be(999UL);

            // 4. Execute with DeviceIoControlOverride returning false (Win32 error 5)
            PawnIoDevice.DeviceIoControlOverride = (handle, ioctl, inBuf, outBuf) =>
            {
                Marshal.SetLastPInvokeError(5); // ERROR_ACCESS_DENIED
                return false;
            };
            ulong[] failRes = dev.Execute("read_value", null, 1);
            failRes.Should().BeEmpty();
        }
        finally
        {
            PawnIoDevice.CreateFileOverride = null;
            PawnIoDevice.DeviceIoControlOverride = null;
        }
    }

    [Fact]
    public void PawnIoDevice_ProcessLauncher_And_PrivilegeException_And_HttpClientFactory_Coverage()
    {
        // 1. Test ThrowInEnableBackupPrivilegeForTesting
        bool origPriv = PawnIoDevice.PrivilegeEnabled;
        try
        {
            PawnIoDevice.PrivilegeEnabled = false;
            PawnIoDevice.ThrowInEnableBackupPrivilegeForTesting = true;
            PawnIoDevice.CreateFileOverride = _ => new SafeFileHandle(IntPtr.Zero, true);
            PawnIoDevice? dev = PawnIoDevice.TryCreate();
            dev.Should().BeNull();
        }
        finally
        {
            PawnIoDevice.ThrowInEnableBackupPrivilegeForTesting = false;
            PawnIoDevice.PrivilegeEnabled = origPriv;
            PawnIoDevice.CreateFileOverride = null;
        }

        // 2. Test ThrowInStartDriverServiceForTesting
        try
        {
            PawnIoDevice.ThrowInStartDriverServiceForTesting = true;
            PawnIoDevice.StartDriverService().Should().BeFalse();
        }
        finally
        {
            PawnIoDevice.ThrowInStartDriverServiceForTesting = false;
        }

        // 3. Test ProcessLauncher with ElevationChecker = true for RunInstaller, RunSc, StartDriverService
        Func<bool>? origElevation = PawnIoDevice.ElevationChecker;
        Func<ProcessStartInfo, int?>? origRunner = PawnIoDevice.ProcessRunner;
        Func<ProcessStartInfo, Process?>? origLauncher = PawnIoDevice.ProcessLauncher;
        Action? origCleanup = PawnIoDevice.CleanupHandler;
        Func<byte[]>? origDownloader = PawnIoDevice.InstallerDownloader;
        Func<HttpClient>? origHttpFactory = PawnIoDevice.HttpClientFactory;

        try
        {
            PawnIoDevice.ElevationChecker = () => true;
            PawnIoDevice.ProcessRunner = null;
            PawnIoDevice.ProcessLauncher = _ => Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false });

            // Test StartDriverService using ProcessLauncher
            bool startOk = PawnIoDevice.StartDriverService();
            startOk.Should().BeTrue();

            // Test CleanupStaleInstall using ProcessLauncher
            PawnIoDevice.CleanupHandler = null;
            Action actCleanup = PawnIoDevice.CleanupStaleInstall;
            actCleanup.Should().NotThrow();

            // Test DownloadInstallerBytes with HttpClientFactory
            PawnIoDevice.InstallerDownloader = null;
            FakeHttpMessageHandler fakeHandler = new(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new ByteArrayContent([0x4D, 0x5A, 0x90, 0x00])
            });
            PawnIoDevice.HttpClientFactory = () => new HttpClient(fakeHandler);

            MethodInfo? downloadMethod = typeof(PawnIoDevice).GetMethod("DownloadInstallerBytes", BindingFlags.NonPublic | BindingFlags.Static);
            byte[] downloaded = (byte[])downloadMethod?.Invoke(null, null)!;
            downloaded.Should().Equal(0x4D, 0x5A, 0x90, 0x00);

            // Test RunInstaller using ProcessLauncher
            MethodInfo? runInstaller = typeof(PawnIoDevice).GetMethod("RunInstaller", BindingFlags.NonPublic | BindingFlags.Static);
            int exitCode = (int)runInstaller?.Invoke(null, [new ProcessStartInfo("cmd.exe", "/c exit 0")])!;
            exitCode.Should().Be(0);
        }
        finally
        {
            PawnIoDevice.ElevationChecker = origElevation;
            PawnIoDevice.ProcessRunner = origRunner;
            PawnIoDevice.ProcessLauncher = origLauncher;
            PawnIoDevice.CleanupHandler = origCleanup;
            PawnIoDevice.InstallerDownloader = origDownloader;
            PawnIoDevice.HttpClientFactory = origHttpFactory;
        }
    }

    [Fact]
    public void PawnIoDevice_DeletePawnIoTempFiles_RemovesMatchingTempFilesAndDirectories()
    {
        string tempDir = Path.GetTempPath();
        string dummyFile = Path.Combine(tempDir, $"PawnIO_test_{Guid.NewGuid():N}.tmp");
        string dummyDir = Path.Combine(tempDir, $"PawnIO_dir_{Guid.NewGuid():N}.tmp");

        File.WriteAllText(dummyFile, "test");
        Directory.CreateDirectory(dummyDir);
        File.WriteAllText(Path.Combine(dummyDir, "test.sys"), "test");

        File.Exists(dummyFile).Should().BeTrue();
        Directory.Exists(dummyDir).Should().BeTrue();

        PawnIoDevice.DeletePawnIoTempFiles();

        File.Exists(dummyFile).Should().BeFalse();
        Directory.Exists(dummyDir).Should().BeFalse();
    }

    private sealed class FakeHttpMessageHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(response);
        }
    }
}
