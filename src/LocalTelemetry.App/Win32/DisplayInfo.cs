using System.Runtime.Versioning;
using LocalTelemetry.Core.Diagnostics;

namespace LocalTelemetry.App.Win32;

/// <summary>
/// Represents a physical display monitor and its associated Windows taskbar window.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed record DisplayInfo
{
    /// <summary>Unique identifier used in settings (e.g. <c>"primary"</c>, <c>"display_2"</c>).</summary>
    public string Id { get; init; } = "primary";

    /// <summary>0-based display index (0 is always primary).</summary>
    public int Index { get; init; }

    /// <summary>System device name (e.g. <c>\\.\DISPLAY1</c>).</summary>
    public string DeviceName { get; init; } = string.Empty;

    /// <summary>User-friendly label (e.g. <c>Primary Display (2048 x 1280)</c>).</summary>
    public string FriendlyName { get; init; } = string.Empty;

    /// <summary>Whether this is the primary Windows display.</summary>
    public bool IsPrimary { get; init; }

    /// <summary>Display monitor virtual desktop rectangle.</summary>
    public Rectangle Bounds { get; init; }

    /// <summary>Display monitor working area rectangle excluding the taskbar.</summary>
    public Rectangle WorkingArea { get; init; }

    /// <summary>Handle to the taskbar window for this display (<c>Shell_TrayWnd</c> or <c>Shell_SecondaryTrayWnd</c>).</summary>
    public IntPtr TaskbarHwnd { get; set; } = IntPtr.Zero;

    /// <summary>Whether a valid taskbar window was discovered for this display.</summary>
    public bool HasTaskbar => TaskbarHwnd != IntPtr.Zero && (SkipIsWindowCheckForTesting || NativeMethods.IsWindow(TaskbarHwnd));

    internal static bool SkipIsWindowCheckForTesting { get; set; }

    // Test seam
    internal static Func<List<DisplayInfo>>? EnumerateDisplaysOverride { get; set; }

    internal readonly record struct DisplayScreenSnapshot(
        string DeviceName,
        bool IsPrimary,
        Rectangle Bounds,
        Rectangle WorkingArea);

    /// <summary>
    /// Enumerates all currently connected displays and resolves their taskbar windows.
    /// </summary>
    /// <returns>List of displays with Primary first, followed by secondary monitors.</returns>
    public static List<DisplayInfo> EnumerateDisplays()
    {
        if (EnumerateDisplaysOverride is not null)
        {
            return EnumerateDisplaysOverride();
        }

        try
        {
            Screen[]? screens = Screen.AllScreens;
            if (screens is null || screens.Length == 0)
            {
                return [];
            }

            IntPtr primaryTray = TaskbarEmbedder.FindExplorerTrayWnd();
            List<nint> secondaryTrays = TaskbarEmbedder.FindExplorerSecondaryTrayWnds();
            List<(Rectangle Bounds, nint Hwnd)> secondaryBounds = [];
            foreach (nint secHwnd in secondaryTrays)
            {
                if (NativeMethods.GetWindowRect(secHwnd, out NativeMethods.Rect rect))
                {
                    secondaryBounds.Add((new Rectangle(rect.Left, rect.Top, rect.Width, rect.Height), secHwnd));
                }
            }

            DisplayScreenSnapshot[] snapshots = screens
                .Select(static s => new DisplayScreenSnapshot(s.DeviceName, s.Primary, s.Bounds, s.WorkingArea))
                .ToArray();
            return BuildDisplayList(snapshots, primaryTray, secondaryBounds);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to enumerate connected displays");
            return [];
        }
    }

    internal static List<DisplayInfo> BuildDisplayList(
        IReadOnlyList<DisplayScreenSnapshot> screens,
        IntPtr primaryTray,
        IReadOnlyList<(Rectangle Bounds, nint Hwnd)> secondaryTrays)
    {
        List<DisplayInfo> result = [];
        if (screens.Count == 0)
        {
            return result;
        }

        Dictionary<int, nint> secondaryTrayMap = [];
        foreach ((Rectangle rect, nint secHwnd) in secondaryTrays)
        {
            for (int i = 0; i < screens.Count; i++)
            {
                if (!screens[i].IsPrimary && screens[i].Bounds.IntersectsWith(rect) && !secondaryTrayMap.ContainsKey(i))
                {
                    secondaryTrayMap[i] = secHwnd;
                    break;
                }
            }
        }

        int primaryIdx = 0;
        for (int i = 0; i < screens.Count; i++)
        {
            if (screens[i].IsPrimary)
            {
                primaryIdx = i;
                break;
            }
        }

        DisplayScreenSnapshot primaryScreen = screens[primaryIdx];
        result.Add(new DisplayInfo
        {
            Id = "primary",
            Index = 0,
            DeviceName = primaryScreen.DeviceName,
            FriendlyName = $"Display 1 (Primary - {primaryScreen.Bounds.Width} x {primaryScreen.Bounds.Height})",
            IsPrimary = true,
            Bounds = primaryScreen.Bounds,
            WorkingArea = primaryScreen.WorkingArea,
            TaskbarHwnd = primaryTray
        });

        int secIdx = 1;
        for (int i = 0; i < screens.Count; i++)
        {
            if (i == primaryIdx)
            {
                continue;
            }

            DisplayScreenSnapshot screen = screens[i];
            int displayNum = secIdx + 1;
            secondaryTrayMap.TryGetValue(i, out nint trayHwnd);

            result.Add(new DisplayInfo
            {
                Id = $"display_{displayNum}",
                Index = secIdx,
                DeviceName = screen.DeviceName,
                FriendlyName = $"Display {displayNum} ({screen.Bounds.Width} x {screen.Bounds.Height})",
                IsPrimary = false,
                Bounds = screen.Bounds,
                WorkingArea = screen.WorkingArea,
                TaskbarHwnd = trayHwnd
            });
            secIdx++;
        }

        return result;
    }
}