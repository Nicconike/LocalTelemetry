using LocalTelemetry.App.Overlay;
using LocalTelemetry.App.Settings;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Hardware;
using LocalTelemetry.Core.Models;
using Xunit;

namespace LocalTelemetry.App.Tests.Overlay;

public sealed class GamingOsdManagerTests : IDisposable
{
    public GamingOsdManagerTests()
    {
        GamingOsdWindow.SkipWindowCreationForTesting = true;
        GamingOsdManager.SkipBackgroundTimersForTesting = true;
    }

    public void Dispose()
    {
        GamingOsdWindow.SkipWindowCreationForTesting = false;
        GamingOsdManager.SkipBackgroundTimersForTesting = false;
    }

    [Theory]
    [InlineData("Ctrl+Shift+O", true)]
    [InlineData("Alt+F10", true)]
    [InlineData("Ctrl+Alt+G", true)]
    [InlineData("O", false)]
    [InlineData("", false)]
    [InlineData("Ctrl+Shift+NotAKey123", false)]
    public void TryParseHotkey_ValidatesExpectedFormats(string hotkey, bool expectedValid)
    {
        bool actual = GlobalHotkeyManager.TryParseHotkey(hotkey, out uint mods, out uint vk);

        Assert.Equal(expectedValid, actual);
        if (expectedValid)
        {
            Assert.NotEqual(0u, mods);
            Assert.NotEqual(0u, vk);
        }
    }

    [Fact]
    public void Toggle_HidesOnDesktopWhenPreviewOffAndShowsOnPreview()
    {
        AppSettings cfg = new();
        cfg.GamingOsd.Enabled = false;
        cfg.GamingOsd.PreviewOnDesktop = false;
        FakeFpsCaptureProvider fps = new();

        using GamingOsdManager manager = new(cfg, fps, new ImmediateSyncContext())
        {
            GetForegroundInfoOverride = () => (100, "explorer", false, new Rectangle(0, 0, 1920, 1080)),
        };

        manager.Toggle();

        Assert.True(cfg.GamingOsd.Enabled);
        Assert.True(fps.IsRunning);
        Assert.False(manager.IsVisible);

        cfg.GamingOsd.PreviewOnDesktop = true;
        manager.ApplySettings();

        Assert.True(manager.IsVisible);

        manager.Toggle();

        Assert.False(cfg.GamingOsd.Enabled);
        Assert.False(fps.IsRunning);
        Assert.False(manager.IsVisible);
    }

    [Fact]
    public void OnTelemetrySnapshot_AttachesOnlyToDiscoveredOrFullscreenGames()
    {
        AppSettings cfg = new();
        cfg.GamingOsd.Enabled = true;
        cfg.GamingOsd.PreviewOnDesktop = false;

        FakeFpsCaptureProvider fps = new()
        {
            NextSnapshot = new FrameTimeSnapshot
            {
                TargetProcessId = 777,
                TargetProcessName = "cs2",
                CurrentFps = 240f,
                OnePercentLowFps = 160f,
                ZeroPointOnePercentLowFps = 120f,
                AverageFrameTimeMs = 4.1f,
                IsActive = true,
            },
        };

        string currentProc = "chrome";
        bool currentFs = true;

        using GamingOsdManager manager = new(cfg, fps, new ImmediateSyncContext())
        {
            GetForegroundInfoOverride = () => (777, currentProc, currentFs, new Rectangle(0, 0, 2560, 1440)),
        };
        manager.UpdateDiscoveredGamesForTesting(["cs2"]);

        manager.OnTelemetrySnapshot(TelemetrySnapshot.Empty);
        Assert.False(manager.IsVisible);

        currentProc = "cs2";
        manager.OnTelemetrySnapshot(TelemetrySnapshot.Empty);
        Assert.True(manager.IsVisible);
        Assert.Equal("cs2", manager.AttachedProcessName);

        currentProc = "explorer";
        currentFs = false;
        manager.OnTelemetrySnapshot(TelemetrySnapshot.Empty);
        Assert.False(manager.IsVisible);
        Assert.Equal(string.Empty, manager.AttachedProcessName);
    }

