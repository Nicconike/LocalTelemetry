using AwesomeAssertions;
using LocalTelemetry.App.Win32;
using Microsoft.Win32;
using Xunit;

namespace LocalTelemetry.App.Tests.Win32;

public sealed class RegistryTaskbarItemsStoreTests
{
    [Fact]
    public void RegistryTaskbarItemsStore_ReadWriteAndNotify_WorksOnTempSubkey()
    {
        string tempKey = @"Software\LocalTelemetry_Test_" + Guid.NewGuid().ToString("N");
        RegistryTaskbarItemsStore store = new();

        try
        {
            store.ReadDword(tempKey, "Missing").Should().BeNull();
            store.WriteDword(tempKey, "Widgets", 1).Should().BeTrue();
            store.ReadDword(tempKey, "Widgets").Should().Be(1);

            store.ReadLocalMachineDword(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentMajorVersionNumber")
                .Should().NotBeNull();
            store.ReadLocalMachineDword(@"SOFTWARE\LocalTelemetry_NonExistent_" + Guid.NewGuid().ToString("N"), "X")
                .Should().BeNull();

            store.NotifyTraySettingsChanged();
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(tempKey, throwOnMissingSubKey: false);
        }
    }
}