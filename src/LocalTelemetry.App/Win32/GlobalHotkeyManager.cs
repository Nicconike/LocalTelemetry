using System.Runtime.Versioning;
using LocalTelemetry.Core.Diagnostics;

namespace LocalTelemetry.App.Win32;

/// <summary>Actions that can be bound to system-wide Gaming OSD hotkeys.</summary>
public enum OsdHotkeyAction
{
    /// <summary>Toggle On-Screen Display (OSD) visibility.</summary>
    Toggle = 0x4C54,

    /// <summary>Cycle through On-Screen Display (OSD) presets.</summary>
    CyclePreset = 0x4C55,

    /// <summary>Reset accumulated benchmark/lows statistics.</summary>
    ResetStats = 0x4C56,

    /// <summary>Start or stop CSV benchmark frame-time recording.</summary>
    ToggleBenchmark = 0x4C57,
}

/// <summary>
/// Registers and listens for system-wide Win32 global hotkeys without stealing focus.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GlobalHotkeyManager : NativeWindow, IDisposable
{
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly Dictionary<OsdHotkeyAction, string> _registeredHotkeys = [];
    private bool _disposed;

    /// <summary>Fired when any registered OSD hotkey is pressed.</summary>
    public event Action<OsdHotkeyAction>? HotkeyPressed;

    /// <summary>Initializes the hidden message-only window for hotkey notifications.</summary>
    public GlobalHotkeyManager()
    {
        CreateParams cp = new()
        {
            Caption = "LocalTelemetry_HotkeySink",
            Parent = HwndMessage,
        };
        CreateHandle(cp);
    }

    /// <summary>
    /// Parses a human-readable hotkey string (e.g. <c>"Ctrl+Shift+O"</c>) into Win32 modifier flags and a virtual key code.
    /// </summary>
    public static bool TryParseHotkey(string? hotkey, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(hotkey))
        {
            return false;
        }

        string[] parts = hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        string? keyToken = null;
        foreach (string part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= NativeMethods.MOD_CONTROL;
            }
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= NativeMethods.MOD_SHIFT;
            }
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= NativeMethods.MOD_ALT;
            }
            else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                     part.Equals("Windows", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= NativeMethods.MOD_WIN;
            }
            else
            {
                if (keyToken is not null)
                {
                    return false;
                }
                keyToken = part;
            }
        }

        if (string.IsNullOrEmpty(keyToken) || modifiers == 0)
        {
            return false;
        }

        if (keyToken.Length == 1)
        {
            char ch = char.ToUpperInvariant(keyToken[0]);
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                virtualKey = ch;
                return true;
            }
        }

        if (Enum.TryParse(keyToken, ignoreCase: true, out Keys parsedKey) && parsedKey != Keys.None)
        {
            virtualKey = (uint)parsedKey;
            return true;
        }

        return false;
    }

    /// <summary>Updates all Gaming OSD global hotkeys in one call.</summary>
    public void UpdateHotkeys(string? toggleHotkey, string? cyclePresetHotkey, string? resetStatsHotkey, string? toggleBenchmarkHotkey = null)
    {
        bool okToggle = UpdateHotkey(OsdHotkeyAction.Toggle, toggleHotkey);
        bool okPreset = UpdateHotkey(OsdHotkeyAction.CyclePreset, cyclePresetHotkey);
        bool okReset = UpdateHotkey(OsdHotkeyAction.ResetStats, resetStatsHotkey);
        bool okBench = UpdateHotkey(OsdHotkeyAction.ToggleBenchmark, toggleBenchmarkHotkey);
        if (okToggle || okPreset || okReset || okBench)
        {
            Log.Info("Registered OSD hotkeys");
        }
    }

    /// <summary>
    /// Registers (or re-registers) a specific global hotkey action.
    /// </summary>
    public bool UpdateHotkey(OsdHotkeyAction action, string? hotkey)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        string normalized = hotkey?.Trim() ?? string.Empty;
        if (_registeredHotkeys.TryGetValue(action, out string? existing) &&
            string.Equals(existing, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        Unregister(action);

        if (string.IsNullOrEmpty(normalized))
        {
            return false;
        }

        if (!TryParseHotkey(normalized, out uint modifiers, out uint vk))
        {
            Log.Warn($"Invalid OSD {action} hotkey '{hotkey}'; shortcut disabled.");
            return false;
        }

        if (Handle == IntPtr.Zero)
        {
            return false;
        }

        if (NativeMethods.RegisterHotKey(Handle, (int)action, modifiers | NativeMethods.MOD_NOREPEAT, vk))
        {
            _registeredHotkeys[action] = normalized;
            Log.Debug($"Registered OSD {action} global hotkey: {normalized}");
            return true;
        }

        Log.Warn($"Failed to register OSD {action} global hotkey '{normalized}' (may already be in use).");
        return false;
    }

    /// <summary>Unregisters a single global hotkey action.</summary>
    public void Unregister(OsdHotkeyAction action)
    {
        if (_registeredHotkeys.Remove(action) && Handle != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(Handle, (int)action);
        }
    }

    /// <summary>Unregisters all active global hotkeys.</summary>
    public void UnregisterAll()
    {
        foreach (OsdHotkeyAction action in _registeredHotkeys.Keys.ToArray())
        {
            Unregister(action);
        }
    }

    /// <inheritdoc/>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (Enum.IsDefined(typeof(OsdHotkeyAction), id))
            {
                HotkeyPressed?.Invoke((OsdHotkeyAction)id);
                return;
            }
        }

        base.WndProc(ref m);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterAll();
        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }
}