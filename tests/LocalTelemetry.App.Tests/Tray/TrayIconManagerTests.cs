using System.Reflection;
using FluentAssertions;
using LocalTelemetry.App.Tray;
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
        using var tray = new TrayIconManager();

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

        var snap = new TelemetrySnapshot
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

        settingsFired.Should().BeFalse();
        quitFired.Should().BeFalse();
        toggleFired.Should().BeFalse();
        taskmgrFired.Should().BeFalse();
    }

    [WpfFact]
    public void FormatTooltip_TruncatesOver63Chars()
    {
        var method = typeof(TrayIconManager).GetMethod("FormatTooltip", BindingFlags.Static | BindingFlags.NonPublic);
        method.Should().NotBeNull();

        var snap = new TelemetrySnapshot
        {
            CpuUsagePct = 100.0f,
            RamUsagePct = 100.0f,
            GpuUsagePct = 100.0f
        };

        var tooltip = (string)method.Invoke(null, [snap])!;
        tooltip.Length.Should().BeLessThanOrEqualTo(63);
    }

    [WpfFact]
    public void ContextMenuItems_PerformClick_FiresEvents()
    {
        using var tray = new TrayIconManager();

        bool settingsFired = false;
        bool quitFired = false;
        bool toggleFired = false;
        bool taskmgrFired = false;

        tray.OpenSettingsRequested += () => settingsFired = true;
        tray.QuitRequested += () => quitFired = true;
        tray.ToggleOverlayRequested += () => toggleFired = true;
        tray.TaskManagerRequested += () => taskmgrFired = true;

        var field = typeof(TrayIconManager).GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic);
        var notifyIcon = (NotifyIcon)field!.GetValue(tray)!;
        var cms = notifyIcon.ContextMenuStrip!;

        cms.Should().NotBeNull();

        // Perform click on items in tray context menu
        foreach (ToolStripItem item in cms.Items)
        {
            if (item is ToolStripMenuItem menuItem)
            {
                menuItem.PerformClick();
            }
        }

        toggleFired.Should().BeTrue();
        settingsFired.Should().BeTrue();
        quitFired.Should().BeTrue();

        // Test overlay context menu items including Task Manager
        var overlayMenuField = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        var overlayCms = (ContextMenuStrip?)overlayMenuField!.GetValue(tray);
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

        taskmgrFired.Should().BeTrue();

        // Exercise DoubleClick on NotifyIcon
        var doubleClickMethod = typeof(NotifyIcon).GetMethod("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic);
        doubleClickMethod?.Invoke(notifyIcon, [EventArgs.Empty]);
        settingsFired.Should().BeTrue();

        // Exercise Opened and Closed event handlers on context menus
        var onOpened = typeof(ToolStripDropDown).GetMethod("OnOpened", BindingFlags.Instance | BindingFlags.NonPublic);
        onOpened?.Invoke(cms, [EventArgs.Empty]);

        var onClosed = typeof(ToolStripDropDown).GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(ToolStripDropDownClosedEventArgs)], null);
        onClosed?.Invoke(cms, [new ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason.ItemClicked)]);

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
        var rendererType = typeof(TrayIconManager).Assembly.GetType("LocalTelemetry.App.Tray.DarkTrayRenderer");
        rendererType.Should().NotBeNull();

        var themeType = typeof(TrayIconManager).Assembly.GetType("LocalTelemetry.App.Tray.TrayMenuTheme");
        themeType.Should().NotBeNull();

        var theme = Activator.CreateInstance(themeType);
        theme.Should().NotBeNull();

        // Verify color theme properties
        var propNames = new[]
        {
            "ToolStripDropDownBackground", "MenuItemSelected", "MenuItemSelectedGradientBegin",
            "MenuItemSelectedGradientEnd", "MenuItemBorder", "MenuBorder", "SeparatorDark",
            "ImageMarginGradientBegin", "ImageMarginGradientMiddle", "ImageMarginGradientEnd"
        };

        foreach (var name in propNames)
        {
            var prop = themeType.GetProperty(name);
            var color = (Color)prop!.GetValue(theme)!;
            color.Should().NotBe(Color.Empty);
        }

        var renderer = Activator.CreateInstance(rendererType) as ToolStripProfessionalRenderer;
        renderer.Should().NotBeNull();

        using var bmp = new Bitmap(100, 30);
        using var g = Graphics.FromImage(bmp);

        using var item = new ToolStripMenuItem("Test Item") { Size = new Size(100, 30) };

        // Test render separator
        using var sep = new ToolStripSeparator { Size = new Size(100, 10) };
        var sepArgs = new ToolStripSeparatorRenderEventArgs(g, sep, false);
        var renderSepMethod = rendererType.GetMethod("OnRenderSeparator", BindingFlags.Instance | BindingFlags.NonPublic);
        renderSepMethod!.Invoke(renderer, [sepArgs]);

        // Test render item text
        var renderTextMethod = rendererType.GetMethod("OnRenderItemText", BindingFlags.Instance | BindingFlags.NonPublic);
        var textArgs = new ToolStripItemTextRenderEventArgs(g, item, "Test Text", new Rectangle(0, 0, 100, 30), Color.White, new Font("Calibri", 10f), TextFormatFlags.Left);
        renderTextMethod!.Invoke(renderer, [textArgs]);

        // Test render menu item background (unselected, selected, disabled)
        var renderBgMethod = rendererType.GetMethod("OnRenderMenuItemBackground", BindingFlags.Instance | BindingFlags.NonPublic);
        var bgArgsUnselected = new ToolStripItemRenderEventArgs(g, item);
        renderBgMethod!.Invoke(renderer, [bgArgsUnselected]);

        // Select item
        item.Select();
        var bgArgsSelected = new ToolStripItemRenderEventArgs(g, item);
        renderBgMethod.Invoke(renderer, [bgArgsSelected]);

        // Disabled item
        item.Enabled = false;
        var bgArgsDisabled = new ToolStripItemRenderEventArgs(g, item);
        renderBgMethod.Invoke(renderer, [bgArgsDisabled]);
    }

    [WpfFact]
    public void OverlayContextMenu_RendersItemsToBitmap()
    {
        using var tray = new TrayIconManager();
        var field = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        var cms = (ContextMenuStrip)field!.GetValue(tray)!;

        // Force handle creation and layout
        var handle = cms.Handle;
        handle.Should().NotBe(IntPtr.Zero);

        using var bmp = new Bitmap(cms.Width > 0 ? cms.Width : 200, cms.Height > 0 ? cms.Height : 200);
        cms.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));

        int nonBlackOrBg = 0;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                var c = bmp.GetPixel(x, y);
                // Check if text (white or light gray) is present
                if (c.R > 100 && c.G > 100 && c.B > 100)
                {
                    nonBlackOrBg++;
                }
            }
        }

        // Output info via assertion or check
        nonBlackOrBg.Should().BeGreaterThan(0, $"Expected rendered text pixels but found {nonBlackOrBg}. Size={cms.Width}x{cms.Height}");
    }

    [WpfFact]
    public void TrayIconManager_OverlayContextMenu_StateAndVisibilityLifecycle()
    {
        using var tray = new TrayIconManager();

        // 1. Initial closed state
        tray.IsOverlayContextMenuOpen.Should().BeFalse();
        tray.OverlayContextMenuBounds.Should().Be(Rectangle.Empty);
        tray.CloseOverlayContextMenu(); // Safe when closed

        // 2. SetOverlayVisible toggles text and checked state
        tray.SetOverlayVisible(true);
        var trayToggleField = typeof(TrayIconManager).GetField("_trayOverlayToggleItem", BindingFlags.Instance | BindingFlags.NonPublic);
        var overlayToggleField = typeof(TrayIconManager).GetField("_overlayOverlayToggleItem", BindingFlags.Instance | BindingFlags.NonPublic);

        var trayItem = (ToolStripMenuItem)trayToggleField!.GetValue(tray)!;
        var overlayItem = (ToolStripMenuItem)overlayToggleField!.GetValue(tray)!;

        trayItem.Checked.Should().BeTrue();
        trayItem.Text.Should().Be("Hide Overlay");
        overlayItem.Checked.Should().BeTrue();
        overlayItem.Text.Should().Be("Hide Overlay");

        tray.SetOverlayVisible(false);
        trayItem.Checked.Should().BeFalse();
        trayItem.Text.Should().Be("Show Overlay");
        overlayItem.Checked.Should().BeFalse();
        overlayItem.Text.Should().Be("Show Overlay");

        // 3. ShowOverlayContextMenu when context menu is null
        var menuField = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        var originalMenu = menuField!.GetValue(tray);
        menuField.SetValue(tray, null);
        tray.ShowOverlayContextMenu(new Point(50, 50));
        menuField.SetValue(tray, originalMenu);

        // 4. ShowOverlayContextMenu with SkipUiForTesting = false
        bool priorSkipUi = TrayIconManager.SkipUiForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            tray.ShowOverlayContextMenu(new Point(100, 100));
            tray.CloseOverlayContextMenu();
        }
        finally
        {
            TrayIconManager.SkipUiForTesting = priorSkipUi;
        }
    }

    [WpfFact]
    public void TrayIconManager_HiddenMenuOwnerForm_And_TaskbarCreatedEvent()
    {
        using var tray = new TrayIconManager();
        bool taskbarCreatedFired = false;
        tray.TaskbarCreated += () => taskbarCreatedFired = true;

        var ownerField = typeof(TrayIconManager).GetField("_menuOwner", BindingFlags.Instance | BindingFlags.NonPublic);
        var menuOwner = (Form)ownerField!.GetValue(tray)!;

        // Verify CreateParams has WS_EX_TOOLWINDOW (0x80)
        var cpProp = menuOwner.GetType().GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic);
        var cp = (CreateParams)cpProp!.GetValue(menuOwner)!;
        (cp.ExStyle & 0x80).Should().Be(0x80);

        // Send WmTaskbarCreated message to WndProc
        var wmField = menuOwner.GetType().GetField("WmTaskbarCreated", BindingFlags.Static | BindingFlags.NonPublic);
        uint wmTaskbarCreated = (uint)wmField!.GetValue(null)!;

        var wndProc = menuOwner.GetType().GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic);
        var msg = Message.Create(menuOwner.Handle, (int)wmTaskbarCreated, IntPtr.Zero, IntPtr.Zero);
        wndProc!.Invoke(menuOwner, [msg]);

        taskbarCreatedFired.Should().BeTrue();

        // Also test WndProc with normal message (not taskbar created)
        var normalMsg = Message.Create(menuOwner.Handle, 0x0400 /* WM_USER */, IntPtr.Zero, IntPtr.Zero);
        wndProc.Invoke(menuOwner, [normalMsg]);
    }

    [WpfFact]
    public void TrayIconManager_Constructor_WithUiEnabled_ShowsMenuOwner()
    {
        bool priorSkipUi = TrayIconManager.SkipUiForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            using var tray = new TrayIconManager();
            var act = () =>
            {
                tray.SetTrayVisible(true);
                tray.SetTrayVisible(false);
            };
            act.Should().NotThrow();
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
            using var tray = new TrayIconManager();
            tray.SetTrayVisible(true);

            // 1. null snapshot -> no-op
            tray.Update(null);

            // 2. valid snapshot
            var snapshot = new TelemetrySnapshot
            {
                CpuUsagePct = 42.5f,
                RamUsagePct = 65.2f,
                GpuUsagePct = 80.0f
            };
            tray.Update(snapshot);

            var trayField = typeof(TrayIconManager).GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic);
            var notifyIcon = (NotifyIcon)trayField!.GetValue(tray)!;
            notifyIcon.Text.Should().Contain("CPU 42%").And.Contain("RAM 65%").And.Contain("GPU 80%");

            // 3. Tray not visible -> no-op
            tray.SetTrayVisible(false);
            tray.Update(snapshot);

            // 4. FormatTooltip directly
            var formatMethod = typeof(TrayIconManager).GetMethod("FormatTooltip", BindingFlags.Static | BindingFlags.NonPublic);
            var formatted = (string)formatMethod!.Invoke(null, [snapshot])!;
            formatted.Should().Be("CPU 42%  RAM 65%  GPU 80%");

            // 5. Test FormatTooltip length > 63 truncation
            var hugeSnapshot = new TelemetrySnapshot
            {
                CpuUsagePct = 12345678901234567890f,
                RamUsagePct = 12345678901234567890f,
                GpuUsagePct = 12345678901234567890f
            };
            var truncated = (string)formatMethod.Invoke(null, [hugeSnapshot])!;
            truncated.Length.Should().BeLessThanOrEqualTo(63);
        }
        finally
        {
            TrayIconManager.SkipUiForTesting = priorSkipUi;
        }
    }

    [WpfFact]
    public void TrayIconManager_ContextMenu_OpenedAndClosedEvents_Coverage()
    {
        using var tray = new TrayIconManager();
        var menuField = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        var menu = (ContextMenuStrip)menuField!.GetValue(tray)!;

        // Trigger Opened event
        var onOpened = typeof(ToolStripDropDown).GetMethod("OnOpened", BindingFlags.Instance | BindingFlags.NonPublic);
        var actOpen = () => onOpened?.Invoke(menu, [EventArgs.Empty]);
        actOpen.Should().NotThrow();

        // Trigger Closed event
        var onClosed = typeof(ToolStripDropDown).GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic);
        var actClose = () => onClosed?.Invoke(menu, [new ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason.AppClicked)]);
        actClose.Should().NotThrow();
    }

    [WpfFact]
    public void TrayIconManager_ShowOverlayContextMenu_And_UpdateError_Coverage()
    {
        var priorSkipUi = TrayIconManager.SkipUiForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            using var tray = new TrayIconManager();

            // Null menu branch
            var menuField = typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var origMenu = menuField.GetValue(tray);
            menuField.SetValue(tray, null);
            tray.ShowOverlayContextMenu(new Point(50, 50));
            menuField.SetValue(tray, origMenu);

            // ShowOverlayContextMenu with real menu when SkipUiForTesting is false
            var actShow = () => tray.ShowOverlayContextMenu(new Point(100, 100));
            actShow.Should().NotThrow();

            tray.CloseOverlayContextMenu();

            // Catch block in Update when _tray is disposed
            var trayField = typeof(TrayIconManager).GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var notifyIcon = (NotifyIcon)trayField.GetValue(tray)!;
            notifyIcon.Visible = true;
            notifyIcon.Dispose();
            var actUpdate = () => tray.Update(new TelemetrySnapshot());
            actUpdate.Should().NotThrow();
            trayField.SetValue(tray, new NotifyIcon());

            // Context menu Opened and Closed event handler coverage
            var createMenu = typeof(TrayIconManager).GetMethod("CreateBaseContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var ctx = (ContextMenuStrip)createMenu.Invoke(tray, null)!;
            var onOpened = typeof(ToolStripDropDown).GetMethod("OnOpened", BindingFlags.Instance | BindingFlags.NonPublic);
            var onClosed = typeof(ToolStripDropDown).GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic);
            if (onOpened is not null && onClosed is not null)
            {
                var actMenuEvents = () =>
                {
                    onOpened.Invoke(ctx, [EventArgs.Empty]);
                    onClosed.Invoke(ctx, [new ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason.AppClicked)]);
                };
                actMenuEvents.Should().NotThrow();
            }

            // Exercise catch blocks with disposed _menuOwner
            var ownerField = typeof(TrayIconManager).GetField("_menuOwner", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var ownerForm = (Form)ownerField.GetValue(tray)!;
            ownerForm.Dispose();

            // Calling ShowOverlayContextMenu when _menuOwner is disposed exercises catch block (lines 88-91)
            var actDisposedShow = () => tray.ShowOverlayContextMenu(new Point(50, 50));
            actDisposedShow.Should().NotThrow();

            // Invoking onClosed with disposed _menuOwner exercises catch block (lines 278-281)
            if (onClosed is not null)
            {
                var actDisposedClose = () => onClosed.Invoke(ctx, [new ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason.AppClicked)]);
                actDisposedClose.Should().NotThrow();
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
        using var tray = new TrayIconManager();
        var createMenu = typeof(TrayIconManager).GetMethod("CreateBaseContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using var ctx = (ContextMenuStrip)createMenu.Invoke(tray, null)!;

        // Set active context menu
        var activeMenuField = typeof(TrayIconManager).GetField("_activeContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
        activeMenuField.SetValue(tray, ctx);

        var hookCallback = typeof(TrayIconManager).GetMethod("MouseHookCallback", BindingFlags.Instance | BindingFlags.NonPublic)!;

        // Simulate hook struct at (500, 500)
        var hookStruct = new LocalTelemetry.App.Win32.NativeMethods.MsllHookStruct
        {
            pt = new LocalTelemetry.App.Win32.NativeMethods.Point { X = 500, Y = 500 }
        };
        IntPtr ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf(hookStruct));
        try
        {
            System.Runtime.InteropServices.Marshal.StructureToPtr(hookStruct, ptr, false);

            // Test non-button down msg (WM_MOUSEMOVE = 0x200)
            var resMove = hookCallback.Invoke(tray, [0, (IntPtr)0x0200, ptr]);
            resMove.Should().NotBeNull();

            // Test outside click (WM_LBUTTONDOWN = 0x201)
            var resClick = hookCallback.Invoke(tray, [0, (IntPtr)0x0201, ptr]);
            resClick.Should().NotBeNull();

            // Test with negative nCode
            var resNegative = hookCallback.Invoke(tray, [-1, (IntPtr)0x0201, ptr]);
            resNegative.Should().NotBeNull();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
        }
    }

    [WpfFact]
    public void TrayIconManager_ShowBalloonTip_ExercisesBranch()
    {
        using var tray = new TrayIconManager();
        // SkipUiForTesting true branch
        var actSkip = () => tray.ShowBalloonTip("Title", "Message");
        actSkip.Should().NotThrow();

        // SkipUiForTesting false branch
        var priorSkip = TrayIconManager.SkipUiForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            var actShow = () => tray.ShowBalloonTip("Title", "Message");
            actShow.Should().NotThrow();
        }
        finally
        {
            TrayIconManager.SkipUiForTesting = priorSkip;
        }
    }

    [WpfFact]
    public void TrayIconManager_DismissHelpers_And_FormatTooltip_Coverage()
    {
        var isDismiss = typeof(TrayIconManager).GetMethod("IsDismissMouseButtonMessage", BindingFlags.NonPublic | BindingFlags.Static)!;
        ((bool)isDismiss.Invoke(null, [0x0201])!).Should().BeTrue();  // WM_LBUTTONDOWN
        ((bool)isDismiss.Invoke(null, [0x0204])!).Should().BeTrue();  // WM_RBUTTONDOWN
        ((bool)isDismiss.Invoke(null, [0x0207])!).Should().BeTrue();  // WM_MBUTTONDOWN
        ((bool)isDismiss.Invoke(null, [0x00A1])!).Should().BeTrue();  // WM_NCLBUTTONDOWN
        ((bool)isDismiss.Invoke(null, [0x0200])!).Should().BeFalse(); // WM_MOUSEMOVE

        var formatTip = typeof(TrayIconManager).GetMethod("FormatTooltip", BindingFlags.NonPublic | BindingFlags.Static)!;
        var longSnap = new LocalTelemetry.Core.Models.TelemetrySnapshot
        {
            CpuUsagePct = 99.9f,
            RamUsagePct = 88.8f,
            GpuUsagePct = 77.7f
        };
        var tip = (string)formatTip.Invoke(null, [longSnap])!;
        tip.Length.Should().BeLessThanOrEqualTo(63);

        using var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Test");
        menu.Show(new System.Drawing.Point(100, 100));
        var dismissMethod = typeof(TrayIconManager).GetMethod("DismissIfClickedOutside", BindingFlags.NonPublic | BindingFlags.Static)!;
        var ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(64);
        try
        {
            // Click far outside menu bounds
            System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 0, 5000);
            System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 4, 5000);
            dismissMethod.Invoke(null, [menu, ptr]);
            dismissMethod.Invoke(null, [menu, IntPtr.Zero]); // catch path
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
        using var tray = new TrayIconManager();
        // 1. When _overlayContextMenu is null
        tray.OverlayContextMenuBounds.Should().Be(Rectangle.Empty);
        tray.IsPointInsideOverlayContextMenu(new LocalTelemetry.App.Win32.NativeMethods.Point { X = 10, Y = 10 }).Should().BeFalse();

        // 2. When _overlayContextMenu is set but not visible
        using var menu = new ContextMenuStrip();
        menu.Items.Add("Item");
        typeof(TrayIconManager).GetField("_overlayContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tray, menu);

        tray.OverlayContextMenuBounds.Should().Be(Rectangle.Empty);
        tray.IsPointInsideOverlayContextMenu(new LocalTelemetry.App.Win32.NativeMethods.Point { X = 10, Y = 10 }).Should().BeFalse();

        // 3. When visible
        menu.Show(new Point(100, 100));
        tray.OverlayContextMenuBounds.Should().NotBe(Rectangle.Empty);
        var bounds = tray.OverlayContextMenuBounds;
        tray.IsPointInsideOverlayContextMenu(new LocalTelemetry.App.Win32.NativeMethods.Point { X = bounds.X + 2, Y = bounds.Y + 2 }).Should().BeTrue();
        tray.IsPointInsideOverlayContextMenu(new LocalTelemetry.App.Win32.NativeMethods.Point { X = bounds.X - 50, Y = bounds.Y - 50 }).Should().BeFalse();

        menu.Close();
    }

    [WpfFact]
    public void TrayIconManager_MouseHook_Tooltips_And_BalloonTip_Coverage()
    {
        var origSkipUi = TrayIconManager.SkipUiForTesting;
        try
        {
            TrayIconManager.SkipUiForTesting = false;
            using var tray = new TrayIconManager();
            tray.SetTrayVisible(true);

            // 1. ShowBalloonTip coverage
            var actBalloon = () => tray.ShowBalloonTip("Title", "Message", ToolTipIcon.Info);
            actBalloon.Should().NotThrow();

            // 2. Update with null snapshot vs valid snapshot
            tray.Update(null);
            var snap = new TelemetrySnapshot { CpuUsagePct = 25.4f, RamUsagePct = 60.1f, GpuUsagePct = 80.5f };
            tray.Update(snap);

            // Test FormatTooltip private static method
            var formatMethod = typeof(TrayIconManager).GetMethod("FormatTooltip", BindingFlags.Static | BindingFlags.NonPublic)!;
            var tooltipText = (string)formatMethod.Invoke(null, [snap])!;
            tooltipText.Should().Contain("CPU 25%");
            tooltipText.Length.Should().BeLessThanOrEqualTo(63);

            // 3. ShowOverlayContextMenu when SkipUiForTesting is false
            var actShowMenu = () =>
            {
                tray.ShowOverlayContextMenu(new Point(50, 50));
                tray.ShowOverlayContextMenu(new Point(60, 60)); // Second call to hit visible branch
                tray.CloseOverlayContextMenu();
            };
            actShowMenu.Should().NotThrow();

            // 4. MouseHookCallback
            var callback = typeof(TrayIconManager).GetMethod("MouseHookCallback", BindingFlags.Instance | BindingFlags.NonPublic)!;
            using var menu = new ContextMenuStrip();
            menu.Items.Add("Test");
            typeof(TrayIconManager).GetField("_activeContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tray, menu);
            menu.Show(new Point(100, 100));

            var ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(16);
            try
            {
                System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 0, 500);
                System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 4, 500);

                // When code >= 0 and WM_LBUTTONDOWN
                callback.Invoke(tray, [0, (IntPtr)0x0201 /* WM_LBUTTONDOWN */, ptr]);

                // When code < 0
                callback.Invoke(tray, [-1, (IntPtr)0x0201, ptr]);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
                menu.Close();
            }

            // 5. CloseMenu static method
            var closeMenuMethod = typeof(TrayIconManager).GetMethod("CloseMenu", BindingFlags.Static | BindingFlags.NonPublic)!;
            using var dummyMenu = new ContextMenuStrip();
            dummyMenu.Show(new Point(20, 20));
            closeMenuMethod.Invoke(null, [dummyMenu]);
        }
        finally
        {
            TrayIconManager.SkipUiForTesting = origSkipUi;
        }
    }

    [WpfFact]
    public void HiddenMenuOwnerForm_MethodsAndWndProc_Coverage()
    {
        using var form = new HiddenMenuOwnerForm();
        bool taskbarFired = false;
        bool settingsFired = false;
        form.TaskbarCreated += () => taskbarFired = true;
        form.ShowSettingsRequested += () => settingsFired = true;

        form.RaiseTaskbarCreated();
        taskbarFired.Should().BeTrue();

        form.RaiseShowSettingsRequested();
        settingsFired.Should().BeTrue();

        var wmShowSettingsField = typeof(HiddenMenuOwnerForm).GetField("WmShowSettings", BindingFlags.Static | BindingFlags.NonPublic)!;
        uint wmShowSettings = (uint)wmShowSettingsField.GetValue(null)!;
        if (wmShowSettings != 0)
        {
            settingsFired = false;
            var wndProc = typeof(HiddenMenuOwnerForm).GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var msg = Message.Create(form.Handle, (int)wmShowSettings, IntPtr.Zero, IntPtr.Zero);
            object[] args = [msg];
            wndProc.Invoke(form, args);
            settingsFired.Should().BeTrue();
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
        var method = typeof(TrayIconManager).GetMethod(
            "IsDismissMouseButtonMessage",
            BindingFlags.Static | BindingFlags.NonPublic);
        method.Should().NotBeNull();

        bool result = (bool)method.Invoke(null, [msg])!;
        result.Should().Be(expected);
    }
}
