using AwesomeAssertions;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Config;
using Xunit;

namespace LocalTelemetry.App.Tests.Win32;

public sealed class DisplayInfoTests : IDisposable
{
    public DisplayInfoTests()
    {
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
    public void DisplayInfo_EnumerateDisplays_WithMockDisplays_MapsPrimaryAndSecondary()
    {
        List<DisplayInfo> mockDisplays =
        [
            new DisplayInfo
            {
                Id = "primary",
                Index = 0,
                DeviceName = @"\\.\DISPLAY1",
                FriendlyName = "Display 1 (Primary - 2048 x 1280)",
                IsPrimary = true,
                Bounds = new Rectangle(0, 0, 2048, 1280),
                WorkingArea = new Rectangle(0, 0, 2048, 1232),
                TaskbarHwnd = new IntPtr(0x1001)
            },
            new DisplayInfo
            {
                Id = "display_2",
                Index = 1,
                DeviceName = @"\\.\DISPLAY2",
                FriendlyName = "Display 2 (1920 x 1080)",
                IsPrimary = false,
                Bounds = new Rectangle(2048, 0, 1920, 1080),
                WorkingArea = new Rectangle(2048, 0, 1920, 1032),
                TaskbarHwnd = new IntPtr(0x2002)
            },
            new DisplayInfo
            {
                Id = "display_3",
                Index = 2,
                DeviceName = @"\\.\DISPLAY3",
                FriendlyName = "Display 3 (2560 x 1440)",
                IsPrimary = false,
                Bounds = new Rectangle(-2560, 0, 2560, 1440),
                WorkingArea = new Rectangle(-2560, 0, 2560, 1440),
                TaskbarHwnd = IntPtr.Zero
            }
        ];

        DisplayInfo.EnumerateDisplaysOverride = () => mockDisplays;

        List<DisplayInfo> result = DisplayInfo.EnumerateDisplays();
        _ = result.Should().HaveCount(3);
        _ = result[0].IsPrimary.Should().BeTrue();
        _ = result[0].Id.Should().Be("primary");
        _ = result[0].TaskbarHwnd.Should().Be(new IntPtr(0x1001));

        _ = result[1].IsPrimary.Should().BeFalse();
        _ = result[1].Id.Should().Be("display_2");
        _ = result[1].TaskbarHwnd.Should().Be(new IntPtr(0x2002));

        _ = result[2].IsPrimary.Should().BeFalse();
        _ = result[2].Id.Should().Be("display_3");
        _ = result[2].HasTaskbar.Should().BeFalse();
    }

    [Fact]
    public void TaskbarEmbedder_WithSecondaryDisplay_ReturnsTargetTrayWnd()
    {
        AppSettings cfg = new();
        DisplayInfo secDisplay = new()
        {
            Id = "display_2",
            Index = 1,
            IsPrimary = false,
            TaskbarHwnd = new IntPtr(0x5555)
        };

        TaskbarEmbedder embedder = new(cfg, secDisplay);
        _ = embedder.TargetDisplay.Should().Be(secDisplay);
        _ = embedder.GetTargetTrayWnd().Should().Be(new IntPtr(0x5555));
    }

    [Fact]
    public void DisplayInfo_HasTaskbar_WithRealIsWindowCheck_ReturnsFalseForInvalidHwnd()
    {
        DisplayInfo.SkipIsWindowCheckForTesting = false;
        DisplayInfo d = new() { TaskbarHwnd = new IntPtr(0x123456) };
        _ = d.HasTaskbar.Should().BeFalse();
    }

    [Fact]
    public void DisplayInfo_EnumerateDisplays_LiveScreens_And_ErrorHandling()
    {
        DisplayInfo.EnumerateDisplaysOverride = null;
        using Form dummyTray = new() { Bounds = new Rectangle(0, 0, 100, 40) };
        _ = dummyTray.Handle;

        TaskbarEmbedder.ExplorerTrayWndOverride = () => dummyTray.Handle;
        TaskbarEmbedder.ExplorerSecondaryTrayWndsOverride = () => [dummyTray.Handle];

        List<DisplayInfo> list = DisplayInfo.EnumerateDisplays();
        _ = list.Should().NotBeEmpty();
        _ = list[0].IsPrimary.Should().BeTrue();

        // Catch path when ExplorerTrayWndOverride throws
        TaskbarEmbedder.ExplorerTrayWndOverride = () => throw new InvalidOperationException("Simulated display error");
        List<DisplayInfo> emptyOnError = DisplayInfo.EnumerateDisplays();
        _ = emptyOnError.Should().BeEmpty();
    }

    [Fact]
    public void DisplayInfo_BuildDisplayList_MapsEmptyPrimaryAndSecondaryMonitors()
    {
        _ = DisplayInfo.BuildDisplayList([], IntPtr.Zero, []).Should().BeEmpty();

        DisplayInfo.DisplayScreenSnapshot[] screens =
        [
            new(@"\\.\DISPLAY2", false, new Rectangle(1920, 0, 2560, 1440), new Rectangle(1920, 0, 2560, 1400)),
            new(@"\\.\DISPLAY1", true, new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1040)),
        ];
        List<(Rectangle Bounds, nint Hwnd)> secTrays =
        [
            (new Rectangle(1920, 1400, 2560, 40), new IntPtr(0xCAFE)),
        ];

        List<DisplayInfo> list = DisplayInfo.BuildDisplayList(screens, new IntPtr(0xBEEF), secTrays);
        _ = list.Should().HaveCount(2);
        _ = list[0].Id.Should().Be("primary");
        _ = list[0].IsPrimary.Should().BeTrue();
        _ = list[0].TaskbarHwnd.Should().Be(new IntPtr(0xBEEF));
        _ = list[1].Id.Should().Be("display_2");
        _ = list[1].IsPrimary.Should().BeFalse();
        _ = list[1].TaskbarHwnd.Should().Be(new IntPtr(0xCAFE));
    }
}