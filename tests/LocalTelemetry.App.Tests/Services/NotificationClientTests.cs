using System.IO.Pipes;
using System.Reflection;
using System.Text;
using AwesomeAssertions;
using LocalTelemetry.App.Services;
using Xunit;

namespace LocalTelemetry.App.Tests.Services;

public class NotificationClientTests
{
    [Fact]
    public void NotificationClient_Dispose_ReleasesResources()
    {
        NotificationClient client = new();
        Action act = client.Dispose;
        _ = act.Should().NotThrow();
    }

    [Fact]
    public async Task NotificationClient_SendToastAsync_FastTimeoutRetries()
    {
        // Pass 1ms connect timeout so attempt 0 and 1 retries execute in ~2ms total
        using NotificationClient client = new("NonExistentPipe_" + Guid.NewGuid().ToString("N"), 1);

        Func<Task> act = async () => await client.SendToastAsync("Test Title", "Test Body", "Tag1");
        _ = await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task NotificationClient_SendShutdownAsync_FastTimeoutRetries()
    {
        using NotificationClient client = new("NonExistentPipe_" + Guid.NewGuid().ToString("N"), 1);

        Func<Task> act = async () => await client.SendShutdownAsync();
        _ = await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task NotificationClient_SendToastAsync_HandlesOperationCanceledException()
    {
        using NotificationClient client = new("NonExistentPipe_" + Guid.NewGuid().ToString("N"), 1000);
        using CancellationTokenSource cts = new(1); // Cancel immediately

        Func<Task> act = async () => await client.SendToastAsync("Title", "Body", null, cts.Token);
        _ = await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task NotificationClient_SendToastAsync_HandlesLockAcquisitionCancellation()
    {
        using NotificationClient client = new("NonExistentPipe_" + Guid.NewGuid().ToString("N"), 1000);
        using CancellationTokenSource cts = new();
        await cts.CancelAsync(); // Already canceled token before entering wait

        Func<Task> act = async () => await client.SendToastAsync("Title", "Body", null, cts.Token);
        _ = await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task NotificationClient_SendToastAsync_SuccessfulPipeCommunication()
    {
        string pipeName = "TestPipe_" + Guid.NewGuid().ToString("N");
        string? received = null;

        using ManualResetEventSlim serverReady = new(false);
        Task serverTask = Task.Run(async () =>
        {
            using NamedPipeServerStream server = new(pipeName, PipeDirection.In);
            serverReady.Set();
            await server.WaitForConnectionAsync();
            using StreamReader reader = new(server, Encoding.UTF8);
            received = await reader.ReadLineAsync();
        }, TestContext.Current.CancellationToken);

        if (serverReady.Wait(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken))
        {
            using NotificationClient client = new(pipeName, 2000);
            await client.SendToastAsync("Test Title", "Test Body", "TestTag", TestContext.Current.CancellationToken);
            await serverTask.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

            _ = received.Should().NotBeNullOrEmpty();
            _ = received.Should().Contain("ShowToast");
            _ = received.Should().Contain("Test Title");
            _ = received.Should().Contain("Test Body");
        }
    }

    [Fact]
    public async Task NotificationClient_SendShutdownAsync_SuccessfulPipeCommunication()
    {
        string pipeName = "TestShutdownPipe_" + Guid.NewGuid().ToString("N");
        string? received = null;

        using ManualResetEventSlim serverReady = new(false);
        Task serverTask = Task.Run(async () =>
        {
            using NamedPipeServerStream server = new(pipeName, PipeDirection.In);
            serverReady.Set();
            await server.WaitForConnectionAsync();
            using StreamReader reader = new(server, Encoding.UTF8);
            received = await reader.ReadLineAsync();
        }, TestContext.Current.CancellationToken);

        if (serverReady.Wait(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken))
        {
            using NotificationClient client = new(pipeName, 2000);
            await client.SendShutdownAsync(TestContext.Current.CancellationToken);
            await serverTask.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

            _ = received.Should().NotBeNullOrEmpty();
            _ = received.Should().Contain("Shutdown");
        }
    }

    [Fact]
    public void NotificationClient_MultipleDispose_DoesNotThrow()
    {
        NotificationClient client = new();
        client.Dispose();
        Action act = client.Dispose;
        _ = act.Should().NotThrow();
    }

    [Fact]
    public async Task NotificationClient_ExecuteAttemptAsync_UnexpectedException_HandlesGracefully()
    {
        using NotificationClient client = new();
        MethodInfo? method = typeof(NotificationClient).GetMethod("ExecuteAttemptAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        _ = method.Should().NotBeNull();

        Type msgType = typeof(NotificationClient).GetNestedType("NotificationMessage", System.Reflection.BindingFlags.NonPublic)!;
        object msg = Activator.CreateInstance(msgType)!;
        msgType.GetProperty("Action")?.SetValue(msg, "ShowToast");

        // Passing invalid negative timeout (-5) causes ConnectAsync to throw ArgumentOutOfRangeException, hitting catch (Exception ex)
        Task task = (Task)method.Invoke(client, [msg, 0, -5, CancellationToken.None])!;
        await task;
    }
}