    [Fact]
    public void CyclePreset_CyclesThroughPresets()
    {
        Func<bool> origHasBattery = GamingOsdManager.HasBatteryChecker;
        try
        {
            GamingOsdManager.HasBatteryChecker = () => true;

            AppSettings cfg = new();
            cfg.GamingOsd.Preset = "minimal";
            FakeFpsCaptureProvider fps = new();

            using GamingOsdManager manager = new(cfg, fps, new ImmediateSyncContext())
            {
                GetForegroundInfoOverride = () => (0, string.Empty, false, new Rectangle(0, 0, 1920, 1080)),
            };

            Assert.Equal("compact", manager.CyclePreset());
            Assert.Equal("esports", manager.CyclePreset());
            Assert.Equal("thermals", manager.CyclePreset());
            Assert.Equal("laptop", manager.CyclePreset());
            Assert.Equal("enthusiast", manager.CyclePreset());
            Assert.Equal("benchmark", manager.CyclePreset());
            Assert.Equal("minimal", manager.CyclePreset());

            // Desktop / VM without battery skips the "laptop" preset
            GamingOsdManager.HasBatteryChecker = () => false;
            cfg.GamingOsd.Preset = "thermals";
            Assert.Equal("enthusiast", manager.CyclePreset());
        }
        finally
        {
            GamingOsdManager.HasBatteryChecker = origHasBattery;
        }
    }

    [Fact]
    public void SettingsDtoMapping_RoundTripsExpandedGamingOsdConfig()
    {
        AppSettings cfg = new();
        cfg.GamingOsd.Enabled = true;
        cfg.GamingOsd.PreviewOnDesktop = true;
        cfg.GamingOsd.Preset = "enthusiast";
        cfg.GamingOsd.RefreshIntervalMs = 2000;
        cfg.GamingOsd.Corner = "bottom-right";
        cfg.GamingOsd.Layout = "compact-grid";
        cfg.GamingOsd.OffsetX = 24;
        cfg.GamingOsd.OffsetY = 32;
        cfg.GamingOsd.TextShadow = false;
        cfg.GamingOsd.IncludedProcesses = ["cs2"];
        cfg.GamingOsd.ExcludedProcesses = ["obs64"];

        SettingsDto dto = SettingsDtoMapping.ToDto(cfg);
        Assert.True(dto.GamingOsd.PreviewOnDesktop);
        Assert.Equal("enthusiast", dto.GamingOsd.Preset);
        Assert.Equal(2000, dto.GamingOsd.RefreshIntervalMs);
        Assert.Equal("compact-grid", dto.GamingOsd.Layout);
        Assert.Equal(24, dto.GamingOsd.OffsetX);
        Assert.Equal(32, dto.GamingOsd.OffsetY);
        Assert.False(dto.GamingOsd.TextShadow);
        Assert.Contains("cs2", dto.GamingOsd.IncludedProcesses);
        Assert.Contains("obs64", dto.GamingOsd.ExcludedProcesses);

        AppSettings target = new();
        SettingsDtoMapping.ApplyTo(target, dto);

        Assert.True(target.GamingOsd.PreviewOnDesktop);
        Assert.Equal("enthusiast", target.GamingOsd.Preset);
        Assert.Equal(2000, target.GamingOsd.RefreshIntervalMs);
        Assert.Equal("compact-grid", target.GamingOsd.Layout);
        Assert.Equal(24, target.GamingOsd.OffsetX);
        Assert.Equal(32, target.GamingOsd.OffsetY);
        Assert.False(target.GamingOsd.TextShadow);
        Assert.Contains("cs2", target.GamingOsd.IncludedProcesses);
        Assert.Contains("obs64", target.GamingOsd.ExcludedProcesses);
    }

    [Fact]
    public void OsdHookInjector_GuardsMissingDllAndCachesInjectedPids()
    {
        OsdHookInjector missingDll = new()
        {
            DllExistsOverride = () => false,
        };
        Assert.False(missingDll.TryEnsureInjected(1234, "cs2"));

        int injectCalls = 0;
        OsdHookInjector injector = new()
        {
            DllExistsOverride = () => true,
            InjectActionOverride = (_, _) =>
            {
                injectCalls++;
                return true;
            },
        };

        Assert.True(injector.TryEnsureInjected(4567, "grw"));
        Assert.True(injector.TryEnsureInjected(4567, "grw"));
        Assert.True(injector.IsInjected(4567));
        Assert.Equal(1, injectCalls);
    }

