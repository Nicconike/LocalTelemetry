using System.Reflection;
using AwesomeAssertions;
using LocalTelemetry.App.Win32;
using Xunit;

namespace LocalTelemetry.App.Tests.Win32;

public sealed class GlobalHotkeyManagerTests
{
    [Theory]
    [InlineData("Control+Win+F9", true)]
    [InlineData("Windows+Alt+9", true)]
    [InlineData("Ctrl+A+B", false)]
    [InlineData("   ", false)]
    [InlineData("+", false)]
    public void TryParseHotkey_CoversAllModifierAndErrorBranches(string hotkey, bool expected)
    {
        bool ok = GlobalHotkeyManager.TryParseHotkey(hotkey, out uint mods, out uint vk);

        _ = ok.Should().Be(expected);
        if (expected)
        {
            _ = mods.Should().NotBe(0u);
            _ = vk.Should().NotBe(0u);
        }
    }

    [WpfFact]
    public void GlobalHotkeyManager_UpdateHotkeys_WndProc_And_Dispose_WorkSafely()
    {
        using GlobalHotkeyManager manager = new();

        OsdHotkeyAction? fired = null;
        manager.HotkeyPressed += action => fired = action;

        manager.UpdateHotkeys("Ctrl+Shift+F11", "Ctrl+Shift+F12", "Alt+Shift+F10", "Alt+Shift+F9");
        // Calling again with same hotkeys exercises no-op cache path
        manager.UpdateHotkeys("Ctrl+Shift+F11", "Ctrl+Shift+F12", "Alt+Shift+F10", "Alt+Shift+F9");
        // Clearing one hotkey exercises unregister path
        _ = manager.UpdateHotkey(OsdHotkeyAction.Toggle, null);

        // Simulate WM_HOTKEY (0x0312)
        MethodInfo? wndProc = typeof(GlobalHotkeyManager).GetMethod("WndProc", BindingFlags.NonPublic | BindingFlags.Instance);
        Message msg = Message.Create(manager.Handle, 0x0312, new IntPtr((int)OsdHotkeyAction.CyclePreset), IntPtr.Zero);
        _ = wndProc!.Invoke(manager, [msg]);
        _ = fired.Should().Be(OsdHotkeyAction.CyclePreset);

        manager.Dispose();
        manager.Dispose();

        Action actAfterDispose = () => manager.UpdateHotkey(OsdHotkeyAction.Toggle, "Ctrl+Shift+O");
        _ = actAfterDispose.Should().Throw<ObjectDisposedException>();
    }
}