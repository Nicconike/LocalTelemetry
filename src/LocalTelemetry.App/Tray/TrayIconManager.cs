using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.App.Tray;

/// <summary>
/// Manages the Windows notification area (system tray) icon, its context menu,
/// and tooltip updates driven by telemetry snapshots.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class TrayIconManager : IDisposable
{
    private readonly NotifyIcon _tray;
    private readonly Icon _baseIcon;
    private readonly HiddenMenuOwnerForm _menuOwner;

    private ToolStripMenuItem? _trayOverlayToggleItem;
    private ToolStripMenuItem? _trayGamingOsdToggleItem;
    private ToolStripMenuItem? _overlayOverlayToggleItem;
    private ContextMenuStrip? _overlayContextMenu;
    private IntPtr _mouseHook = IntPtr.Zero;
    private readonly NativeMethods.LowLevelMouseHookCallback _mouseHookProc;
    private ContextMenuStrip? _activeContextMenu;

    public event Action? OpenSettingsRequested;
    public event Action? QuitRequested;
    public event Action? ToggleOverlayRequested;
    public event Action? ToggleGamingOsdRequested;
    public event Action? TaskManagerRequested;
    public event Action? TaskbarCreated;
    public event Action? OverlayContextMenuClosed;
    internal void RaiseTaskbarCreated()
    {
        TaskbarCreated?.Invoke();
    }

    internal static bool SkipUiForTesting { get; set; }
    internal static bool SkipForegroundForTesting { get; set; }

    // Constructor
    public TrayIconManager()
    {
        try
        {
            _baseIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to extract application icon");
            _baseIcon = SystemIcons.Application;
        }

        // Dedicated top-level message window to own popup menus, handle outside-click dismissal, and catch TaskbarCreated broadcast
        _menuOwner = new HiddenMenuOwnerForm();
        _menuOwner.TaskbarCreated += () => TaskbarCreated?.Invoke();
        _mouseHookProc = MouseHookCallback;
        if (!SkipUiForTesting)
        {
            _menuOwner.Show();
        }

        _tray = new NotifyIcon
        {
            Text = "LocalTelemetry",
            Visible = !SkipUiForTesting,
            Icon = _baseIcon,
        };

        BuildTrayContextMenu();
        BuildOverlayContextMenu();

        _tray.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke();
        _menuOwner.ShowSettingsRequested += () => OpenSettingsRequested?.Invoke();
    }

    /// <summary>
    /// Shows the overlay dark context menu at the specified screen coordinates.
    /// Uses the top-level owner window and standard Windows focus patterns so clicking
    /// outside immediately dismisses the menu cleanly.
    /// </summary>
    public void ShowOverlayContextMenu(Point screenPos)
    {
        if (_overlayContextMenu is null)
        {
            Log.Error("Cannot display overlay context menu (_overlayContextMenu is null)");
            return;
        }

        try
        {
            Log.Debug($"Overlay context menu opened at ({screenPos.X}, {screenPos.Y})");
            if (!SkipUiForTesting)
            {
                if (_overlayContextMenu.Visible)
                {
                    _overlayContextMenu.Close();
                }
                if (!SkipForegroundForTesting)
                {
                    NativeMethods.SetForegroundWindow(_menuOwner.Handle);
                }
                _overlayContextMenu.Show(screenPos);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, $"Failed to display overlay context menu at ({screenPos.X}, {screenPos.Y})");
        }
    }

    /// <summary>Gets whether the overlay context menu is currently open and visible.</summary>
    public bool IsOverlayContextMenuOpen => _overlayContextMenu?.Visible == true;

    /// <summary>Gets the current screen bounds of the overlay context menu in physical screen pixels, or empty if not open.</summary>
    public Rectangle OverlayContextMenuBounds => _overlayContextMenu switch
    {
        { Visible: true } menu => menu.Handle != IntPtr.Zero &&
            NativeMethods.GetWindowRect(menu.Handle, out NativeMethods.Rect rect)
            ? new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top)
            : menu.Bounds,
        _ => Rectangle.Empty,
    };

    /// <summary>Checks whether a screen point in physical coordinates is inside the overlay context menu.</summary>
    internal bool IsPointInsideOverlayContextMenu(NativeMethods.Point pt)
    {
        if (_overlayContextMenu is null || !_overlayContextMenu.Visible)
        {
            return false;
        }

        if (_overlayContextMenu.Handle != IntPtr.Zero &&
            NativeMethods.GetWindowRect(_overlayContextMenu.Handle, out NativeMethods.Rect rect))
        {
            return pt.X >= rect.Left && pt.X <= rect.Right && pt.Y >= rect.Top && pt.Y <= rect.Bottom;
        }

        Point clickPt = new(pt.X, pt.Y);
        return _overlayContextMenu.Bounds.Contains(clickPt);
    }

    /// <summary>Closes the overlay context menu if it is currently open.</summary>
    public void CloseOverlayContextMenu()
    {
        if (_overlayContextMenu?.Visible == true)
        {
            _overlayContextMenu.Close();
        }
    }

    /// <summary>Updates the notification area icon visibility.</summary>
    public void SetTrayVisible(bool visible)
    {
        if (SkipUiForTesting)
        {
            _tray.Visible = false;
            return;
        }
        if (_tray.Visible != visible)
        {
            _tray.Visible = visible;
        }
    }

    /// <summary>Updates the checked state and text of the 'Show/Hide Overlay' menu item.</summary>
    public void SetOverlayVisible(bool visible)
    {
        string text = visible ? "Hide Overlay" : "Show Overlay";
        if (_trayOverlayToggleItem is not null)
        {
            _trayOverlayToggleItem.Checked = visible;
            _trayOverlayToggleItem.Text = text;
        }
        if (_overlayOverlayToggleItem is not null)
        {
            _overlayOverlayToggleItem.Checked = visible;
            _overlayOverlayToggleItem.Text = text;
        }
    }

    /// <summary>Updates the checked state and visibility of the 'Show/Hide Gaming OSD' menu item.</summary>
    public void SetGamingOsdVisible(bool enabled)
    {
        if (_trayGamingOsdToggleItem is not null)
        {
            _trayGamingOsdToggleItem.Visible = enabled;
            _trayGamingOsdToggleItem.Checked = enabled;
            _trayGamingOsdToggleItem.Text = enabled ? "Hide Gaming OSD" : "Show Gaming OSD";
        }
    }

    private void BuildTrayContextMenu()
    {
        ContextMenuStrip ctx = CreateBaseContextMenu();

        ToolStripMenuItem statusHeader = new("LocalTelemetry")
        {
            Enabled = false,
            ForeColor = Color.FromArgb(142, 142, 147),
            Font = new Font("Calibri", 10f, FontStyle.Bold)
        };

        _trayOverlayToggleItem = new ToolStripMenuItem("Hide Overlay", null, (_, _) =>
        {
            Log.Info("User toggled overlay visibility from tray menu");
            ToggleOverlayRequested?.Invoke();
        })
        {
            Checked = true,
            CheckOnClick = false,
            ForeColor = Color.White
        };

        _trayGamingOsdToggleItem = new ToolStripMenuItem("Show Gaming OSD", null, (_, _) =>
        {
            Log.Info("User toggled Gaming OSD visibility from tray menu");
            ToggleGamingOsdRequested?.Invoke();
        })
        {
            Checked = false,
            CheckOnClick = false,
            ForeColor = Color.White
        };

        ToolStripMenuItem settingsItem = new("Open Settings", null, (_, _) =>
        {
            Log.Info("User clicked 'Open Settings' from tray menu");
            OpenSettingsRequested?.Invoke();
        })
        {
            ForeColor = Color.White
        };

        ToolStripMenuItem quitItem = new("Quit", null, (_, _) =>
        {
            Log.Info("User clicked 'Quit' from tray menu");
            QuitRequested?.Invoke();
        })
        {
            ForeColor = Color.FromArgb(255, 69, 58)
        };

        ctx.Items.Add(statusHeader);
        ctx.Items.Add(new ToolStripSeparator());
        ctx.Items.Add(_trayOverlayToggleItem);
        ctx.Items.Add(_trayGamingOsdToggleItem);
        ctx.Items.Add(settingsItem);
        ctx.Items.Add(new ToolStripSeparator());
        ctx.Items.Add(quitItem);

        _tray.ContextMenuStrip = ctx;
    }

    private void BuildOverlayContextMenu()
    {
        ContextMenuStrip ctx = CreateBaseContextMenu();

        ToolStripMenuItem statusHeader = new("LocalTelemetry")
        {
            Enabled = false,
            ForeColor = Color.FromArgb(142, 142, 147),
            Font = new Font("Calibri", 10f, FontStyle.Bold)
        };

        _overlayOverlayToggleItem = new ToolStripMenuItem("Hide Overlay", null, (_, _) =>
        {
            Log.Info("User toggled overlay visibility from overlay context menu");
            ToggleOverlayRequested?.Invoke();
        })
        {
            Checked = true,
            CheckOnClick = false,
            ForeColor = Color.White
        };

        ToolStripMenuItem settingsItem = new("Open Settings", null, (_, _) =>
        {
            Log.Info("User clicked 'Open Settings' from overlay context menu");
            OpenSettingsRequested?.Invoke();
        })
        {
            ForeColor = Color.White
        };

        ToolStripMenuItem taskmgrItem = new("Task Manager", null, (_, _) =>
        {
            Log.Info("User clicked 'Task Manager' from overlay context menu");
            TaskManagerRequested?.Invoke();
        })
        {
            ForeColor = Color.White
        };

        ToolStripMenuItem quitItem = new("Quit", null, (_, _) =>
        {
            Log.Info("User clicked 'Quit' from overlay context menu");
            QuitRequested?.Invoke();
        })
        {
            ForeColor = Color.FromArgb(255, 69, 58)
        };

        ctx.Items.Add(statusHeader);
        ctx.Items.Add(new ToolStripSeparator());
        ctx.Items.Add(_overlayOverlayToggleItem);
        ctx.Items.Add(settingsItem);
        ctx.Items.Add(taskmgrItem);
        ctx.Items.Add(new ToolStripSeparator());
        ctx.Items.Add(quitItem);

        _overlayContextMenu = ctx;
    }

    private ContextMenuStrip CreateBaseContextMenu()
    {
        ContextMenuStrip ctx = new()
        {
            Renderer = new DarkTrayRenderer(),
            ShowImageMargin = false,
            AutoClose = true,
            Font = new Font("Calibri", 10.5f, FontStyle.Regular),
            BackColor = Color.FromArgb(28, 28, 30),
            ForeColor = Color.FromArgb(235, 235, 245),
            Padding = new Padding(6, 6, 6, 6)
        };

        ctx.Opened += (_, _) =>
        {
            try
            {
                int cornerPref = 2; // DWMWCP_ROUND
                int hrCorner = NativeMethods.DwmSetWindowAttribute(ctx.Handle, 33, ref cornerPref, sizeof(int));
                int darkMode = 1; // DWMWA_USE_IMMERSIVE_DARK_MODE
                int hrDark = NativeMethods.DwmSetWindowAttribute(ctx.Handle, 20, ref darkMode, sizeof(int));
                if (hrCorner != 0 || hrDark != 0)
                {
                    Log.Debug($"DwmSetWindowAttribute returned hrCorner=0x{hrCorner:X8}, hrDark=0x{hrDark:X8}");
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "DWM styling failed on context menu");
            }

            _activeContextMenu = ctx;
            if (ReferenceEquals(ctx, _overlayContextMenu))
            {
                InstallOutsideClickHook();
            }
        };

        ctx.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeContextMenu, ctx))
            {
                _activeContextMenu = null;
            }
            UninstallOutsideClickHook();
            try
            {
                NativeMethods.PostMessage(_menuOwner.Handle, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to post null message after context menu close");
            }
            if (ReferenceEquals(ctx, _overlayContextMenu))
            {
                OverlayContextMenuClosed?.Invoke();
            }
        };

        return ctx;
    }

    private void InstallOutsideClickHook()
    {
        if (SkipUiForTesting || _mouseHook != IntPtr.Zero)
        {
            return;
        }

        try
        {
            IntPtr moduleHandle = NativeMethods.GetModuleHandle(null);

            _mouseHook = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_MOUSE_LL,
                _mouseHookProc,
                moduleHandle,
                0);

            if (_mouseHook == IntPtr.Zero)
            {
                Log.Debug("Failed to install low-level mouse hook for context menu outside-click dismissal");
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Exception while installing mouse hook for context menu");
        }
    }

    private void UninstallOutsideClickHook()
    {
        if (_mouseHook != IntPtr.Zero)
        {
            try
            {
                NativeMethods.UnhookWindowsHookEx(_mouseHook);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Exception while removing mouse hook for context menu");
            }
            finally
            {
                _mouseHook = IntPtr.Zero;
            }
        }
    }

    private static bool IsDismissMouseButtonMessage(int msg)
    {
        return msg is NativeMethods.WM_LBUTTONDOWN or NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_MBUTTONDOWN
            or NativeMethods.WM_NCLBUTTONDOWN or NativeMethods.WM_NCRBUTTONDOWN or NativeMethods.WM_NCMBUTTONDOWN;
    }

    private static void DismissIfClickedOutside(ContextMenuStrip menu, IntPtr lParam)
    {
        try
        {
            NativeMethods.MsllHookStruct hookStruct = Marshal.PtrToStructure<NativeMethods.MsllHookStruct>(lParam);
            if (menu.Handle != IntPtr.Zero && NativeMethods.GetWindowRect(menu.Handle, out NativeMethods.Rect rect))
            {
                if (hookStruct.pt.X < rect.Left || hookStruct.pt.X > rect.Right ||
                    hookStruct.pt.Y < rect.Top || hookStruct.pt.Y > rect.Bottom)
                {
                    CloseMenu(menu);
                }
            }
            else
            {
                Point clickPt = new(hookStruct.pt.X, hookStruct.pt.Y);
                if (!menu.Bounds.Contains(clickPt))
                {
                    CloseMenu(menu);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Error processing mouse hook click for context menu dismissal");
        }
    }

    private static void CloseMenu(ContextMenuStrip menu)
    {
        if (menu.InvokeRequired)
        {
            menu.BeginInvoke(new Action(menu.Close));
        }
        else
        {
            menu.Close();
        }
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _activeContextMenu is { Visible: true } menu && IsDismissMouseButtonMessage(wParam.ToInt32()))
        {
            DismissIfClickedOutside(menu, lParam);
        }
        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    // Updates & Notifications
    /// <summary>Updates the notification area icon tooltip with current CPU, RAM, and GPU readings.</summary>
    public void Update(TelemetrySnapshot? s)
    {
        if (s is null || !_tray.Visible)
        {
            return;
        }

        try
        {
            _tray.Text = FormatTooltip(s);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Notification tooltip update failed");
        }
    }

    private static string FormatTooltip(TelemetrySnapshot s)
    {
        string text = $"CPU {s.CpuUsagePct:F0}%  RAM {s.RamUsagePct:F0}%  GPU {s.GpuUsagePct:F0}%";
        return text.Length > 63 ? text[..63] : text;
    }

    internal Action<int, string, string, ToolTipIcon>? BalloonTipOverride { get; set; }

    /// <summary>Displays a notification balloon tip from the system tray icon.</summary>
    /// <param name="title">Notification title.</param>
    /// <param name="text">Notification message text.</param>
    /// <param name="icon">Icon style to display.</param>
    public void ShowBalloonTip(string title, string text, ToolTipIcon icon = ToolTipIcon.Warning)
    {
        if (BalloonTipOverride is not null)
        {
            BalloonTipOverride(4000, title, text, icon);
            return;
        }

        if (SkipUiForTesting || !_tray.Visible)
        {
            return;
        }

        try
        {
            _tray.ShowBalloonTip(4000, title, text, icon);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to display tray balloon tip");
        }
    }

    // Disposal
    /// <summary>Releases the tray icon and its associated resources.</summary>
    public void Dispose()
    {
        UninstallOutsideClickHook();
        _tray.Visible = false;
        _tray.Icon = null;
        _baseIcon.Dispose();
        _tray.Dispose();
        _overlayContextMenu?.Dispose();
        _menuOwner.Dispose();
    }
}

// Dark Menu Styling
internal sealed class DarkTrayRenderer : ToolStripProfessionalRenderer
{
    public DarkTrayRenderer() : base(new TrayMenuTheme()) { }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        Rectangle rect = new(e.TextRectangle.X + 4, e.TextRectangle.Y, Math.Max(0, e.TextRectangle.Width - 4), e.TextRectangle.Height);
        Color textColor = e.Item.Enabled ? e.Item.ForeColor : Color.FromArgb(142, 142, 147);
        TextRenderer.DrawText(
            e.Graphics,
            e.Text,
            e.TextFont,
            rect,
            textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Enabled)
        {
            return;
        }

        if (e.Item.Selected)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using SolidBrush brush = new(Color.FromArgb(44, 44, 46)); // #2C2C2E modern hover selection
            using GraphicsPath path = new();
            int r = 6;
            Rectangle rect = new(2, 1, e.Item.Width - 4, e.Item.Height - 2);
            path.AddArc(rect.X, rect.Y, r * 2, r * 2, 180, 90);
            path.AddArc(rect.Right - r * 2, rect.Y, r * 2, r * 2, 270, 90);
            path.AddArc(rect.Right - r * 2, rect.Bottom - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(rect.X, rect.Bottom - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            e.Graphics.FillPath(brush, path);
        }
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using Pen pen = new(Color.FromArgb(44, 44, 46), 1); // #2C2C2E divider line
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
    }
}

internal sealed class TrayMenuTheme : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Color.FromArgb(28, 28, 30);
    public override Color MenuItemSelected => Color.FromArgb(44, 44, 46);
    public override Color MenuItemSelectedGradientBegin => Color.FromArgb(44, 44, 46);
    public override Color MenuItemSelectedGradientEnd => Color.FromArgb(44, 44, 46);
    public override Color MenuItemBorder => Color.Transparent;
    public override Color MenuBorder => Color.FromArgb(56, 56, 58);
    public override Color SeparatorDark => Color.FromArgb(44, 44, 46);
    public override Color ImageMarginGradientBegin => Color.FromArgb(28, 28, 30);
    public override Color ImageMarginGradientMiddle => Color.FromArgb(28, 28, 30);
    public override Color ImageMarginGradientEnd => Color.FromArgb(28, 28, 30);
}

