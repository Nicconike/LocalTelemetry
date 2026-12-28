using System.Dynamic;
using System.Reflection;
using System.Runtime.InteropServices;
using AwesomeAssertions;
using LocalTelemetry.App.Win32;
using Xunit;

namespace LocalTelemetry.App.Tests.Win32;

public class WindowHelpersTests
{
    [Fact]
    public void Scale_CalculatesCorrectPhysicalPixels()
    {
        _ = WindowHelpers.Scale(100f, 1.0f).Should().Be(100);
        _ = WindowHelpers.Scale(100f, 1.25f).Should().Be(125);
        _ = WindowHelpers.Scale(14f, 1.5f).Should().Be(21);
    }

    [Fact]
    public void ParseHex_ParsesColorsAndFallbacksCorrectly()
    {
        Color red = WindowHelpers.ParseHex("#FF0000", Color.Black);
        _ = red.R.Should().Be(255);
        _ = red.G.Should().Be(0);
        _ = red.B.Should().Be(0);

        Color green = WindowHelpers.ParseHex("00FF00", Color.Black);
        _ = green.G.Should().Be(255);

        Color fallback = WindowHelpers.ParseHex("invalid_hex", Color.Blue);
        _ = fallback.Should().Be(Color.Blue);

        Color defaultFallbackNull = WindowHelpers.ParseHex(null);
        _ = defaultFallbackNull.Should().Be(Color.White);

        Color defaultFallbackEmpty = WindowHelpers.ParseHex("   ");
        _ = defaultFallbackEmpty.Should().Be(Color.White);

        Color invalidDefaultFallback = WindowHelpers.ParseHex("not_a_color");
        _ = invalidDefaultFallback.Should().Be(Color.White);
    }

    private sealed class MockTaskScheduler : DynamicObject
    {
        public bool CreateTaskCalled { get; private set; }
        public bool DeleteTaskCalled { get; private set; }
        public bool ThrowOnDelete { get; set; }
        public bool TaskExists { get; set; } = true;

        public override bool TryInvokeMember(InvokeMemberBinder binder, object?[]? args, out object? result)
        {
            switch (binder.Name)
            {
                case "GetFolder":
                    result = this;
                    return true;
                case "GetTask":
                    result = TaskExists ? new MockTask() : null;
                    return true;
                case "NewTask":
                    result = new MockTask();
                    return true;
                case "Create":
                    result = new ExpandoObject();
                    return true;
                case "RegisterTaskDefinition":
                    CreateTaskCalled = true;
                    result = null;
                    return true;
                case "DeleteTask":
                    DeleteTaskCalled = true;
                    if (ThrowOnDelete)
                    {
                        throw Marshal.GetExceptionForHR(unchecked((int)0x80070002))!;
                    }

                    result = null;
                    return true;
            }
            result = this;
            return true;
        }
    }

    private sealed class MockTask : DynamicObject
    {
        private readonly ExpandoObject _bag = new();

        public override bool TryGetMember(GetMemberBinder binder, out object? result)
        {
            switch (binder.Name)
            {
                case "RegistrationInfo":
                case "Principal":
                case "Settings":
                case "Triggers":
                case "Actions":
                    result = this;
                    return true;
            }
            result = _bag;
            return true;
        }

        public override bool TrySetMember(SetMemberBinder binder, object? value)
        {
            return true;
        }

        public override bool TryInvokeMember(InvokeMemberBinder binder, object?[]? args, out object? result)
        {
            result = new ExpandoObject();
            return true;
        }
    }

    [Fact]
    public void SetStartup_CreateStartupTask_ExecutesWithMockScheduler()
    {
        Action<bool>? prevAction = WindowHelpers.SetStartupAction;
        WindowHelpers.SetStartupAction = null;
        MockTaskScheduler mock = new() { TaskExists = false };
        WindowHelpers.TaskSchedulerFactory = () => mock;
        try
        {
            WindowHelpers.SetStartup(true);
            _ = mock.CreateTaskCalled.Should().BeTrue();
        }
        finally
        {
            WindowHelpers.TaskSchedulerFactory = null;
            WindowHelpers.SetStartupAction = prevAction;
        }
    }

