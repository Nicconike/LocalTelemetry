using System.Reflection;
using AwesomeAssertions;
using LocalTelemetry.App.Overlay;
using LocalTelemetry.App.Settings;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Models;
using Xunit;

namespace LocalTelemetry.App.Tests.Overlay;

public sealed class TaskbarOverlayManagerTests : IDisposable
{
    public TaskbarOverlayManagerTests()
    {
        TaskbarOverlay.SkipShowWindowForTesting = true;
        TaskbarOverlay.SkipMouseHookForTesting = true;
        TaskbarOverlay.SkipTimersForTesting = true;
        TaskbarOverlay.SkipEmbedForTesting = true;
        TaskbarOverlayManager.SkipDisplaySettingsChangedHookForTesting = true;
        DisplayInfo.SkipIsWindowCheckForTesting = true;
    }

    public void Dispose()
    {
        DisplayInfo.EnumerateDisplaysOverride = null;
        DisplayInfo.SkipIsWindowCheckForTesting = false;
        TaskbarEmbedder.ExplorerSecondaryTrayWndsOverride = null;
        TaskbarEmbedder.ExplorerTrayWndOverride = null;
    }

    [Fact]
    public void TaskbarOverlayManager_Show_WithPrimaryMode_SpawnsOnlyPrimary()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DisplayMode = "primary";

        DisplayInfo.EnumerateDisplaysOverride = () =>
        [
            new DisplayInfo { Id = "primary", Index = 0, IsPrimary = true, TaskbarHwnd = new IntPtr(0x1001) },
            new DisplayInfo { Id = "display_2", Index = 1, IsPrimary = false, TaskbarHwnd = new IntPtr(0x2002) }
        ];

        List<TaskbarOverlay> createdOverlays = [];
        using TaskbarOverlayManager manager = new(cfg);
        manager.OverlayFactory = (c, d) =>
        {
            TaskbarOverlay overlay = new(c, d);
            createdOverlays.Add(overlay);
            return overlay;
        };

        manager.Show();

