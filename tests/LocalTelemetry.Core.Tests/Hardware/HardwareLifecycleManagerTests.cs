using System.Net.NetworkInformation;
using System.Reflection;
using FluentAssertions;
using LocalTelemetry.Core.Hardware;
using Microsoft.Win32;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

public class HardwareLifecycleManagerTests
{
    [Fact]
    public void HardwareLifecycleManager_NotifyDisplayChanged_FiresDisplayOrDriverChangedEvent()
    {
        using HardwareLifecycleManager manager = new();
        bool fired = false;
        manager.DisplayOrDriverChanged += () => fired = true;

        manager.NotifyDisplayChanged();

        fired.Should().BeTrue();
    }

    [Fact]
    public void HardwareLifecycleManager_NotifyDevicePnPChanged_FiresDevicePnPChangedEvent()
    {
        using HardwareLifecycleManager manager = new();
        bool fired = false;
        manager.DevicePnPChanged += () => fired = true;

        manager.NotifyDevicePnPChanged();

        fired.Should().BeTrue();
    }

    [Fact]
    public void HardwareLifecycleManager_Instance_ReturnsNonNullSingleton()
    {
        HardwareLifecycleManager instance = HardwareLifecycleManager.Instance;
        instance.Should().NotBeNull();
    }

    [Fact]
    public void HardwareLifecycleManager_Dispose_UnsubscribesSafely()
    {
        HardwareLifecycleManager manager = new();
        Action act = manager.Dispose;
        act.Should().NotThrow();

        // Calling Dispose twice hits the early return
        Action act2 = manager.Dispose;
        act2.Should().NotThrow();
    }

