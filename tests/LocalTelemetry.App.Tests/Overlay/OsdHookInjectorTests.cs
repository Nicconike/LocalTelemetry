using AwesomeAssertions;
using LocalTelemetry.App.Overlay;
using Xunit;

namespace LocalTelemetry.App.Tests.Overlay;

public sealed class OsdHookInjectorTests
{
    [Fact]
    public void OsdHookInjector_TryEnsureInjected_HandlesGuardsAndOverrides()
    {
        OsdHookInjector injector = new();
        _ = OsdHookInjector.HookDllPath.Should().EndWith("LocalTelemetry.OsdHook.dll");
        _ = OsdHookInjector.VulkanLayerJsonPath.Should().EndWith("LocalTelemetry_VulkanLayer.json");

        injector.SyncVulkanImplicitLayer(false);
        _ = injector.TryEnsureInjected(0, "game").Should().BeFalse();
        _ = injector.TryEnsureInjected(4, "game").Should().BeFalse();
        _ = injector.TryEnsureInjected(1234, "").Should().BeFalse();

        injector.DllExistsOverride = () => false;
        _ = injector.IsHookDllAvailable.Should().BeFalse();
        _ = injector.TryEnsureInjected(1234, "cs2").Should().BeFalse();

        injector.DllExistsOverride = () => true;
        injector.InjectActionOverride = (_, _) => false;
        _ = injector.TryEnsureInjected(1234, "cs2").Should().BeFalse();
        _ = injector.IsInjected(1234).Should().BeFalse();

        int injectCalls = 0;
        injector.InjectActionOverride = (_, _) =>
        {
            injectCalls++;
            return true;
        };
        _ = injector.TryEnsureInjected(1234, "cs2").Should().BeTrue();
        _ = injector.IsInjected(1234).Should().BeTrue();
        _ = injector.TryEnsureInjected(1234, "cs2").Should().BeTrue();
        _ = injectCalls.Should().Be(1);
    }

    [Fact]
    public void OsdHookInjector_InjectRemoteDllAndSyncVulkanLayer_HandlesMissingNativeFilesSafely()
    {
        OsdHookInjector injector = new()
        {
            DllExistsOverride = () => true,
        };

        // Calling InjectRemoteDll on current process with non-existent LocalTelemetry.OsdHook.dll
        // executes OpenProcess -> VirtualAllocEx -> WriteProcessMemory -> CreateRemoteThread(LoadLibraryW)
        // cleanly and returns false when LoadLibraryW returns NULL.
        _ = injector.TryEnsureInjected(Environment.ProcessId, "self.exe").Should().BeFalse();

        string jsonPath = OsdHookInjector.VulkanLayerJsonPath;
        bool createdTempJson = false;
        try
        {
            if (!File.Exists(jsonPath))
            {
                File.WriteAllText(jsonPath, "{}");
                createdTempJson = true;
            }

            injector.SyncVulkanImplicitLayer(true);
            injector.SyncVulkanImplicitLayer(false);
        }
        finally
        {
            if (createdTempJson && File.Exists(jsonPath))
            {
                File.Delete(jsonPath);
            }
        }
    }
}