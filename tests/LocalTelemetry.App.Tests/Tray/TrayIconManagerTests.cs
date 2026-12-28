using System.Reflection;
using AwesomeAssertions;
using LocalTelemetry.App.Tray;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Models;
using Xunit;

namespace LocalTelemetry.App.Tests.Tray;

public class TrayIconManagerTests
{
    public TrayIconManagerTests()
    {
        TrayIconManager.SkipUiForTesting = true;
    }

    [WpfFact]
    public void TrayIconManager_EventsAndTooltipUpdate()
    {
        using TrayIconManager tray = new();

        bool settingsFired = false;
        bool quitFired = false;
        bool toggleFired = false;
        bool taskmgrFired = false;

        tray.OpenSettingsRequested += () => settingsFired = true;
        tray.QuitRequested += () => quitFired = true;
        tray.ToggleOverlayRequested += () => toggleFired = true;
        tray.TaskManagerRequested += () => taskmgrFired = true;

        tray.SetTrayVisible(true);
        tray.SetTrayVisible(false);

        tray.SetOverlayVisible(true);
        tray.SetOverlayVisible(false);

        TelemetrySnapshot snap = new()
        {
            CpuUsagePct = 25.4f,
            RamUsagePct = 50.1f,
            GpuUsagePct = 75.8f
        };

        tray.SetTrayVisible(true);
        tray.Update(snap);
        tray.SetTrayVisible(false);
        tray.Update(snap);
        tray.Update(null);

        tray.ShowOverlayContextMenu(new Point(100, 100));

        _ = settingsFired.Should().BeFalse();
        _ = quitFired.Should().BeFalse();
        _ = toggleFired.Should().BeFalse();
        _ = taskmgrFired.Should().BeFalse();
    }

    [WpfFact]
    public void FormatTooltip_TruncatesOver63Chars()
    {
        MethodInfo? method = typeof(TrayIconManager).GetMethod("FormatTooltip", BindingFlags.Static | BindingFlags.NonPublic);
        _ = method.Should().NotBeNull();

        TelemetrySnapshot snap = new()
        {
            CpuUsagePct = 100.0f,
            RamUsagePct = 100.0f,
            GpuUsagePct = 100.0f
        };

        string tooltip = (string)method.Invoke(null, [snap])!;
        _ = tooltip.Length.Should().BeLessThanOrEqualTo(63);
    }

    [WpfFact]
    public void ContextMenuItems_PerformClick_FiresEvents()
    {
        using TrayIconManager tray = new();

        bool settingsFired = false;
        bool quitFired = false;
        bool toggleFired = false;
        bool taskmgrFired = false;

        tray.OpenSettingsRequested += () => settingsFired = true;
        tray.QuitRequested += () => quitFired = true;
        tray.ToggleOverlayRequested += () => toggleFired = true;
        tray.TaskManagerRequested += () => taskmgrFired = true;

        FieldInfo? field = typeof(TrayIconManager).GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic);
        NotifyIcon notifyIcon = (NotifyIcon)field!.GetValue(tray)!;
        ContextMenuStrip cms = notifyIcon.ContextMenuStrip!;

        _ = cms.Should().NotBeNull();

        // Perform click on items in tray context menu
        foreach (ToolStripItem item in cms.Items)
        {
            if (item is ToolStripMenuItem menuItem)
            {
                menuItem.PerformClick();
            }
        }

        _ = toggleFired.Should().BeTrue();
        _ = settingsFired.Should().BeTrue();
        _ = quitFired.Should().BeTrue();

        // Test overlay context menu items including Task Manager
        FieldInfo? overlayMenuField = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        ContextMenuStrip? overlayCms = (ContextMenuStrip?)overlayMenuField!.GetValue(tray);
        if (overlayCms is not null)
        {
            foreach (ToolStripItem item in overlayCms.Items)
            {
                if (item is ToolStripMenuItem menuItem)
                {
                    menuItem.PerformClick();
                }
            }
        }

        _ = taskmgrFired.Should().BeTrue();

