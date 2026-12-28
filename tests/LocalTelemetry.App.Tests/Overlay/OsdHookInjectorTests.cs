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
}