# :radio: Standalone Notifier IPC Subsystem

**LocalTelemetry.Notifier** is a standalone WinForms executable (`LocalTelemetry.Notifier.exe`) targeting .NET 11, dedicated to displaying non-blocking desktop toast windows.

## :shield-question-mark: Why a Standalone Process?

Rendering alert windows with animations directly in the main host process introduces two risks:

1. **Focus Stealing**: Window activation during full-screen games or video playback can cause applications to lose keyboard focus or minimize to the desktop.
2. **UI Thread Blocking**: Animation timers on the main thread can delay hardware telemetry polling ticks.

Spinning up `LocalTelemetry.Notifier.exe` as an independent secondary process isolates toast windows so they never interrupt full-screen games.

---

## :audio-lines: Named Pipe IPC Communication

`LocalTelemetry.App` starts `LocalTelemetry.Notifier.exe`, passing its **Parent Process ID (PID)** as `args[0]`. Communication takes place over an asynchronous Windows **Named Pipe** (`LocalTelemetryNotifier`):

```mermaid
sequenceDiagram
    autonumber

    box "Primary Host Process (PID: Parent)" #0f2942
    participant App as LocalTelemetry.App<br/>(AlertService & NotificationClient)
    end

    box "Windows Kernel IPC Transport" #11322b
    participant Pipe as Named Pipe Server<br/>(\\.\pipe\LocalTelemetryNotifier)
    end

    box "Isolated Out-of-Process Daemon" #1e1b4b
    participant Notifier as LocalTelemetry.Notifier.exe<br/>(Background Message Pump)
    participant Toast as ToastForm Window<br/>(WS_EX_NOACTIVATE HWND)
    end

    rect rgba(56, 189, 248, 0.12)
    Note over App, Toast: Phase 1: On-Demand Process Bootstrap & Watchdog
    App->>+Notifier: Process.Start("LocalTelemetry.Notifier.exe", parentPid)
    Notifier->>+Pipe: NamedPipeServerStream.WaitForConnectionAsync()
    Notifier->>Notifier: ProcessWatchdog: WaitForExitAsync(parentPid)
    end

    rect rgba(244, 63, 94, 0.12)
    Note over App, Toast: Phase 2: Critical Thermal / Usage Alert Dispatch
    App->>+Pipe: NamedPipeClientStream.Connect(5000ms)<br/>JSON: { Action: 'ShowToast', Title, Body, Tag }
    Pipe->>-Notifier: UTF-8 JSON Deserialized (NotificationMessage)
    Notifier->>+Toast: BeginInvoke -> Instantiate ToastForm
    Toast->>Toast: Play Sound & Slide-in Animation
    Toast-->>-Notifier: Auto-dismiss & Dispose HWND
    end

    rect rgba(139, 92, 246, 0.12)
    Note over App, Toast: Phase 3: Lifecycle Teardown & Fail-Safe Cleanup
    alt Normal Application Shutdown
        App->>+Pipe: JSON: { Action: 'Shutdown' }
        Pipe->>-Notifier: Cancel shutdownCts -> hiddenForm.Close()
    else Unexpected Host Crash
        Notifier->>Notifier: Watchdog detects parentPid exited -> ExitProcess(0)
    end
    end
```

---

## :recycle: On-Demand Lifecycle Management

`LocalTelemetry.Notifier.exe` runs only when threshold alerts and toast notifications are active:

- **`EnsureNotifierLaunched()`**: Starts the notifier process with the parent PID when alerts and toasts are enabled in Settings.
- **`EnsureNotifierStopped()`**: Dispatches a `Shutdown` message over the named pipe and waits up to 800 ms for clean exit before killing the process.
- **Parent PID Watchdog**: If the main host crashes or terminates unexpectedly, the notifier's background watchdog detects parent termination and exits immediately.

---

## :hat-glasses: Non-Activating Window Styling (`WS_EX_NOACTIVATE`)

`ToastForm.cs` configures Win32 window styles to prevent focus interruption:

```csharp
protected override bool ShowWithoutActivation => true;

protected override CreateParams CreateParams
{
    get
    {
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        CreateParams cp = base.CreateParams;
        cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
        return cp;
    }
}
```

- `TopMost = true`: Keeps the toast visible above background windows.
- `WS_EX_TOOLWINDOW`: Hides the notification window from the Alt+Tab task switcher.
- `WS_EX_NOACTIVATE`: Prevents the window from stealing focus when displayed or animated.
- `ShowWithoutActivation`: Overrides standard WinForms focus behavior so keyboard input remains in the active game or application.