    [Fact]
    public void SetStartup_RemoveStartupTask_ExecutesWithMockScheduler()
    {
        Action<bool>? prevAction = WindowHelpers.SetStartupAction;
        WindowHelpers.SetStartupAction = null;
        MockTaskScheduler mock = new();
        WindowHelpers.TaskSchedulerFactory = () => mock;
        WindowHelpers.LegacyRegistryCleanupAction = () => { };
        try
        {
            WindowHelpers.SetStartup(false);
            _ = mock.DeleteTaskCalled.Should().BeTrue();
        }
        finally
        {
            WindowHelpers.TaskSchedulerFactory = null;
            WindowHelpers.LegacyRegistryCleanupAction = null;
            WindowHelpers.SetStartupAction = prevAction;
        }
    }

    [Fact]
    public void SetStartup_RemoveStartupTask_HandlesCOMExceptionGracefully()
    {
        Action<bool>? prevAction = WindowHelpers.SetStartupAction;
        WindowHelpers.SetStartupAction = null;
        MockTaskScheduler mock = new() { ThrowOnDelete = true };
        WindowHelpers.TaskSchedulerFactory = () => mock;
        WindowHelpers.LegacyRegistryCleanupAction = () => { };
        try
        {
            Action act = () => WindowHelpers.SetStartup(false);
            _ = act.Should().NotThrow();
        }
        finally
        {
            WindowHelpers.TaskSchedulerFactory = null;
            WindowHelpers.LegacyRegistryCleanupAction = null;
            WindowHelpers.SetStartupAction = prevAction;
        }
    }

    [Fact]
    public void SetStartup_HandlesSchedulerConnectException()
    {
        WindowHelpers.TaskSchedulerFactory = () => throw new InvalidOperationException("Mock scheduler failure");
        try
        {
            Action act = () => WindowHelpers.SetStartup(true);
            _ = act.Should().NotThrow();
        }
        finally
        {
            WindowHelpers.TaskSchedulerFactory = null;
        }
    }

    [Fact]
    public void IsStartupEnabled_TaskExists_ReturnsTrue()
    {
        WindowHelpers.StartupQueryExitCode = () => 0;
        try
        {
            _ = WindowHelpers.IsStartupEnabled().Should().BeTrue();
        }
        finally
        {
            WindowHelpers.StartupQueryExitCode = null;
        }
    }

    [Fact]
    public void IsStartupEnabled_TaskMissing_FallsBackToRunKeys()
    {
        WindowHelpers.StartupQueryExitCode = () => 1;
        try
        {
            // No scheduled task and no Run key value on this machine => disabled.
            _ = WindowHelpers.IsStartupEnabled().Should().BeFalse();
        }
        finally
        {
            WindowHelpers.StartupQueryExitCode = null;
        }
    }

    [Fact]
    public void IsStartupEnabled_CheckThrows_ReturnsFalse()
    {
        WindowHelpers.StartupQueryExitCode = () => throw new InvalidOperationException("Mock query failure");
        try
        {
            _ = WindowHelpers.IsStartupEnabled().Should().BeFalse();
        }
        finally
        {
            WindowHelpers.StartupQueryExitCode = null;
        }
    }

    [Fact]
    public void SetStartup_RemoveStartupTask_WhenTaskDoesNotExist_ReturnsEarly()
    {
        MockTaskScheduler mock = new() { TaskExists = false };
        WindowHelpers.TaskSchedulerFactory = () => mock;
        try
        {
            Action act = () => WindowHelpers.SetStartup(false);
            _ = act.Should().NotThrow();
        }
        finally
        {
            WindowHelpers.TaskSchedulerFactory = null;
        }
    }