    [Fact]
    public void HardwareLifecycleManager_OnPowerModeChanged_HandlesSuspendAndResume()
    {
        using HardwareLifecycleManager manager = new();
        bool suspended = false;
        bool resumed = false;
        manager.PowerSuspended += () => suspended = true;
        manager.PowerResumed += () => resumed = true;

        MethodInfo? method = typeof(HardwareLifecycleManager).GetMethod("OnPowerModeChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        method.Should().NotBeNull();

        // 1. Suspend
        PowerModeChangedEventArgs suspendArgs = new(Microsoft.Win32.PowerModes.Suspend);
        method.Invoke(manager, [null, suspendArgs]);
        suspended.Should().BeTrue();

        // While suspended, notifications early-return
        bool displayFired = false;
        manager.DisplayOrDriverChanged += () => displayFired = true;
        manager.NotifyDisplayChanged();
        displayFired.Should().BeFalse();

        bool pnpFired = false;
        manager.DevicePnPChanged += () => pnpFired = true;
        manager.NotifyDevicePnPChanged();
        pnpFired.Should().BeFalse();

        // 2. Resume
        PowerModeChangedEventArgs resumeArgs = new(Microsoft.Win32.PowerModes.Resume);
        method.Invoke(manager, [null, resumeArgs]);
        resumed.Should().BeTrue();

        // 3. Other status change
        PowerModeChangedEventArgs statusArgs = new(Microsoft.Win32.PowerModes.StatusChange);
        Func<object?> act = () => method.Invoke(manager, [null, statusArgs]);
        act.Should().NotThrow();
    }

    [Fact]
    public void HardwareLifecycleManager_OnSessionEnding_LogsKnownAndUnknownReasons()
    {
        using HardwareLifecycleManager manager = new();
        MethodInfo? method = typeof(HardwareLifecycleManager).GetMethod("OnSessionEnding", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static);
        method.Should().NotBeNull();

        SessionEndingEventArgs shutdownArgs = new(Microsoft.Win32.SessionEndReasons.SystemShutdown);
        Func<object?> actShutdown = () => method.Invoke(manager, [null, shutdownArgs]);
        actShutdown.Should().NotThrow();

        SessionEndingEventArgs logoffArgs = new(Microsoft.Win32.SessionEndReasons.Logoff);
        Func<object?> actLogoff = () => method.Invoke(manager, [null, logoffArgs]);
        actLogoff.Should().NotThrow();

        SessionEndingEventArgs otherArgs = new((Microsoft.Win32.SessionEndReasons)999);
        Func<object?> actOther = () => method.Invoke(manager, [null, otherArgs]);
        actOther.Should().NotThrow();
    }

    [Fact]
    public void HardwareLifecycleManager_OnSessionSwitch_LogsKnownAndUnknownReasons()
    {
        using HardwareLifecycleManager manager = new();
        MethodInfo? method = typeof(HardwareLifecycleManager).GetMethod("OnSessionSwitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static);
        method.Should().NotBeNull();

        foreach (SessionSwitchReason reason in new[]
        {
            Microsoft.Win32.SessionSwitchReason.SessionLock,
            Microsoft.Win32.SessionSwitchReason.SessionUnlock,
            Microsoft.Win32.SessionSwitchReason.SessionLogon,
            Microsoft.Win32.SessionSwitchReason.SessionLogoff,
            Microsoft.Win32.SessionSwitchReason.RemoteConnect,
            Microsoft.Win32.SessionSwitchReason.RemoteDisconnect,
            (Microsoft.Win32.SessionSwitchReason)999
        })
        {
            SessionSwitchEventArgs args = new(reason);
            Func<object?> act = () => method.Invoke(manager, [null, args]);
            act.Should().NotThrow();
        }
    }

    [Fact]
    public void HardwareLifecycleManager_NetworkEvents_TriggerTopologyChangedWithDebounce()
    {
        using HardwareLifecycleManager manager = new();
        int eventCount = 0;
        manager.NetworkTopologyChanged += () => eventCount++;

        MethodInfo? onAddr = typeof(HardwareLifecycleManager).GetMethod("OnNetworkAddressChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        MethodInfo? onAvail = typeof(HardwareLifecycleManager).GetMethod("OnNetworkAvailabilityChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        onAddr!.Invoke(manager, [null, EventArgs.Empty]);
        eventCount.Should().Be(1);

        // Immediate subsequent call is debounced
        NetworkAvailabilityEventArgs availArgs = (System.Net.NetworkInformation.NetworkAvailabilityEventArgs)
            System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(System.Net.NetworkInformation.NetworkAvailabilityEventArgs));
        onAvail!.Invoke(manager, [null, availArgs]);
        eventCount.Should().Be(1);

        // Reset debounce timestamp to simulate elapsed time
        FieldInfo? field = typeof(HardwareLifecycleManager).GetField("_lastNetworkEvent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        field!.SetValue(manager, DateTime.MinValue);

        onAvail.Invoke(manager, [null, availArgs]);
        eventCount.Should().Be(2);
    }

    [Fact]
    public void HardwareLifecycleManager_NotifyDisplayChanged_DebouncesDuplicateMetrics()
    {
        using HardwareLifecycleManager manager = new();
        int eventCount = 0;
        manager.DisplayOrDriverChanged += () => eventCount++;

        manager.NotifyDisplayChanged();
        eventCount.Should().Be(1);

        // Reset debounce time but leave metric dimensions identical -> returns early without firing
        FieldInfo? field = typeof(HardwareLifecycleManager).GetField("_lastDisplayEvent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        field!.SetValue(manager, DateTime.MinValue);

        manager.NotifyDisplayChanged();
        eventCount.Should().Be(1);

        // Modify lastVirtualWidth to simulate changed resolution -> fires event
        FieldInfo? widthField = typeof(HardwareLifecycleManager).GetField("_lastVirtualWidth", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        widthField!.SetValue(manager, 1);
        field.SetValue(manager, DateTime.MinValue);

        manager.NotifyDisplayChanged();
        eventCount.Should().Be(2);
    }

    [Fact]
    public void HardwareLifecycleManager_OnDisplaySettingsChanged_DelegatesToNotifyDisplayChanged()
    {
        using HardwareLifecycleManager manager = new();
        bool fired = false;
        manager.DisplayOrDriverChanged += () => fired = true;

        MethodInfo? method = typeof(HardwareLifecycleManager).GetMethod("OnDisplaySettingsChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        method!.Invoke(manager, [null, EventArgs.Empty]);

        fired.Should().BeTrue();
    }

    [Fact]
    public void HardwareLifecycleManager_ExceptionsInListeners_AreCaughtGracefully()
    {
        using HardwareLifecycleManager manager = new();
        manager.DisplayOrDriverChanged += () => throw new InvalidOperationException("simulated listener error");
        manager.NetworkTopologyChanged += () => throw new InvalidOperationException("simulated listener error");
        manager.DevicePnPChanged += () => throw new InvalidOperationException("simulated listener error");
        manager.PowerSuspended += () => throw new InvalidOperationException("simulated listener error");

        Action actDisplay = manager.NotifyDisplayChanged;
        actDisplay.Should().NotThrow();

        MethodInfo? triggerNet = typeof(HardwareLifecycleManager).GetMethod("TriggerNetworkChange", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Func<object?> actNet = () => triggerNet!.Invoke(manager, null);
        actNet.Should().NotThrow();

        Action actPnp = manager.NotifyDevicePnPChanged;
        actPnp.Should().NotThrow();

        MethodInfo? onPower = typeof(HardwareLifecycleManager).GetMethod("OnPowerModeChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Func<object?> actPower = () => onPower!.Invoke(manager, [null, new Microsoft.Win32.PowerModeChangedEventArgs(Microsoft.Win32.PowerModes.Suspend)]);
        actPower.Should().NotThrow();
    }

    [Fact]
    public void HardwareLifecycleManager_SessionEvents_AllReasons_Coverage()
    {
        MethodInfo? onSessionSwitch = typeof(HardwareLifecycleManager).GetMethod("OnSessionSwitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        onSessionSwitch.Should().NotBeNull();

        Microsoft.Win32.SessionSwitchReason[] switchReasons =
        [
            Microsoft.Win32.SessionSwitchReason.SessionLock,
            Microsoft.Win32.SessionSwitchReason.SessionUnlock,
            Microsoft.Win32.SessionSwitchReason.SessionLogon,
            Microsoft.Win32.SessionSwitchReason.SessionLogoff,
            Microsoft.Win32.SessionSwitchReason.RemoteConnect,
            Microsoft.Win32.SessionSwitchReason.RemoteDisconnect,
            (Microsoft.Win32.SessionSwitchReason)999
        ];

        foreach (SessionSwitchReason reason in switchReasons)
        {
            SessionSwitchEventArgs e = new(reason);
            Func<object?> act = () => onSessionSwitch.Invoke(null, [null, e]);
            act.Should().NotThrow();
        }

        MethodInfo? onSessionEnding = typeof(HardwareLifecycleManager).GetMethod("OnSessionEnding", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        onSessionEnding.Should().NotBeNull();

        Microsoft.Win32.SessionEndReasons[] endReasons =
        [
            Microsoft.Win32.SessionEndReasons.SystemShutdown,
            Microsoft.Win32.SessionEndReasons.Logoff,
            (Microsoft.Win32.SessionEndReasons)999
        ];

        foreach (SessionEndReasons reason in endReasons)
        {
            SessionEndingEventArgs e = new(reason);
            Func<object?> act = () => onSessionEnding.Invoke(null, [null, e]);
            act.Should().NotThrow();
        }

        // Test exception catch blocks when EventArgs is null
        Func<object?> actEndingNull = () => onSessionEnding.Invoke(null, [null, null]);
        actEndingNull.Should().NotThrow();

        Func<object?> actSwitchNull = () => onSessionSwitch.Invoke(null, [null, null]);
        actSwitchNull.Should().NotThrow();
    }

    [Fact]
    public void HardwareLifecycleManager_SubscriptionHooks_CoverCatchBlocks()
    {
        try
        {
            HardwareLifecycleManager.SubscribeSystemEventsHook = _ => throw new InvalidOperationException("SystemEvents error");
            HardwareLifecycleManager.SubscribeNetworkChangeHook = _ => throw new InvalidOperationException("NetworkChange error");
            HardwareLifecycleManager.UnsubscribeSystemEventsHook = _ => throw new InvalidOperationException("Unsubscribe SystemEvents error");
            HardwareLifecycleManager.UnsubscribeNetworkChangeHook = _ => throw new InvalidOperationException("Unsubscribe NetworkChange error");

            using HardwareLifecycleManager manager = new();
            Action actDispose = manager.Dispose;
            actDispose.Should().NotThrow();
        }
        finally
        {
            HardwareLifecycleManager.SubscribeSystemEventsHook = null;
            HardwareLifecycleManager.SubscribeNetworkChangeHook = null;
            HardwareLifecycleManager.UnsubscribeSystemEventsHook = null;
            HardwareLifecycleManager.UnsubscribeNetworkChangeHook = null;
        }
    }

    [Fact]
    public void HardwareLifecycleManager_SessionUnlock_FiresSessionLockStateChanged()
    {
        using HardwareLifecycleManager manager = new();
        bool? lockedState = null;
        manager.SessionLockStateChanged += state => lockedState = state;

        MethodInfo? onSessionSwitch = typeof(HardwareLifecycleManager).GetMethod(
            "OnSessionSwitch",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        onSessionSwitch.Should().NotBeNull();

        SessionSwitchEventArgs eUnlock = new(Microsoft.Win32.SessionSwitchReason.SessionUnlock);
        onSessionSwitch.Invoke(null, [null, eUnlock]);

        lockedState.Should().BeFalse();

        SessionSwitchEventArgs eLock = new(Microsoft.Win32.SessionSwitchReason.SessionLock);
        onSessionSwitch.Invoke(null, [null, eLock]);

        lockedState.Should().BeTrue();
    }
}