        _ = manager.GetActiveOverlays().Should().HaveCount(1);
        _ = manager.PrimaryOverlay.Should().NotBeNull();
        _ = createdOverlays.Should().HaveCount(1);
        _ = (createdOverlays[0].TargetDisplay?.Id.Should().Be("primary"));
    }

    [Fact]
    public void TaskbarOverlayManager_Show_WithAllMode_SpawnsAllAvailableTaskbars()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DisplayMode = "all";

        DisplayInfo.EnumerateDisplaysOverride = () =>
        [
            new DisplayInfo { Id = "primary", Index = 0, IsPrimary = true, TaskbarHwnd = new IntPtr(0x1001) },
            new DisplayInfo { Id = "display_2", Index = 1, IsPrimary = false, TaskbarHwnd = new IntPtr(0x2002) },
            new DisplayInfo { Id = "display_3", Index = 2, IsPrimary = false, TaskbarHwnd = IntPtr.Zero }
        ];

        List<TaskbarOverlay> createdOverlays = [];
        using TaskbarOverlayManager manager = new(cfg);
        manager.OverlayFactory = (c, d) =>
        {
            TaskbarOverlay overlay = new(c, d);
            createdOverlays.Add(overlay);
            return overlay;
        };

        manager.Show();

        _ = manager.GetActiveOverlays().Should().HaveCount(2);
        _ = createdOverlays.Should().HaveCount(2);
        _ = createdOverlays.Select(o => o.TargetDisplay?.Id).Should().Contain(["primary", "display_2"]);
    }

    [Fact]
    public void TaskbarOverlayManager_Show_WithCustomMode_SpawnsOnlySelected()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DisplayMode = "custom";
        cfg.Overlay.EnabledDisplays = ["display_2"];

        DisplayInfo.EnumerateDisplaysOverride = () =>
        [
            new DisplayInfo { Id = "primary", Index = 0, IsPrimary = true, TaskbarHwnd = new IntPtr(0x1001) },
            new DisplayInfo { Id = "display_2", Index = 1, IsPrimary = false, TaskbarHwnd = new IntPtr(0x2002) }
        ];

        List<TaskbarOverlay> createdOverlays = [];
        using TaskbarOverlayManager manager = new(cfg);
        manager.OverlayFactory = (c, d) =>
        {
            TaskbarOverlay overlay = new(c, d);
            createdOverlays.Add(overlay);
            return overlay;
        };

        manager.Show();

        _ = manager.GetActiveOverlays().Should().HaveCount(1);
        _ = (createdOverlays[0].TargetDisplay?.Id.Should().Be("display_2"));
    }

    [Fact]
    public void TaskbarOverlayManager_UpdateSnapshot_BroadcastsToAllActiveOverlays()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DisplayMode = "all";

        DisplayInfo.EnumerateDisplaysOverride = () =>
        [
            new DisplayInfo { Id = "primary", Index = 0, IsPrimary = true, TaskbarHwnd = new IntPtr(0x1001) },
            new DisplayInfo { Id = "display_2", Index = 1, IsPrimary = false, TaskbarHwnd = new IntPtr(0x2002) }
        ];

        TelemetrySnapshot snap = new() { CpuUsagePct = 42f };
        using TaskbarOverlayManager manager = new(cfg);
        List<TaskbarOverlay> createdOverlays = [];
        manager.OverlayFactory = (c, d) =>
        {
            TaskbarOverlay overlay = new(c, d);
            createdOverlays.Add(overlay);
            return overlay;
        };

        manager.Show();
        manager.UpdateSnapshot(snap);

        foreach (TaskbarOverlay overlay in createdOverlays)
        {
            FieldInfo? snapField = typeof(TaskbarOverlay).GetField("_snap", BindingFlags.NonPublic | BindingFlags.Instance);
            _ = (snapField?.GetValue(overlay).Should().Be(snap));
        }
    }

    [Fact]
    public void TaskbarOverlayManager_DoubleClick_ForwardedToManagerEvent()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DisplayMode = "primary";

        DisplayInfo.EnumerateDisplaysOverride = () =>
        [
            new DisplayInfo { Id = "primary", Index = 0, IsPrimary = true, TaskbarHwnd = new IntPtr(0x1001) }
        ];

        using TaskbarOverlayManager manager = new(cfg);
        TaskbarOverlay? created = null;
        manager.OverlayFactory = (c, d) =>
        {
            created = new TaskbarOverlay(c, d);
            return created;
        };

        string? receivedAction = null;
        manager.OnDoubleClick += action => receivedAction = action;

        manager.Show();
        _ = created.Should().NotBeNull();

        created.OnDoubleClick?.Invoke("taskmanager");

        _ = receivedAction.Should().Be("taskmanager");
    }

    [Fact]
    public void SettingsDtoMapping_MultiDisplayProperties_RoundTrips()
    {
        AppSettings cfg = new();
        cfg.Overlay.DisplayMode = "custom";
        cfg.Overlay.EnabledDisplays = ["primary", "display_2"];

        DisplayInfo.EnumerateDisplaysOverride = () =>
        [
            new DisplayInfo { Id = "primary", FriendlyName = "Primary Display", IsPrimary = true, TaskbarHwnd = new IntPtr(0x1001) },
            new DisplayInfo { Id = "display_2", FriendlyName = "Secondary Display", IsPrimary = false, TaskbarHwnd = new IntPtr(0x2002) }
        ];

        SettingsDto dto = SettingsDtoMapping.ToDto(cfg);
        _ = dto.Overlay.DisplayMode.Should().Be("custom");
        _ = dto.Overlay.EnabledDisplays.Should().BeEquivalentTo("primary", "display_2");
        _ = dto.Overlay.DetectedDisplays.Should().HaveCount(2);
        _ = dto.Overlay.DetectedDisplays[0].Name.Should().Be("Primary Display");

        AppSettings targetCfg = new();
        SettingsDtoMapping.ApplyTo(targetCfg, dto);
        _ = targetCfg.Overlay.DisplayMode.Should().Be("custom");
        _ = targetCfg.Overlay.EnabledDisplays.Should().BeEquivalentTo("primary", "display_2");
    }

    [Fact]
    public void TaskbarOverlayManager_Show_WithSecondaryMode_SpawnsOnlySecondary()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DisplayMode = "secondary";

        DisplayInfo.EnumerateDisplaysOverride = () =>
        [
            new DisplayInfo { Id = "primary", Index = 0, IsPrimary = true, TaskbarHwnd = new IntPtr(0x1001) },
            new DisplayInfo { Id = "display_2", Index = 1, IsPrimary = false, TaskbarHwnd = new IntPtr(0x2002) }
        ];

        List<TaskbarOverlay> createdOverlays = [];
        using TaskbarOverlayManager manager = new(cfg);
        manager.OverlayFactory = (c, d) =>
        {
            TaskbarOverlay overlay = new(c, d);
            createdOverlays.Add(overlay);
            return overlay;
        };

        manager.Show();

        _ = manager.GetActiveOverlays().Should().HaveCount(1);
        _ = createdOverlays.Should().HaveCount(1);
        _ = (createdOverlays[0].TargetDisplay?.Id.Should().Be("display_2"));
    }

    [Fact]
    public void TaskbarOverlayManager_Show_WithSecondaryMode_SingleDisplayFallbackToPrimary()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DisplayMode = "secondary";

        DisplayInfo.EnumerateDisplaysOverride = () =>
        [
            new DisplayInfo { Id = "primary", Index = 0, IsPrimary = true, TaskbarHwnd = new IntPtr(0x1001) }
        ];

        List<TaskbarOverlay> createdOverlays = [];
        using TaskbarOverlayManager manager = new(cfg);
        manager.OverlayFactory = (c, d) =>
        {
            TaskbarOverlay overlay = new(c, d);
            createdOverlays.Add(overlay);
            return overlay;
        };

        manager.Show();

        _ = manager.GetActiveOverlays().Should().HaveCount(1);
        _ = createdOverlays.Should().HaveCount(1);
        _ = (createdOverlays[0].TargetDisplay?.Id.Should().Be("primary"));
    }

    [WpfFact]
    public void TaskbarOverlayManager_Lifecycle_Sync_Timers_And_Constraints()
    {
        List<DisplayInfo> displays =
        [
            new() { Id = "primary", Index = 0, IsPrimary = true, FriendlyName = "Display 1", TaskbarHwnd = new IntPtr(0x1001) },
            new() { Id = "display_2", Index = 1, IsPrimary = false, FriendlyName = "Display 2", TaskbarHwnd = new IntPtr(0x2002) }
        ];
        DisplayInfo.EnumerateDisplaysOverride = () => displays;

        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DisplayMode = "all";

        TaskbarOverlayManager manager = new(cfg)
        {
            OverlayFactory = (c, d) => new TaskbarOverlay(c, d)
        };

        // Before Show: properties return defaults
        _ = manager.IsTaskbarSpaceConstrained.Should().BeFalse();
        _ = manager.AvailableSlotWidth.Should().Be(0);

        bool constraintFired = false;
        manager.TaskbarSpaceConstraintChanged += (_, _) => constraintFired = true;

        manager.Show();
        _ = manager.GetActiveOverlays().Should().HaveCount(2);

        // Update existing overlays via SyncOverlays
        manager.SyncOverlays("Re-sync");
        _ = manager.GetActiveOverlays().Should().HaveCount(2);

        // Update snapshot, refresh, and hide while overlays active
        manager.UpdateSnapshot(new LocalTelemetry.Core.Models.TelemetrySnapshot { CpuUsagePct = 25f });
        manager.RefreshOverlays();
        manager.Hide();
        manager.Show();

        // Remove obsolete overlay when display_2 disconnects
        displays.RemoveAt(1);
        manager.SyncOverlays("Disconnect");
        _ = manager.GetActiveOverlays().Should().HaveCount(1);

        // Forward constraint event via reflection
        MethodInfo? onConstraint = typeof(TaskbarOverlayManager).GetMethod("OnPrimaryConstraintChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        _ = onConstraint!.Invoke(manager, [true, 180]);
        _ = constraintFired.Should().BeTrue();

        // Timers, mouse hook, recovery, and display settings changed handler
        manager.PauseAllTimers();
        manager.ResumeAllTimers();
        manager.StopMouseHook();
        manager.RecoverTaskbars("TestRecovery");

        MethodInfo? onDisplayChanged = typeof(TaskbarOverlayManager).GetMethod("OnDisplaySettingsChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        _ = onDisplayChanged!.Invoke(manager, [null, EventArgs.Empty]);

        // Dispose and verify no-op paths after disposal
        manager.Dispose();
        _ = onDisplayChanged.Invoke(manager, [null, EventArgs.Empty]);
        manager.RecoverTaskbars("AfterDispose");
        manager.SyncOverlays("AfterDispose");
    }

    [WpfFact]
    public void TaskbarOverlayManager_SystemEventsHook_Coverage()
    {
        AppSettings cfg = new();
        bool origSkipHook = TaskbarOverlayManager.SkipDisplaySettingsChangedHookForTesting;
        try
        {
            TaskbarOverlayManager.SkipDisplaySettingsChangedHookForTesting = false;
            TaskbarOverlayManager manager = new(cfg);
            _ = manager.Should().NotBeNull();
            manager.Dispose();
        }
        finally
        {
            TaskbarOverlayManager.SkipDisplaySettingsChangedHookForTesting = origSkipHook;
        }
    }

    [WpfFact]
    public void TaskbarOverlayManager_OnDisplaySettingsChanged_ErrorHandling_Coverage()
    {
        AppSettings cfg = new();
        using TaskbarOverlayManager manager = new(cfg);

        Func<List<DisplayInfo>>? origEnum = DisplayInfo.EnumerateDisplaysOverride;
        try
        {
            DisplayInfo.EnumerateDisplaysOverride = () => throw new InvalidOperationException("Simulated display change sync error");
            MethodInfo onDisplayChanged = typeof(TaskbarOverlayManager).GetMethod("OnDisplaySettingsChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            Func<object?> act = () => onDisplayChanged.Invoke(manager, [null, EventArgs.Empty]);
            _ = act.Should().NotThrow();
        }
        finally
        {
            DisplayInfo.EnumerateDisplaysOverride = origEnum;
        }
    }

    [WpfFact]
    public void TaskbarOverlayManager_PostDispose_And_HiddenGuards_AreHandledSafely()
    {
        AppSettings cfg = new()
        {
            Overlay = new OverlayConfig { Visible = false }
        };
        using TaskbarOverlayManager manager = new(cfg);

        // UpdateSnapshot & RecoverTaskbars when Visible = false
        manager.UpdateSnapshot(new TelemetrySnapshot());
        manager.RecoverTaskbars("Hidden");

        // RefreshOverlays & UpdateSnapshot & Dispose twice after Dispose
        manager.Dispose();
        manager.RefreshOverlays();
        manager.UpdateSnapshot(new TelemetrySnapshot());
        manager.Dispose();

        _ = manager.GetActiveOverlays().Should().BeEmpty();
    }

    [WpfFact]
    public void TaskbarOverlayManager_WireOverlayCallbacks_HwndChange_And_CustomFallback()
    {
        AppSettings cfg = new();
        cfg.Overlay.Visible = true;
        cfg.Overlay.DisplayMode = "custom";
        cfg.Overlay.EnabledDisplays = ["missing_display"];

        List<DisplayInfo> displays =
        [
            new() { Id = "primary", Index = 0, IsPrimary = true, FriendlyName = "Display 1", TaskbarHwnd = new IntPtr(0x1001) }
        ];
        DisplayInfo.EnumerateDisplaysOverride = () => displays;

        bool showMenuCalled = false;
        bool closeMenuCalled = false;
        bool openSettingsCalled = false;
        bool toggleCalled = false;
        bool exitCalled = false;

        using TaskbarOverlayManager manager = new(cfg)
        {
            OverlayFactory = (c, d) => new TaskbarOverlay(c, d),
            ShowContextMenuAction = _ => showMenuCalled = true,
            IsContextMenuOpen = () => true,
            IsPointInsideContextMenu = _ => true,
            GetContextMenuBounds = () => new Rectangle(0, 0, 100, 100),
            CloseContextMenuAction = () => closeMenuCalled = true,
            OnOpenSettingsRequested = () => openSettingsCalled = true,
            OnToggleOverlayRequested = () => toggleCalled = true,
            OnExitRequested = () => exitCalled = true,
        };

        // Custom display missing -> falls back to primary
        manager.Show();
        _ = manager.GetActiveOverlays().Should().HaveCount(1);

        TaskbarOverlay overlay = manager.PrimaryOverlay;
        overlay.ShowContextMenuAction?.Invoke(Point.Empty);
        _ = (overlay.IsContextMenuOpen?.Invoke().Should().BeTrue());
        _ = (overlay.IsPointInsideContextMenu?.Invoke(default).Should().BeTrue());
        _ = (overlay.GetContextMenuBounds?.Invoke().Should().Be(new Rectangle(0, 0, 100, 100)));
        overlay.CloseContextMenuAction?.Invoke();
        overlay.OnOpenSettingsRequested?.Invoke();
        overlay.OnToggleOverlayRequested?.Invoke();
        overlay.OnExitRequested?.Invoke();

        _ = showMenuCalled.Should().BeTrue();
        _ = closeMenuCalled.Should().BeTrue();
        _ = openSettingsCalled.Should().BeTrue();
        _ = toggleCalled.Should().BeTrue();
        _ = exitCalled.Should().BeTrue();

        // UpdateExistingOverlay when TaskbarHwnd changes
        displays[0] = displays[0] with { TaskbarHwnd = new IntPtr(0x9999) };
        manager.SyncOverlays("HwndChanged");

        // OnDisplaySettingsChanged while visible
        MethodInfo onDisplayChanged = typeof(TaskbarOverlayManager).GetMethod("OnDisplaySettingsChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        _ = onDisplayChanged.Invoke(manager, [null, EventArgs.Empty]);
    }
}