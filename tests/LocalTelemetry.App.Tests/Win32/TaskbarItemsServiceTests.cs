using LocalTelemetry.App.Win32;
using NSubstitute;
using Xunit;

namespace LocalTelemetry.App.Tests.Win32;

public sealed class TaskbarItemsServiceTests
{
    [Fact]
    public void GetState_MissingRegistryValues_ReturnsWindowsDefaults()
    {
        ITaskbarItemsStore store = Substitute.For<ITaskbarItemsStore>();
        store.ReadDword(Arg.Any<string>(), Arg.Any<string>()).Returns((int?)null);

        TaskbarItemsService svc = new(store);
        TaskbarItemsState state = svc.GetState();

        Assert.True(state.WidgetsEnabled);
        Assert.True(state.TaskViewEnabled);
        Assert.Equal(1, state.SearchMode);
        Assert.True(state.CombineButtonsAlways);
    }

    [Fact]
    public void GetState_ReadsAndClampsRegistryValues()
    {
        ITaskbarItemsStore store = Substitute.For<ITaskbarItemsStore>();
        store.ReadDword(TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.WidgetsKey).Returns(0);
        store.ReadDword(TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.TaskViewKey).Returns(1);
        store.ReadDword(TaskbarItemsService.SearchKey, TaskbarItemsService.SearchModeKey).Returns(99);
        store.ReadDword(TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.CombineButtonsKey).Returns(2);

        TaskbarItemsService svc = new(store);
        TaskbarItemsState state = svc.GetState();

        Assert.False(state.WidgetsEnabled);
        Assert.True(state.TaskViewEnabled);
        Assert.Equal(3, state.SearchMode);
        Assert.False(state.CombineButtonsAlways);
    }

    [Theory]
    [InlineData("widgets", 0, TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.WidgetsKey, 0)]
    [InlineData("widgets", 1, TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.WidgetsKey, 1)]
    [InlineData("taskView", 0, TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.TaskViewKey, 0)]
    [InlineData("searchMode", 2, TaskbarItemsService.SearchKey, TaskbarItemsService.SearchModeKey, 2)]
    [InlineData("searchMode", 99, TaskbarItemsService.SearchKey, TaskbarItemsService.SearchModeKey, 3)]
    [InlineData("combineButtons", 1, TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.CombineButtonsKey, 0)]
    [InlineData("combineButtons", 0, TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.CombineButtonsKey, 2)]
    public void SetItem_ValidItem_WritesDwordAndNotifiesExplorer(
        string item,
        int value,
        string expectedSubKey,
        string expectedValueName,
        int expectedValue)
    {
        ITaskbarItemsStore store = Substitute.For<ITaskbarItemsStore>();
        store.WriteDword(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>()).Returns(true);
        TaskbarItemsService svc = new(store);

        bool result = svc.SetItem(item, value);

        Assert.True(result);
        store.Received(1).WriteDword(expectedSubKey, expectedValueName, expectedValue);
        store.Received(1).NotifyTraySettingsChanged();
    }

    [Fact]
    public void SetItem_UnknownItem_ReturnsFalseWithoutBroadcast()
    {
        ITaskbarItemsStore store = Substitute.For<ITaskbarItemsStore>();
        TaskbarItemsService svc = new(store);

        bool result = svc.SetItem("unknown", 1);

        Assert.False(result);
        store.DidNotReceive().WriteDword(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>());
        store.DidNotReceive().NotifyTraySettingsChanged();
    }

    [Fact]
    public void SetItem_WidgetsWriteBlocked_ReturnsFalseAndMarksWidgetsLocked()
    {
        ITaskbarItemsStore store = Substitute.For<ITaskbarItemsStore>();
        store.WriteDword(TaskbarItemsService.ExplorerAdvancedKey, TaskbarItemsService.WidgetsKey, 0).Returns(false);
        TaskbarItemsService svc = new(store);

        bool result = svc.SetItem("widgets", 0);

        Assert.False(result);
        store.DidNotReceive().NotifyTraySettingsChanged();
        Assert.True(svc.GetState().WidgetsLocked);
    }
}