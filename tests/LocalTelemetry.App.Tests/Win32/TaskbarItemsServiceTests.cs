using AwesomeAssertions;
using LocalTelemetry.App.Win32;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.App.Tests.Win32;

public sealed class TaskbarItemsServiceTests
{
    [Fact]
    public void GetState_ReadsRegistryValuesAndAppliesPolicyAndClamping()
    {
        ITaskbarItemsStore store = Substitute.For<ITaskbarItemsStore>();
        store.ReadLocalMachineDword(TaskbarItemsService.WidgetsPolicyKey, TaskbarItemsService.WidgetsPolicyValue).Returns(0);
        store.ReadDword(TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.WidgetsKey).Returns(1);
        store.ReadDword(TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.TaskViewKey).Returns(0);
        store.ReadDword(TaskbarItemsService.SearchKey, TaskbarItemsService.SearchModeKey).Returns(9);
        store.ReadDword(TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.CombineButtonsKey).Returns(2);

        TaskbarItemsService svc = new(store);
        TaskbarItemsState state = svc.GetState();

        state.WidgetsLocked.Should().BeTrue();
        state.WidgetsEnabled.Should().BeFalse();
        state.TaskViewEnabled.Should().BeFalse();
        state.SearchMode.Should().Be(3);
        state.CombineButtonsAlways.Should().BeFalse();
    }

    [Fact]
    public void SetItem_HandlesAllItemsUnknownAndWriteFailures()
    {
        ITaskbarItemsStore store = Substitute.For<ITaskbarItemsStore>();
        store.WriteDword(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>()).Returns(true);

        TaskbarItemsService svc = new(store);

        svc.SetItem("widgets", 1).Should().BeTrue();
        svc.SetItem("taskView", 0).Should().BeTrue();
        svc.SetItem("searchMode", 2).Should().BeTrue();
        svc.SetItem("combineButtons", 1).Should().BeTrue();
        svc.SetItem("combineButtons", 0).Should().BeTrue();
        svc.SetItem("unknown", 1).Should().BeFalse();
        store.Received(5).NotifyTraySettingsChanged();

        // Failed widgets write marks widgetsLocked
        store.WriteDword(TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.WidgetsKey, 0).Returns(false);
        svc.SetItem("widgets", 0).Should().BeFalse();
        svc.GetState().WidgetsLocked.Should().BeTrue();
    }
}