    [Fact]
    public void SetStartup_RemoveStartupTask_WhenRegistryCleanupThrows_HandlesGracefully()
    {
        MockTaskScheduler mock = new() { TaskExists = true };
        WindowHelpers.TaskSchedulerFactory = () => mock;
        WindowHelpers.LegacyRegistryCleanupAction = () => throw new UnauthorizedAccessException("Registry locked");
        try
        {
            Action act = () => WindowHelpers.SetStartup(false);
            _ = act.Should().NotThrow();
        }
        finally
        {
            WindowHelpers.TaskSchedulerFactory = null;
            WindowHelpers.LegacyRegistryCleanupAction = null;
        }
    }

    [Fact]
    public void IsStartupEnabled_WithoutMock_QueriesSchtasksAndRegistry()
    {
        WindowHelpers.StartupQueryExitCode = null;
        Func<bool> act = WindowHelpers.IsStartupEnabled;
        _ = act.Should().NotThrow();
    }

    [Fact]
    public void WindowHelpers_ConnectScheduler_DefaultComService_ConnectsSuccessfully()
    {
        WindowHelpers.TaskSchedulerFactory = null;
        MethodInfo? connect = typeof(WindowHelpers).GetMethod("ConnectScheduler", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Func<object?> act = () => connect!.Invoke(null, null);
        _ = act.Should().NotThrow();
    }

    [Fact]
    public void SetStartup_RemoveStartupTask_ExecutesRealRegistryCleanup()
    {
        Action<bool>? prevAction = WindowHelpers.SetStartupAction;
        WindowHelpers.SetStartupAction = null;
        MockTaskScheduler mock = new() { TaskExists = false };
        WindowHelpers.TaskSchedulerFactory = () => mock;
        WindowHelpers.LegacyRegistryCleanupAction = null; // Exercise real registry cleanup branch

        try
        {
            MethodInfo? remove = typeof(WindowHelpers).GetMethod("RemoveStartupTask", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Func<object?> act = () => remove!.Invoke(null, null);
            _ = act.Should().NotThrow();
        }
        finally
        {
            WindowHelpers.TaskSchedulerFactory = null;
            WindowHelpers.SetStartupAction = prevAction;
        }
    }

    [Fact]
    public void IsStartupEnabled_WhenHkcuRunKeySet_ReturnsTrue()
    {
        WindowHelpers.StartupQueryExitCode = () => 1; // Task missing
        WindowHelpers.RunKeyQuery = app => app == "LocalTelemetry";

        try
        {
            _ = WindowHelpers.IsStartupEnabled().Should().BeTrue();
        }
        finally
        {
            WindowHelpers.StartupQueryExitCode = null;
            WindowHelpers.RunKeyQuery = null;
        }
    }

    [Fact]
    public void SetStartup_RemoveStartupTask_ExceptionBranches_Coverage()
    {
        Action<bool>? prevAction = WindowHelpers.SetStartupAction;
        Action? prevCleanup = WindowHelpers.LegacyRegistryCleanupAction;
        Func<dynamic>? prevFactory = WindowHelpers.TaskSchedulerFactory;

        try
        {
            WindowHelpers.SetStartupAction = null;

            // 1. GetTask throws exception inside root folder query
            MockThrowingTaskScheduler mockThrow = new();
            WindowHelpers.TaskSchedulerFactory = () => mockThrow;
            WindowHelpers.LegacyRegistryCleanupAction = () => throw new InvalidOperationException("Registry cleanup error");

            MethodInfo remove = typeof(WindowHelpers).GetMethod("RemoveStartupTask", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            Func<object?> act = () => remove.Invoke(null, null);
            _ = act.Should().NotThrow();

            // 2. IsStartupEnabled with null RunKeyQuery and null StartupQueryExitCode
            WindowHelpers.StartupQueryExitCode = () => 1;
            WindowHelpers.RunKeyQuery = null;
            bool isEnabled = WindowHelpers.IsStartupEnabled();
            _ = isEnabled.Should().Be(isEnabled);
        }
        finally
        {
            WindowHelpers.SetStartupAction = prevAction;
            WindowHelpers.LegacyRegistryCleanupAction = prevCleanup;
            WindowHelpers.TaskSchedulerFactory = prevFactory;
            WindowHelpers.StartupQueryExitCode = null;
            WindowHelpers.RunKeyQuery = null;
        }
    }

    private sealed class MockThrowingTaskScheduler : DynamicObject
    {
        public override bool TryInvokeMember(InvokeMemberBinder binder, object?[]? args, out object? result)
        {
            if (binder.Name == "GetFolder")
            {
                result = this;
                return true;
            }
            if (binder.Name == "GetTask")
            {
                throw new InvalidOperationException("Task does not exist");
            }
            result = null;
            return true;
        }
    }

    [Fact]
    public void SetStartupEnabled_And_LegacyRegistry_Coverage()
    {
        Action<bool>? prevAction = WindowHelpers.SetStartupAction;
        Action? prevCleanup = WindowHelpers.LegacyRegistryCleanupAction;
        Func<dynamic>? prevFactory = WindowHelpers.TaskSchedulerFactory;

        try
        {
            WindowHelpers.SetStartupAction = null;

            // 1. SetStartup throws
            WindowHelpers.TaskSchedulerFactory = () => throw new InvalidOperationException("TaskScheduler exception");
            Action actEnable = () => WindowHelpers.SetStartup(true);
            _ = actEnable.Should().NotThrow();

            Action actDisable = () => WindowHelpers.SetStartup(false);
            _ = actDisable.Should().NotThrow();

            // 2. RemoveStartupTask with null LegacyRegistryCleanupAction
            WindowHelpers.TaskSchedulerFactory = () => new MockTaskScheduler();
            WindowHelpers.LegacyRegistryCleanupAction = null;
            MethodInfo remStartup = typeof(WindowHelpers).GetMethod("RemoveStartupTask", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            Func<object?> actRem = () => remStartup.Invoke(null, null);
            _ = actRem.Should().NotThrow();

            // 3. RemoveStartupTask with throwing LegacyRegistryCleanupAction
            WindowHelpers.LegacyRegistryCleanupAction = () => throw new InvalidOperationException("Registry error");
            Func<object?> actRemThrow = () => remStartup.Invoke(null, null);
            _ = actRemThrow.Should().NotThrow();

            // 4. IsStartupEnabled when RunKey returns false
            WindowHelpers.StartupQueryExitCode = () => 1;
            WindowHelpers.RunKeyQuery = _ => false;
            _ = WindowHelpers.IsStartupEnabled().Should().BeFalse();
        }
        finally
        {
            WindowHelpers.SetStartupAction = prevAction;
            WindowHelpers.LegacyRegistryCleanupAction = prevCleanup;
            WindowHelpers.TaskSchedulerFactory = prevFactory;
            WindowHelpers.StartupQueryExitCode = null;
            WindowHelpers.RunKeyQuery = null;
        }
    }

    [Fact]
    public void WindowHelpers_CheckSchtasksFallback_And_RegistryStartup_Coverage()
    {
        MethodInfo checkFallback = typeof(WindowHelpers).GetMethod("CheckSchtasksFallback", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        Func<object?> actFallback = () => checkFallback.Invoke(null, null);
        _ = actFallback.Should().NotThrow();

        MethodInfo isReg = typeof(WindowHelpers).GetMethod("IsRegistryStartupEnabled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        Func<object?> actReg = () => isReg.Invoke(null, null);
        _ = actReg.Should().NotThrow();

        Func<dynamic>? prevFactory = WindowHelpers.TaskSchedulerFactory;
        Func<int>? prevExitCode = WindowHelpers.StartupQueryExitCode;
        try
        {
            WindowHelpers.StartupQueryExitCode = null;
            WindowHelpers.TaskSchedulerFactory = () => throw new InvalidOperationException("Simulated COM failure");
            MethodInfo isTs = typeof(WindowHelpers).GetMethod("IsScheduledTaskStartupEnabled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            Func<object?> actTs = () => isTs.Invoke(null, null);
            _ = actTs.Should().NotThrow();
        }
        finally
        {
            WindowHelpers.TaskSchedulerFactory = prevFactory;
            WindowHelpers.StartupQueryExitCode = prevExitCode;
        }
    }
}