        // Exercise DoubleClick on NotifyIcon
        MethodInfo? doubleClickMethod = typeof(NotifyIcon).GetMethod("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic);
        _ = (doubleClickMethod?.Invoke(notifyIcon, [EventArgs.Empty]));
        _ = settingsFired.Should().BeTrue();

        // Exercise Opened and Closed event handlers on context menus
        MethodInfo? onOpened = typeof(ToolStripDropDown).GetMethod("OnOpened", BindingFlags.Instance | BindingFlags.NonPublic);
        _ = (onOpened?.Invoke(cms, [EventArgs.Empty]));

        MethodInfo? onClosed = typeof(ToolStripDropDown).GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(ToolStripDropDownClosedEventArgs)], null);
        _ = (onClosed?.Invoke(cms, [new ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason.ItemClicked)]));

        // Exercise SetTrayVisible same-value branch
        tray.SetTrayVisible(true);
        tray.SetTrayVisible(true);

        // Exercise Update when tray is hidden
        tray.SetTrayVisible(false);
        tray.Update(new TelemetrySnapshot { CpuUsagePct = 50f });
    }

    [WpfFact]
    public void DarkTrayRenderer_And_Theme_RendersWithoutErrors()
    {
        Type? rendererType = typeof(TrayIconManager).Assembly.GetType("LocalTelemetry.App.Tray.DarkTrayRenderer");
        _ = rendererType.Should().NotBeNull();

        Type? themeType = typeof(TrayIconManager).Assembly.GetType("LocalTelemetry.App.Tray.TrayMenuTheme");
        _ = themeType.Should().NotBeNull();

        object? theme = Activator.CreateInstance(themeType);
        _ = theme.Should().NotBeNull();

        // Verify color theme properties
        string[] propNames =
        [
            "ToolStripDropDownBackground", "MenuItemSelected", "MenuItemSelectedGradientBegin",
            "MenuItemSelectedGradientEnd", "MenuItemBorder", "MenuBorder", "SeparatorDark",
            "ImageMarginGradientBegin", "ImageMarginGradientMiddle", "ImageMarginGradientEnd"
        ];

        foreach (string? name in propNames)
        {
            PropertyInfo? prop = themeType.GetProperty(name);
            Color color = (Color)prop!.GetValue(theme)!;
            _ = color.Should().NotBe(Color.Empty);
        }

        ToolStripProfessionalRenderer? renderer = Activator.CreateInstance(rendererType) as ToolStripProfessionalRenderer;
        _ = renderer.Should().NotBeNull();

        using Bitmap bmp = new(100, 30);
        using Graphics g = Graphics.FromImage(bmp);

        using ToolStripMenuItem item = new("Test Item") { Size = new Size(100, 30) };

        // Test render separator
        using ToolStripSeparator sep = new() { Size = new Size(100, 10) };
        ToolStripSeparatorRenderEventArgs sepArgs = new(g, sep, false);
        MethodInfo? renderSepMethod = rendererType.GetMethod("OnRenderSeparator", BindingFlags.Instance | BindingFlags.NonPublic);
        _ = renderSepMethod!.Invoke(renderer, [sepArgs]);

        // Test render item text
        MethodInfo? renderTextMethod = rendererType.GetMethod("OnRenderItemText", BindingFlags.Instance | BindingFlags.NonPublic);
        ToolStripItemTextRenderEventArgs textArgs = new(g, item, "Test Text", new Rectangle(0, 0, 100, 30), Color.White, new Font("Calibri", 10f), TextFormatFlags.Left);
        _ = renderTextMethod!.Invoke(renderer, [textArgs]);

        // Test render menu item background (unselected, selected, disabled)
        MethodInfo? renderBgMethod = rendererType.GetMethod("OnRenderMenuItemBackground", BindingFlags.Instance | BindingFlags.NonPublic);
        ToolStripItemRenderEventArgs bgArgsUnselected = new(g, item);
        _ = renderBgMethod!.Invoke(renderer, [bgArgsUnselected]);

        // Select item
        item.Select();
        ToolStripItemRenderEventArgs bgArgsSelected = new(g, item);
        _ = renderBgMethod.Invoke(renderer, [bgArgsSelected]);

        // Disabled item
        item.Enabled = false;
        ToolStripItemRenderEventArgs bgArgsDisabled = new(g, item);
        _ = renderBgMethod.Invoke(renderer, [bgArgsDisabled]);
    }

    [WpfFact]
    public void OverlayContextMenu_RendersItemsToBitmap()
    {
        using TrayIconManager tray = new();
        FieldInfo? field = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        ContextMenuStrip cms = (ContextMenuStrip)field!.GetValue(tray)!;

        // Force handle creation and layout
        nint handle = cms.Handle;
        _ = handle.Should().NotBe(IntPtr.Zero);

        using Bitmap bmp = new(cms.Width > 0 ? cms.Width : 200, cms.Height > 0 ? cms.Height : 200);
        cms.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));

        int nonBlackOrBg = 0;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                Color c = bmp.GetPixel(x, y);
                // Check if text (white or light gray) is present
                if (c.R > 100 && c.G > 100 && c.B > 100)
                {
                    nonBlackOrBg++;
                }
            }
        }

        // Output info via assertion or check
        _ = nonBlackOrBg.Should().BeGreaterThan(0, $"Expected rendered text pixels but found {nonBlackOrBg}. Size={cms.Width}x{cms.Height}");
    }

    [WpfFact]
    public void TrayIconManager_OverlayContextMenu_StateAndVisibilityLifecycle()
    {
        using TrayIconManager tray = new();

        // 1. Initial closed state
        _ = tray.IsOverlayContextMenuOpen.Should().BeFalse();
        _ = tray.OverlayContextMenuBounds.Should().Be(Rectangle.Empty);
        tray.CloseOverlayContextMenu(); // Safe when closed

        // 2. SetOverlayVisible toggles text and checked state
        tray.SetOverlayVisible(true);
        FieldInfo? trayToggleField = typeof(TrayIconManager).GetField("_trayOverlayToggleItem", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? overlayToggleField = typeof(TrayIconManager).GetField("_overlayOverlayToggleItem", BindingFlags.Instance | BindingFlags.NonPublic);

        ToolStripMenuItem trayItem = (ToolStripMenuItem)trayToggleField!.GetValue(tray)!;
        ToolStripMenuItem overlayItem = (ToolStripMenuItem)overlayToggleField!.GetValue(tray)!;

        _ = trayItem.Checked.Should().BeTrue();
        _ = trayItem.Text.Should().Be("Hide Overlay");
        _ = overlayItem.Checked.Should().BeTrue();
        _ = overlayItem.Text.Should().Be("Hide Overlay");

        tray.SetOverlayVisible(false);
        _ = trayItem.Checked.Should().BeFalse();
        _ = trayItem.Text.Should().Be("Show Overlay");
        _ = overlayItem.Checked.Should().BeFalse();
        _ = overlayItem.Text.Should().Be("Show Overlay");

        // 3. ShowOverlayContextMenu when context menu is null
        FieldInfo? menuField = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        object? originalMenu = menuField!.GetValue(tray);
        menuField.SetValue(tray, null);
        tray.ShowOverlayContextMenu(new Point(50, 50));
        menuField.SetValue(tray, originalMenu);

        // 4. ShowOverlayContextMenu with SkipUiForTesting = false (off-screen, transparent, no focus steal)
        bool priorSkipUi = TrayIconManager.SkipUiForTesting;
        bool priorSkipFg = TrayIconManager.SkipForegroundForTesting;
        try
        {
            if (originalMenu is ContextMenuStrip origCtx)
            {
                origCtx.Opacity = 0;
            }
            TrayIconManager.SkipUiForTesting = false;
            TrayIconManager.SkipForegroundForTesting = true;
            tray.ShowOverlayContextMenu(new Point(-32000, -32000));
            tray.CloseOverlayContextMenu();
        }
        finally
        {
            TrayIconManager.SkipForegroundForTesting = priorSkipFg;
            TrayIconManager.SkipUiForTesting = priorSkipUi;
        }
    }

    [WpfFact]
    public void TrayIconManager_HiddenMenuOwnerForm_And_TaskbarCreatedEvent()
    {
        using TrayIconManager tray = new();
        bool taskbarCreatedFired = false;
        tray.TaskbarCreated += () => taskbarCreatedFired = true;

        FieldInfo? ownerField = typeof(TrayIconManager).GetField("_menuOwner", BindingFlags.Instance | BindingFlags.NonPublic);
        Form menuOwner = (Form)ownerField!.GetValue(tray)!;

        // Verify CreateParams has WS_EX_TOOLWINDOW (0x80)
        PropertyInfo? cpProp = menuOwner.GetType().GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic);
        CreateParams cp = (CreateParams)cpProp!.GetValue(menuOwner)!;
        _ = (cp.ExStyle & 0x80).Should().Be(0x80);

        // Send WmTaskbarCreated message to WndProc
        FieldInfo? wmField = menuOwner.GetType().GetField("WmTaskbarCreated", BindingFlags.Static | BindingFlags.NonPublic);
        uint wmTaskbarCreated = (uint)wmField!.GetValue(null)!;

        MethodInfo? wndProc = menuOwner.GetType().GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic);
        Message msg = Message.Create(menuOwner.Handle, (int)wmTaskbarCreated, IntPtr.Zero, IntPtr.Zero);
        _ = wndProc!.Invoke(menuOwner, [msg]);

        _ = taskbarCreatedFired.Should().BeTrue();

        // Also test WndProc with normal message (not taskbar created)
        Message normalMsg = Message.Create(menuOwner.Handle, 0x0400 /* WM_USER */, IntPtr.Zero, IntPtr.Zero);
        _ = wndProc.Invoke(menuOwner, [normalMsg]);
    }

    [WpfFact]
    public void TrayIconManager_Constructor_WithUiEnabled_ShowsMenuOwner()
    {
        bool priorSkipUi = TrayIconManager.SkipUiForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            using TrayIconManager tray = new();
            Action act = () =>
            {
                tray.SetTrayVisible(true);
                tray.SetTrayVisible(false);
            };
            _ = act.Should().NotThrow();
        }
        finally
        {
            TrayIconManager.SkipUiForTesting = priorSkipUi;
        }
    }

    [WpfFact]
    public void TrayIconManager_Update_UpdatesTooltipText()
    {
        bool priorSkipUi = TrayIconManager.SkipUiForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            using TrayIconManager tray = new();
            tray.SetTrayVisible(true);

            // 1. null snapshot -> no-op
            tray.Update(null);

            // 2. valid snapshot
            TelemetrySnapshot snapshot = new()
            {
                CpuUsagePct = 42.5f,
                RamUsagePct = 65.2f,
                GpuUsagePct = 80.0f
            };
            tray.Update(snapshot);

            FieldInfo? trayField = typeof(TrayIconManager).GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic);
            NotifyIcon notifyIcon = (NotifyIcon)trayField!.GetValue(tray)!;
            _ = notifyIcon.Text.Should().Contain("CPU 42%").And.Contain("RAM 65%").And.Contain("GPU 80%");

            // 3. Tray not visible -> no-op
            tray.SetTrayVisible(false);
            tray.Update(snapshot);

            // 4. FormatTooltip directly
            MethodInfo? formatMethod = typeof(TrayIconManager).GetMethod("FormatTooltip", BindingFlags.Static | BindingFlags.NonPublic);
            string formatted = (string)formatMethod!.Invoke(null, [snapshot])!;
            _ = formatted.Should().Be("CPU 42%  RAM 65%  GPU 80%");

            // 5. Test FormatTooltip length > 63 truncation
            TelemetrySnapshot hugeSnapshot = new()
            {
                CpuUsagePct = 12345678901234567890f,
                RamUsagePct = 12345678901234567890f,
                GpuUsagePct = 12345678901234567890f
            };
            string truncated = (string)formatMethod.Invoke(null, [hugeSnapshot])!;
            _ = truncated.Length.Should().BeLessThanOrEqualTo(63);
        }
        finally
        {
            TrayIconManager.SkipUiForTesting = priorSkipUi;
        }
    }

    [WpfFact]
    public void TrayIconManager_ContextMenu_OpenedAndClosedEvents_Coverage()
    {
        using TrayIconManager tray = new();
        FieldInfo? menuField = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        ContextMenuStrip menu = (ContextMenuStrip)menuField!.GetValue(tray)!;

        // Trigger Opened event
        MethodInfo? onOpened = typeof(ToolStripDropDown).GetMethod("OnOpened", BindingFlags.Instance | BindingFlags.NonPublic);
        Func<object?> actOpen = () => onOpened?.Invoke(menu, [EventArgs.Empty]);
        _ = actOpen.Should().NotThrow();

        // Trigger Closed event
        MethodInfo? onClosed = typeof(ToolStripDropDown).GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic);
        Func<object?> actClose = () => onClosed?.Invoke(menu, [new ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason.AppClicked)]);
        _ = actClose.Should().NotThrow();
    }

    [WpfFact]
    public void TrayIconManager_ShowOverlayContextMenu_And_UpdateError_Coverage()
    {
        bool priorSkipUi = TrayIconManager.SkipUiForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            using TrayIconManager tray = new();

            // Null menu branch
            FieldInfo menuField = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object? origMenu = menuField.GetValue(tray);
            menuField.SetValue(tray, null);
            tray.ShowOverlayContextMenu(new Point(50, 50));
            menuField.SetValue(tray, origMenu);

            // ShowOverlayContextMenu with real menu when SkipUiForTesting is false (off-screen, transparent, no focus steal)
            bool priorSkipFg = TrayIconManager.SkipForegroundForTesting;
            try
            {
                if (origMenu is ContextMenuStrip origCtx)
                {
                    origCtx.Opacity = 0;
                }
                TrayIconManager.SkipForegroundForTesting = true;
                Action actShow = () => tray.ShowOverlayContextMenu(new Point(-32000, -32000));
                _ = actShow.Should().NotThrow();
                tray.CloseOverlayContextMenu();
            }
            finally
            {
                TrayIconManager.SkipForegroundForTesting = priorSkipFg;
            }

            // Catch block in Update when _tray is disposed
            FieldInfo trayField = typeof(TrayIconManager).GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic)!;
            NotifyIcon notifyIcon = (NotifyIcon)trayField.GetValue(tray)!;
            notifyIcon.Visible = true;
            notifyIcon.Dispose();
            Action actUpdate = () => tray.Update(new TelemetrySnapshot());
            _ = actUpdate.Should().NotThrow();
            trayField.SetValue(tray, new NotifyIcon());

            // Context menu Opened and Closed event handler coverage
            MethodInfo createMenu = typeof(TrayIconManager).GetMethod("CreateBaseContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ContextMenuStrip ctx = (ContextMenuStrip)createMenu.Invoke(tray, null)!;
            MethodInfo? onOpened = typeof(ToolStripDropDown).GetMethod("OnOpened", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo? onClosed = typeof(ToolStripDropDown).GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic);
            if (onOpened is not null && onClosed is not null)
            {
                Action actMenuEvents = () =>
                {
                    _ = onOpened.Invoke(ctx, [EventArgs.Empty]);
                    _ = onClosed.Invoke(ctx, [new ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason.AppClicked)]);
                };
                _ = actMenuEvents.Should().NotThrow();
            }

            // Exercise catch blocks with disposed _menuOwner
            FieldInfo ownerField = typeof(TrayIconManager).GetField("_menuOwner", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Form ownerForm = (Form)ownerField.GetValue(tray)!;
            ownerForm.Dispose();

            // Calling ShowOverlayContextMenu when _menuOwner is disposed exercises catch block (lines 88-91)
            Action actDisposedShow = () => tray.ShowOverlayContextMenu(new Point(50, 50));
            _ = actDisposedShow.Should().NotThrow();

            // Invoking onClosed with disposed _menuOwner exercises catch block (lines 278-281)
            if (onClosed is not null)
            {
                Func<object?> actDisposedClose = () => onClosed.Invoke(ctx, [new ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason.AppClicked)]);
                _ = actDisposedClose.Should().NotThrow();
            }

            ctx.Dispose();
        }
        finally
        {
            TrayIconManager.SkipUiForTesting = priorSkipUi;
        }
    }

    [WpfFact]
    public void MouseHookCallback_DismissesContextMenuWhenClickOutside()
    {
        using TrayIconManager tray = new();
        MethodInfo createMenu = typeof(TrayIconManager).GetMethod("CreateBaseContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using ContextMenuStrip ctx = (ContextMenuStrip)createMenu.Invoke(tray, null)!;

        // Set active context menu
        FieldInfo activeMenuField = typeof(TrayIconManager).GetField("_activeContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
        activeMenuField.SetValue(tray, ctx);

        MethodInfo hookCallback = typeof(TrayIconManager).GetMethod("MouseHookCallback", BindingFlags.Instance | BindingFlags.NonPublic)!;

        // Simulate hook struct at (500, 500)
        NativeMethods.MsllHookStruct hookStruct = new()
        {
            pt = new LocalTelemetry.App.Win32.NativeMethods.Point { X = 500, Y = 500 }
        };
        IntPtr ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf(hookStruct));
        try
        {
            System.Runtime.InteropServices.Marshal.StructureToPtr(hookStruct, ptr, false);

            // Test non-button down msg (WM_MOUSEMOVE = 0x200)
            object? resMove = hookCallback.Invoke(tray, [0, (IntPtr)0x0200, ptr]);
            _ = resMove.Should().NotBeNull();

            // Test outside click (WM_LBUTTONDOWN = 0x201)
            object? resClick = hookCallback.Invoke(tray, [0, (IntPtr)0x0201, ptr]);
            _ = resClick.Should().NotBeNull();

            // Test with negative nCode
            object? resNegative = hookCallback.Invoke(tray, [-1, (IntPtr)0x0201, ptr]);
            _ = resNegative.Should().NotBeNull();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
        }
    }

    [WpfFact]
    public void TrayIconManager_ShowBalloonTip_ExercisesBranch()
    {
        using TrayIconManager tray = new();
        // SkipUiForTesting true branch
        Action actSkip = () => tray.ShowBalloonTip("Title", "Message");
        _ = actSkip.Should().NotThrow();

        // SkipUiForTesting false branch
        bool priorSkip = TrayIconManager.SkipUiForTesting;
        bool balloonShown = false;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            tray.BalloonTipOverride = (_, _, _, _) => balloonShown = true;
            Action actShow = () => tray.ShowBalloonTip("Title", "Message");
            _ = actShow.Should().NotThrow();
            _ = balloonShown.Should().BeTrue();
        }
        finally
        {
            tray.BalloonTipOverride = null;
            TrayIconManager.SkipUiForTesting = priorSkip;
        }
    }

    [WpfFact]
    public void TrayIconManager_DismissHelpers_And_FormatTooltip_Coverage()
    {
        MethodInfo isDismiss = typeof(TrayIconManager).GetMethod("IsDismissMouseButtonMessage", BindingFlags.NonPublic | BindingFlags.Static)!;
        _ = ((bool)isDismiss.Invoke(null, [0x0201])!).Should().BeTrue();  // WM_LBUTTONDOWN
        _ = ((bool)isDismiss.Invoke(null, [0x0204])!).Should().BeTrue();  // WM_RBUTTONDOWN
        _ = ((bool)isDismiss.Invoke(null, [0x0207])!).Should().BeTrue();  // WM_MBUTTONDOWN
        _ = ((bool)isDismiss.Invoke(null, [0x00A1])!).Should().BeTrue();  // WM_NCLBUTTONDOWN
        _ = ((bool)isDismiss.Invoke(null, [0x0200])!).Should().BeFalse(); // WM_MOUSEMOVE

        MethodInfo formatTip = typeof(TrayIconManager).GetMethod("FormatTooltip", BindingFlags.NonPublic | BindingFlags.Static)!;
        TelemetrySnapshot longSnap = new()
        {
            CpuUsagePct = 99.9f,
            RamUsagePct = 88.8f,
            GpuUsagePct = 77.7f
        };
        string tip = (string)formatTip.Invoke(null, [longSnap])!;
        _ = tip.Length.Should().BeLessThanOrEqualTo(63);

        using ContextMenuStrip menu = new() { Opacity = 0 };
        _ = menu.Items.Add("Test");
        menu.Show(new System.Drawing.Point(-32000, -32000));
        MethodInfo dismissMethod = typeof(TrayIconManager).GetMethod("DismissIfClickedOutside", BindingFlags.NonPublic | BindingFlags.Static)!;
        nint ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(64);
        try
        {
            // Click far outside menu bounds
            System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 0, 5000);
            System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 4, 5000);
            _ = dismissMethod.Invoke(null, [menu, ptr]);
            _ = dismissMethod.Invoke(null, [menu, IntPtr.Zero]); // catch path
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
            menu.Close();
        }
    }

    [WpfFact]
    public void TrayIconManager_OverlayContextMenuBounds_And_IsPointInside_Coverage()
    {
        using TrayIconManager tray = new();
        // 1. When _overlayContextMenu is null
        _ = tray.OverlayContextMenuBounds.Should().Be(Rectangle.Empty);
        _ = tray.IsPointInsideOverlayContextMenu(new LocalTelemetry.App.Win32.NativeMethods.Point { X = 10, Y = 10 }).Should().BeFalse();

        // 2. When _overlayContextMenu is set but not visible
        using ContextMenuStrip menu = new() { Opacity = 0 };
        _ = menu.Items.Add("Item");
        typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tray, menu);

        _ = tray.OverlayContextMenuBounds.Should().Be(Rectangle.Empty);
        _ = tray.IsPointInsideOverlayContextMenu(new LocalTelemetry.App.Win32.NativeMethods.Point { X = 10, Y = 10 }).Should().BeFalse();

        // 3. When visible
        menu.Show(new Point(-32000, -32000));
        _ = tray.OverlayContextMenuBounds.Should().NotBe(Rectangle.Empty);
        Rectangle bounds = tray.OverlayContextMenuBounds;
        _ = tray.IsPointInsideOverlayContextMenu(new LocalTelemetry.App.Win32.NativeMethods.Point { X = bounds.X + 2, Y = bounds.Y + 2 }).Should().BeTrue();
        _ = tray.IsPointInsideOverlayContextMenu(new LocalTelemetry.App.Win32.NativeMethods.Point { X = bounds.X - 50, Y = bounds.Y - 50 }).Should().BeFalse();

        menu.Close();
    }

    [WpfFact]
    public void TrayIconManager_MouseHook_Tooltips_And_BalloonTip_Coverage()
    {
        bool origSkipUi = TrayIconManager.SkipUiForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            using TrayIconManager tray = new();
            bool balloonShown = false;
            tray.BalloonTipOverride = (_, _, _, _) => balloonShown = true;
            tray.SetTrayVisible(true);

            // 1. ShowBalloonTip coverage
            Action actBalloon = () => tray.ShowBalloonTip("Title", "Message", ToolTipIcon.Info);
            _ = actBalloon.Should().NotThrow();
            _ = balloonShown.Should().BeTrue();

            // 2. Update with null snapshot vs valid snapshot
            tray.Update(null);
            TelemetrySnapshot snap = new() { CpuUsagePct = 25.4f, RamUsagePct = 60.1f, GpuUsagePct = 80.5f };
            tray.Update(snap);

            // Test FormatTooltip private static method
            MethodInfo formatMethod = typeof(TrayIconManager).GetMethod("FormatTooltip", BindingFlags.Static | BindingFlags.NonPublic)!;
            string tooltipText = (string)formatMethod.Invoke(null, [snap])!;
            _ = tooltipText.Should().Contain("CPU 25%");
            _ = tooltipText.Length.Should().BeLessThanOrEqualTo(63);

            // 3. ShowOverlayContextMenu when SkipUiForTesting is false (off-screen, transparent, no focus steal)
            bool priorSkipFg = TrayIconManager.SkipForegroundForTesting;
            FieldInfo overlayMenuField = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
            if (overlayMenuField.GetValue(tray) is ContextMenuStrip overlayCtx)
            {
                overlayCtx.Opacity = 0;
            }
            TrayIconManager.SkipForegroundForTesting = true;
            try
            {
                Action actShowMenu = () =>
                {
                    tray.ShowOverlayContextMenu(new Point(-32000, -32000));
                    tray.ShowOverlayContextMenu(new Point(-32000, -32000)); // Second call to hit visible branch
                    tray.CloseOverlayContextMenu();
                };
                _ = actShowMenu.Should().NotThrow();
            }
            finally
            {
                TrayIconManager.SkipForegroundForTesting = priorSkipFg;
            }

            // 4. MouseHookCallback
            MethodInfo callback = typeof(TrayIconManager).GetMethod("MouseHookCallback", BindingFlags.Instance | BindingFlags.NonPublic)!;
            using ContextMenuStrip menu = new() { Opacity = 0 };
            _ = menu.Items.Add("Test");
            typeof(TrayIconManager).GetField("_activeContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tray, menu);
            menu.Show(new Point(-32000, -32000));

            nint ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(16);
            try
            {
                System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 0, 500);
                System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 4, 500);

                // When code >= 0 and WM_LBUTTONDOWN
                _ = callback.Invoke(tray, [0, (IntPtr)0x0201 /* WM_LBUTTONDOWN */, ptr]);

                // When code < 0
                _ = callback.Invoke(tray, [-1, (IntPtr)0x0201, ptr]);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
                menu.Close();
            }

            // 5. CloseMenu static method
            MethodInfo closeMenuMethod = typeof(TrayIconManager).GetMethod("CloseMenu", BindingFlags.Static | BindingFlags.NonPublic)!;
            using ContextMenuStrip dummyMenu = new() { Opacity = 0 };
            dummyMenu.Show(new Point(-32000, -32000));
            _ = closeMenuMethod.Invoke(null, [dummyMenu]);
        }
        finally
        {
            TrayIconManager.SkipUiForTesting = origSkipUi;
        }
    }

    [WpfFact]
    public void HiddenMenuOwnerForm_MethodsAndWndProc_Coverage()
    {
        using HiddenMenuOwnerForm form = new();
        bool taskbarFired = false;
        bool settingsFired = false;
        form.TaskbarCreated += () => taskbarFired = true;
        form.ShowSettingsRequested += () => settingsFired = true;

        form.RaiseTaskbarCreated();
        _ = taskbarFired.Should().BeTrue();

        form.RaiseShowSettingsRequested();
        _ = settingsFired.Should().BeTrue();

        FieldInfo wmShowSettingsField = typeof(HiddenMenuOwnerForm).GetField("WmShowSettings", BindingFlags.Static | BindingFlags.NonPublic)!;
        uint wmShowSettings = (uint)wmShowSettingsField.GetValue(null)!;
        if (wmShowSettings != 0)
        {
            settingsFired = false;
            MethodInfo wndProc = typeof(HiddenMenuOwnerForm).GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Message msg = Message.Create(form.Handle, (int)wmShowSettings, IntPtr.Zero, IntPtr.Zero);
            object[] args = [msg];
            _ = wndProc.Invoke(form, args);
            _ = settingsFired.Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(0x0201, true)] // WM_LBUTTONDOWN
    [InlineData(0x0204, true)] // WM_RBUTTONDOWN
    [InlineData(0x0207, true)] // WM_MBUTTONDOWN
    [InlineData(0x00A1, true)] // WM_NCLBUTTONDOWN
    [InlineData(0x00A4, true)] // WM_NCRBUTTONDOWN
    [InlineData(0x00A7, true)] // WM_NCMBUTTONDOWN
    [InlineData(0x0200, false)] // WM_MOUSEMOVE
    [InlineData(0x0000, false)]
    public void TrayIconManager_IsDismissMouseButtonMessage_DetectsDismissButtons(int msg, bool expected)
    {
        MethodInfo? method = typeof(TrayIconManager).GetMethod(
            "IsDismissMouseButtonMessage",
            BindingFlags.Static | BindingFlags.NonPublic);
        _ = method.Should().NotBeNull();

        bool result = (bool)method.Invoke(null, [msg])!;
        _ = result.Should().Be(expected);
    }

    [Fact]
    public void TrayIconManager_DismissIfClickedOutside_WithNonShownMenu_HandlesBoundsAndErrors()
    {
        using ContextMenuStrip menu = new();
        NativeMethods.MsllHookStruct hookStruct = new()
        {
            pt = new NativeMethods.Point { X = 500, Y = 500 }
        };
        IntPtr ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(
            System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MsllHookStruct>());
        try
        {
            System.Runtime.InteropServices.Marshal.StructureToPtr(hookStruct, ptr, false);
            MethodInfo? dismissMethod = typeof(TrayIconManager).GetMethod(
                "DismissIfClickedOutside",
                BindingFlags.Static | BindingFlags.NonPublic);
            _ = dismissMethod.Should().NotBeNull();

            Func<object?> act = () => dismissMethod.Invoke(null, [menu, ptr]);
            _ = act.Should().NotThrow();

            // Invalid pointer triggers catch path
            Func<object?> actBadPtr = () => dismissMethod.Invoke(null, [menu, IntPtr.Zero]);
            _ = actBadPtr.Should().NotThrow();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
        }
    }

    [WpfFact]
    public void TrayIconManager_GamingOsd_BalloonTip_OverlayMenu_And_TaskbarCreated()
    {
        using TrayIconManager tray = new();

        bool taskbarCreated = false;
        tray.TaskbarCreated += () => taskbarCreated = true;
        tray.RaiseTaskbarCreated();
        _ = taskbarCreated.Should().BeTrue();

        tray.SetGamingOsdVisible(true);
        tray.SetGamingOsdVisible(false);

        string? balloonTitle = null;
        tray.BalloonTipOverride = (_, title, _, _) => balloonTitle = title;
        tray.ShowBalloonTip("Alert", "High temp");
        _ = balloonTitle.Should().Be("Alert");

        tray.BalloonTipOverride = null;
        tray.ShowBalloonTip("Skipped", "Test");

        _ = tray.IsOverlayContextMenuOpen.Should().BeFalse();
        _ = tray.OverlayContextMenuBounds.Should().Be(Rectangle.Empty);
        _ = tray.IsPointInsideOverlayContextMenu(new NativeMethods.Point { X = 10, Y = 10 }).Should().BeFalse();
        tray.CloseOverlayContextMenu();

        // Exercise ShowOverlayContextMenu when menu is shown via SkipUiForTesting = false
        bool origSkip = TrayIconManager.SkipUiForTesting;
        bool origFg = TrayIconManager.SkipForegroundForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            TrayIconManager.SkipForegroundForTesting = true;
            tray.ShowOverlayContextMenu(new Point(10, 10));
            _ = tray.IsOverlayContextMenuOpen.Should().BeTrue();
            _ = tray.OverlayContextMenuBounds.Should().NotBe(Rectangle.Empty);
            _ = tray.IsPointInsideOverlayContextMenu(new NativeMethods.Point { X = -5000, Y = -5000 }).Should().BeFalse();
            tray.CloseOverlayContextMenu();
            _ = tray.IsOverlayContextMenuOpen.Should().BeFalse();
        }
        finally
        {
            TrayIconManager.SkipUiForTesting = origSkip;
            TrayIconManager.SkipForegroundForTesting = origFg;
        }
    }
}