internal sealed class HiddenMenuOwnerForm : Form
{
    private static readonly uint WmTaskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
    private static readonly uint WmShowSettings = NativeMethods.RegisterWindowMessage(App.ShowSettingsMessageName);

    public event Action? TaskbarCreated;
    public event Action? ShowSettingsRequested;
    internal void RaiseTaskbarCreated()
    {
        TaskbarCreated?.Invoke();
    }

    internal void RaiseShowSettingsRequested()
    {
        ShowSettingsRequested?.Invoke();
    }

    public HiddenMenuOwnerForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        WindowState = FormWindowState.Normal;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(1, 1);
        Location = new Point(-2000, -2000);
        Opacity = 0;

        if (WmTaskbarCreated != 0)
        {
            NativeMethods.ChangeWindowMessageFilter(WmTaskbarCreated, NativeMethods.MSGFLT_ADD);
        }
        if (WmShowSettings != 0)
        {
            NativeMethods.ChangeWindowMessageFilter(WmShowSettings, NativeMethods.MSGFLT_ADD);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (WmTaskbarCreated != 0 && Handle != IntPtr.Zero)
        {
            NativeMethods.ChangeWindowMessageFilterEx(Handle, WmTaskbarCreated, NativeMethods.MSGFLT_ALLOW, IntPtr.Zero);
        }
        if (WmShowSettings != 0 && Handle != IntPtr.Zero)
        {
            NativeMethods.ChangeWindowMessageFilterEx(Handle, WmShowSettings, NativeMethods.MSGFLT_ALLOW, IntPtr.Zero);
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            // WS_EX_TOOLWINDOW (0x80) hides it from Alt-Tab
            cp.ExStyle |= 0x80;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (WmTaskbarCreated != 0 && m.Msg == WmTaskbarCreated)
        {
            Log.Info("Windows Explorer taskbar recreation detected (TaskbarCreated message received)");
            TaskbarCreated?.Invoke();
        }
        else if (WmShowSettings != 0 && m.Msg == WmShowSettings)
        {
            Log.Info("ShowSettings broadcast received from secondary instance; activating Settings window");
            ShowSettingsRequested?.Invoke();
        }
        base.WndProc(ref m);
    }
}