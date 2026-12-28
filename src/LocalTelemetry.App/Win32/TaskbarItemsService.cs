using System.Runtime.Versioning;
using LocalTelemetry.Core.Diagnostics;
using Microsoft.Win32;

namespace LocalTelemetry.App.Win32;

/// <summary>Snapshot of user-configurable Windows 11 taskbar clutter items.</summary>
public sealed record TaskbarItemsState(
    bool WidgetsEnabled,
    bool TaskViewEnabled,
    int SearchMode,
    bool CombineButtonsAlways = true,
    bool WidgetsLocked = false);

/// <summary>Registry and Explorer notification abstraction for Windows taskbar item settings.</summary>
public interface ITaskbarItemsStore
{
    /// <summary>Reads a DWORD value from the specified HKCU subkey.</summary>
    int? ReadDword(string subKeyPath, string valueName);

    /// <summary>Reads a DWORD value from the specified HKLM subkey.</summary>
    int? ReadLocalMachineDword(string subKeyPath, string valueName)
    {
        return null;
    }

    /// <summary>Writes a DWORD value to the specified HKCU subkey.</summary>
    bool WriteDword(string subKeyPath, string valueName, int value);

    /// <summary>Notifies Explorer of taskbar setting changes so the taskbar refreshes immediately.</summary>
    void NotifyTraySettingsChanged();
}

/// <summary>Default HKCU registry and Win32 broadcast store for Windows taskbar items.</summary>
[SupportedOSPlatform("windows")]
public sealed class RegistryTaskbarItemsStore : ITaskbarItemsStore
{
    /// <inheritdoc />
    public int? ReadDword(string subKeyPath, string valueName)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(subKeyPath, writable: false);
            object? raw = key?.GetValue(valueName);
            return raw is int intVal ? intVal : null;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, $"Failed to read Explorer registry value '{subKeyPath}\\{valueName}'");
            return null;
        }
    }

    /// <inheritdoc />
    public int? ReadLocalMachineDword(string subKeyPath, string valueName)
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKeyPath, writable: false);
            object? raw = key?.GetValue(valueName);
            return raw is int intVal ? intVal : null;
        }
        catch (Exception ex)
        {
            Log.Debug(ex, $"Failed to read HKLM registry value '{subKeyPath}\\{valueName}'");
            return null;
        }
    }

    /// <inheritdoc />
    public bool WriteDword(string subKeyPath, string valueName, int value)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(subKeyPath, writable: true);
            if (key is null)
            {
                return false;
            }

            key.SetValue(valueName, value, RegistryValueKind.DWord);
            return true;
        }
        catch (UnauthorizedAccessException ex)
        {
            Log.Debug($"Windows blocked write to '{subKeyPath}\\{valueName}'={value}: {ex.Message}");
            return false;
        }
        catch (Exception ex)
        {
            Log.Warn(ex, $"Failed to write Explorer registry value '{subKeyPath}\\{valueName}'={value}");
            return false;
        }
    }

    /// <inheritdoc />
    public void NotifyTraySettingsChanged()
    {
        BroadcastSettingChange("TraySettings");
        BroadcastSettingChange("ShellState");
    }

    private static void BroadcastSettingChange(string area)
    {
        try
        {
            _ = NativeMethods.SendMessageTimeout(
                NativeMethods.HWND_BROADCAST,
                NativeMethods.WM_SETTINGCHANGE,
                UIntPtr.Zero,
                area,
                NativeMethods.SMTO_ABORTIFHUNG,
                1000,
                out _);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, $"Failed to broadcast WM_SETTINGCHANGE for {area}");
        }
    }
}

/// <summary>Reads and updates Windows taskbar clutter items (Widgets, Task view, Search).</summary>
[SupportedOSPlatform("windows")]
public sealed class TaskbarItemsService(ITaskbarItemsStore? store = null)
{
    internal const string ExplorerAdvancedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    internal const string SearchKey = @"Software\Microsoft\Windows\CurrentVersion\Search";
    internal const string WidgetsPolicyKey = @"SOFTWARE\Policies\Microsoft\Dsh";
    internal const string WidgetsPolicyValue = "AllowNewsAndInterests";
    internal const string WidgetsKey = "TaskbarDa";
    internal const string TaskViewKey = "ShowTaskViewButton";
    internal const string SearchModeKey = "SearchboxTaskbarMode";
    internal const string CombineButtonsKey = "TaskbarGlomLevel";

    private readonly ITaskbarItemsStore _store = store ?? new RegistryTaskbarItemsStore();
    private bool _widgetsWriteBlocked;

    /// <summary>Reads the current enabled/mode state of Windows taskbar items.</summary>
    public TaskbarItemsState GetState()
    {
        bool policyDisabled = _store.ReadLocalMachineDword(WidgetsPolicyKey, WidgetsPolicyValue) == 0;
        bool widgetsLocked = policyDisabled || _widgetsWriteBlocked;
        bool widgetsEnabled = !policyDisabled && (_store.ReadDword(ExplorerAdvancedKey, WidgetsKey) ?? 1) != 0;
        bool taskViewEnabled = (_store.ReadDword(ExplorerAdvancedKey, TaskViewKey) ?? 1) != 0;
        int searchMode = Math.Clamp(_store.ReadDword(SearchKey, SearchModeKey) ?? 1, 0, 3);
        // TaskbarGlomLevel: 0 = Always combine (default on Win11), 1 = When full, 2 = Never
        bool combineButtonsAlways = (_store.ReadDword(ExplorerAdvancedKey, CombineButtonsKey) ?? 0) == 0;
        return new TaskbarItemsState(widgetsEnabled, taskViewEnabled, searchMode, combineButtonsAlways, widgetsLocked);
    }

    /// <summary>Updates a single taskbar item setting and notifies Explorer to refresh.</summary>
    /// <returns>True if the item identifier was recognized and applied.</returns>
    public bool SetItem(string item, int value)
    {
        bool written;
        switch (item)
        {
            case "widgets":
                written = _store.WriteDword(ExplorerAdvancedKey, WidgetsKey, value != 0 ? 1 : 0);
                if (!written)
                {
                    _widgetsWriteBlocked = true;
                }
                break;
            case "taskView":
                written = _store.WriteDword(ExplorerAdvancedKey, TaskViewKey, value != 0 ? 1 : 0);
                break;
            case "searchMode":
                written = _store.WriteDword(SearchKey, SearchModeKey, Math.Clamp(value, 0, 3));
                break;
            case "combineButtons":
                written = _store.WriteDword(ExplorerAdvancedKey, CombineButtonsKey, value != 0 ? 0 : 2);
                break;
            default:
                return false;
        }

        if (!written)
        {
            return false;
        }

        _store.NotifyTraySettingsChanged();
        return true;
    }
}