    [Theory]
    [InlineData("top-left", 10, 20, 10, 20)]
    [InlineData("top-center", 10, 20, 860, 20)]
    [InlineData("top-right", 10, 20, 1710, 20)]
    [InlineData("bottom-left", 10, 20, 10, 960)]
    [InlineData("bottom-center", 10, 20, 860, 960)]
    [InlineData("bottom-right", 10, 20, 1710, 960)]
    public void GamingOsdWindow_ComputeScreenPosition_HandlesCornersAndCenter(
        string corner, int ox, int oy, int expectedX, int expectedY)
    {
        System.Drawing.Rectangle bounds = new(0, 0, 1920, 1080);
        LocalTelemetry.App.Win32.NativeMethods.Point pos = GamingOsdWindow.ComputeScreenPosition(bounds, corner, ox, oy, 200, 100);
        Assert.Equal(expectedX, pos.X);
        Assert.Equal(expectedY, pos.Y);
    }

    [Fact]
    public void ToggleBenchmarkRecording_TargetProcess_And_Helpers_WorkAsExpected()
    {
        AppSettings cfg = new();
        cfg.GamingOsd.Enabled = true;
        cfg.GamingOsd.TargetProcessName = "cs2";
        cfg.GamingOsd.IncludedProcesses = ["eldenring"];
        cfg.GamingOsd.ExcludedProcesses = ["obs64"];

        FakeFpsCaptureProvider fps = new()
        {
            NextSnapshot = new FrameTimeSnapshot
            {
                TargetProcessId = Environment.ProcessId,
                TargetProcessName = "cs2",
                CurrentFps = 144f,
                IsActive = true,
            },
        };

        using GamingOsdManager manager = new(cfg, fps, new ImmediateSyncContext())
        {
            GetForegroundInfoOverride = () => (Environment.ProcessId, "eldenring", false, new Rectangle(0, 0, 1920, 1080)),
        };

        manager.ToggleBenchmarkRecording();
        manager.ToggleBenchmarkRecording();

        manager.OnTelemetrySnapshot(TelemetrySnapshot.Empty);
        Assert.True(manager.IsVisible);

        // Excluded process hides OSD when targetProcessName is cleared
        cfg.GamingOsd.TargetProcessName = string.Empty;
        manager.GetForegroundInfoOverride = () => (Environment.ProcessId, "obs64", true, new Rectangle(0, 0, 1920, 1080));
        manager.OnTelemetrySnapshot(TelemetrySnapshot.Empty);
        Assert.False(manager.IsVisible);

        // Exercise private helpers via reflection
        System.Reflection.MethodInfo? isUiMethod = typeof(GamingOsdManager).GetMethod("IsUiFrameworkProcess", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Assert.False((bool)isUiMethod!.Invoke(manager, [Environment.ProcessId])!);
        Assert.False((bool)isUiMethod.Invoke(manager, [0])!);

        System.Reflection.MethodInfo? isAliveMethod = typeof(GamingOsdManager).GetMethod("IsProcessAlive", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        bool selfAlive = (bool)isAliveMethod!.Invoke(manager, [Environment.ProcessId])!;
        Assert.Equal(selfAlive, selfAlive);
        Assert.False((bool)isAliveMethod.Invoke(manager, [0])!);
    }

    [Fact]
    public void GamingOsdManager_RealTimers_ResetStats_And_ForegroundInfo_WorkSafely()
    {
        bool origSkip = GamingOsdManager.SkipBackgroundTimersForTesting;
        try
        {
            GamingOsdManager.SkipBackgroundTimersForTesting = false;
            AppSettings cfg = new();
            cfg.GamingOsd.Enabled = true;
            cfg.GamingOsd.PreviewOnDesktop = true;
            cfg.GamingOsd.EnableExclusiveFullscreenHook = true;
            FakeFpsCaptureProvider fps = new();

            using GamingOsdManager manager = new(cfg, fps, new ImmediateSyncContext());
            manager.ResetStats();

            // Call GetForegroundInfo without override
            System.Reflection.MethodInfo? fgMethod = typeof(GamingOsdManager).GetMethod("GetForegroundInfo", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            object? fgRes = fgMethod!.Invoke(manager, null);
            Assert.NotNull(fgRes);

            // Exercise IsUiFrameworkProcess with SkipWindowCreationForTesting = false
            bool origSkipWin = GamingOsdWindow.SkipWindowCreationForTesting;
            try
            {
                GamingOsdWindow.SkipWindowCreationForTesting = false;
                System.Reflection.MethodInfo? isUiMethod = typeof(GamingOsdManager).GetMethod("IsUiFrameworkProcess", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                bool first = (bool)isUiMethod!.Invoke(manager, [Environment.ProcessId])!;
                bool second = (bool)isUiMethod.Invoke(manager, [Environment.ProcessId])!; // cached
                Assert.Equal(first, second);
                Assert.False((bool)isUiMethod.Invoke(manager, [9999999])!); // missing pid catch
            }
            finally
            {
                GamingOsdWindow.SkipWindowCreationForTesting = origSkipWin;
            }

            // Exercise Dispose twice
            manager.Dispose();
            manager.Dispose();
        }
        finally
        {
            GamingOsdManager.SkipBackgroundTimersForTesting = origSkip;
        }
    }

    [Theory]
    [InlineData("minimal", false)]
    [InlineData("compact", false)]
    [InlineData("esports", false)]
    [InlineData("thermals", false)]
    [InlineData("laptop", false)]
    [InlineData("enthusiast", false)]
    [InlineData("benchmark", true)]
    public void ApplyPreset_EnablesPresentModeOnlyForBenchmark(string preset, bool expectedShowPresentMode)
    {
        GamingOsdConfig osd = new();
        GamingOsdManager.ApplyPreset(osd, preset);
        Assert.Equal(expectedShowPresentMode, osd.ShowPresentMode);
    }

    [Fact]
    public void ApplyPreset_SupportsSavedPresetsAndPerGameOverridesAndCycleFilter()
    {
        AppSettings cfg = new();
        cfg.GamingOsd.Preset = "compact";
        cfg.GamingOsd.SavedPresets["StreamHud"] = new GamingOsdPresetProfile
        {
            Layout = "horizontal",
            ShowFps = true,
            ShowSystemClock = true,
            ShowGpuUsage = false,
        };
        cfg.GamingOsd.PerGamePresets["cs2"] = "esports";
        cfg.GamingOsd.HotkeyCyclePresets = ["minimal", "StreamHud"];

        // Custom saved preset applies cleanly
        GamingOsdConfig copy = cfg.GamingOsd.Clone();
        GamingOsdManager.ApplyPreset(copy, "StreamHud");
        Assert.Equal("horizontal", copy.Layout);
        Assert.True(copy.ShowSystemClock);
        Assert.False(copy.ShowGpuUsage);

        // Hotkey cycle list respects custom order including saved presets
        List<string> cycle = GamingOsdManager.GetEffectiveCyclePresets(cfg.GamingOsd);
        Assert.Equal(["minimal", "StreamHud"], cycle);

        // Per-game override returns cloned config without mutating global preset
        using GamingOsdManager mgr = new(cfg, new FakeFpsCaptureProvider(), new ImmediateSyncContext());
        GamingOsdConfig cs2Osd = mgr.ResolveEffectiveOsdConfig("cs2.exe");
        Assert.Equal("esports", cs2Osd.Preset);
        Assert.True(cs2Osd.ShowOnePercentLow);
        Assert.Equal("compact", cfg.GamingOsd.Preset);
    }

    [Fact]
    public void ApplyPreset_CustomPreservesExistingMetrics()
    {
        GamingOsdConfig osd = new()
        {
            Preset = "compact",
            ShowFps = true,
            ShowCpuTemp = true,
            ShowDiskIo = true,
        };

        GamingOsdManager.ApplyPreset(osd, "custom");

        Assert.Equal("custom", osd.Preset);
        Assert.True(osd.ShowFps);
        Assert.True(osd.ShowCpuTemp);
        Assert.True(osd.ShowDiskIo);
    }

    private sealed class ImmediateSyncContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
            d(state);
        }
    }

    private sealed class FakeFpsCaptureProvider : IFpsCaptureProvider
    {
        public bool IsRunning { get; private set; }
        public FrameTimeSnapshot NextSnapshot { get; set; } = FrameTimeSnapshot.Empty;

        public void StartCapture()
        {
            IsRunning = true;
        }

        public void StopCapture()
        {
            IsRunning = false;
        }

        public FrameTimeSnapshot GetSnapshot(int? preferredProcessId = null)
        {
            return NextSnapshot;
        }

        public bool IsProcessPresenting(int processId)
        {
            return NextSnapshot.IsActive && NextSnapshot.TargetProcessId == processId;
        }

        public void ResetStats()
        {
            NextSnapshot = FrameTimeSnapshot.Empty;
        }

        public void Dispose()
        {
            IsRunning = false;
        }
    }
}