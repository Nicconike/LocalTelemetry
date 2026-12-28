# :app-window: Win32 Taskbar Hooking & Overlay Interop

LocalTelemetry embeds a high-performance GDI+ render surface directly into native Windows taskbar processes (`Shell_TrayWnd` and `Shell_SecondaryTrayWnd`).

## :layers: Win32 Taskbar Hierarchy & State Machine

Taskbar overlay coordination across displays is managed by `TaskbarOverlayManager.cs`, delegating to `TaskbarOverlay.cs` and `TaskbarEmbedder.cs`:

```mermaid
flowchart TD
    %% 1. DESKTOP & TASKBAR ROOT
    Desktop["<b>Windows Desktop</b><br/>HWND 0"] --> Tray["<b>Shell_TrayWnd</b><br/>Native Windows Taskbar HWND"]

    %% 2. OS SHELL ARCHITECTURES (SIDE BY SIDE)
    subgraph Win10Arch["Windows 10 Classic Shell"]
        direction TB
        ReBar["<b>ReBarWindow32</b><br/>Taskbar Control Container"]
        TaskSw["<b>MSTaskSwWClass</b><br/>Running Apps TaskBand"]
        ShrinkBand["<b>ShrinkTaskBand Interop</b><br/>Reserves Pixel Space on Win10"]
        ReBar --> TaskSw --> ShrinkBand
    end

    subgraph Win11Arch["Windows 11 Modern Shell"]
        direction TB
        Win11Bridge["<b>DesktopWindowContentBridge</b><br/>XAML Islands Taskbar Canvas"]
    end

    Tray --> ReBar
    Tray --> Win11Bridge

    %% 3. EMBEDDING STRATEGY
    ChildMode["<b>Native Child Window (SetParent HWND)</b><br/>WS_CHILD • WS_EX_TOOLWINDOW • WS_EX_LAYERED"]

    ShrinkBand --> ChildMode
    Win11Bridge --> ChildMode

    %% 4. TASKBAR OVERLAY SURFACE & RUNTIME
    subgraph OverlayComponent["LocalTelemetry Taskbar Overlay Surface"]
        direction TB
        GdiSurface["<b>GDI+ Render Surface (NativeWindow)</b><br/>Double-Buffered Memory DC Paint"]
        Watchdog["<b>Heartbeat Watchdog (5s & 1s)</b><br/>Tracks Taskbar HWND Validity"]
        MouseHook["<b>Low-Level Mouse Hook</b><br/>WH_MOUSE_LL Click & DblClick"]

        GdiSurface --> Watchdog
        GdiSurface --> MouseHook
    end

    ChildMode --> GdiSurface

    class Desktop,Tray,ReBar,TaskSw,Win11Bridge shellNode
    class ShrinkBand,Watchdog,MouseHook toolNode
    class ChildMode childNode
    class GdiSurface surfaceNode

    classDef shellNode fill:#0b1329,stroke:#38bdf8,stroke-width:1.5px,color:#e0f2fe
    classDef toolNode fill:#18181b,stroke:#a1a1aa,stroke-width:1.5px,color:#f4f4f5
    classDef childNode fill:#064e3b,stroke:#34d399,stroke-width:2px,color:#ffffff
    classDef surfaceNode fill:#1e3a8a,stroke:#60a5fa,stroke-width:2px,color:#ffffff
```

### Overlay Deployment Lifecycle State Machine

The overlay deployment lifecycle is governed by the `OverlayDeploymentState` state machine, driven by `TaskbarEmbedder.cs` and the heartbeat watchdog:

```mermaid
stateDiagram-v2
    direction TB
    [*] --> Uninitialized
    Uninitialized --> Active : Taskbar found & window embedded
    Uninitialized --> Failed : Taskbar handle unavailable
    Active --> Recovering : Explorer restart detected (5s watchdog)
    Recovering --> Active : Re-embedding succeeds
    Recovering --> Failed : Re-embedding fails
    Failed --> Recovering : Periodic retry cycle
    Active --> [*] : User disables overlay
```

---

## :settings: Native Taskbar Embedding (`TaskbarEmbedder`)

`TaskbarEmbedder.cs` anchors the overlay window directly into the taskbar hierarchy:

1. **Window Identification**: Calls `FindWindow("Shell_TrayWnd", null)` to locate the primary taskbar handle.
2. **Child Reparenting**: Invokes Win32 `SetParent(overlayHwnd, taskbarHwnd)`. This makes the overlay an authentic child control of the taskbar shell.
3. **Window Styles**:
    - `WS_CHILD`: Operates within parent taskbar coordinates.
    - `WS_EX_TOOLWINDOW`: Hides the overlay from the Windows Alt+Tab task switcher.
    - `WS_EX_NOACTIVATE`: Prevents the overlay from stealing focus when clicked.
    - `WS_EX_LAYERED`: Enables GDI+ transparent color keying and alpha blending.
4. **TaskBand Space Reservation (Windows 10)**: On classic taskbars, calls `ShrinkTaskBand` to reduce the app band width and reserve space for metrics.

---

## :palette: GDI+ Render Pipeline & Typography

`TaskbarOverlay.cs` uses a double-buffered memory surface to render telemetry metrics:

- **Sub-Pixel Typography**: Uses `TextRenderer.DrawText` and `TextRenderer.MeasureText` for crisp, sub-pixel GDI ClearType rendering.
- **Dynamic Color Keying**: In transparent layered mode, invokes `SetLayeredWindowAttributes` with `LWA_COLORKEY` using the configured background key color (`#1c1b19` default).
- **Double-Buffered Rendering**: Allocates an off-screen buffer via `BufferedGraphicsManager.Current.Allocate`, flushing to the taskbar DC via `buf.Render(hdc)` to eliminate flicker.

---

## :square-mouse-pointer: Low-Level Mouse Monitor (`WH_MOUSE_LL`)

Because native child windows on the taskbar can have mouse messages intercepted by Explorer, LocalTelemetry registers a global low-level mouse hook:

- Intercepts `WM_RBUTTONUP` within overlay bounds to display the custom dark-mode context menu.
- Intercepts `WM_LBUTTONDBLCLK` to trigger configured actions (`Task Manager` or `Settings`).
- Single left-clicks pass through to Windows without modifying taskbar focus.

---

## :folder-sync: Watchdog & Recovery Loop

- **5-Second Watchdog**: Monitors the taskbar handle. If Explorer restarts (`explorer.exe`), the watchdog detects the new shell handle and re-embeds the overlay.
- **1-Second Repositioning Loop**: Tracks taskbar dimension changes, screen resolution shifts, and application icon movements to keep the overlay aligned.

---

## :monitor: Multi-Monitor Architecture (`TaskbarOverlayManager`)

`TaskbarOverlayManager.cs` orchestrates multiple `TaskbarOverlay` instances across all active display monitors.

### Multi-Display Taskbar Identification

Windows manages taskbars across separate Win32 window classes:
- **Primary Monitor**: Explorer assigns the class `Shell_TrayWnd` to the primary taskbar.
- **Secondary Monitors**: Explorer assigns the class `Shell_SecondaryTrayWnd` to every secondary taskbar.

`DisplayInfo.EnumerateDisplays()` enumerates monitors using the Win32 `EnumDisplayMonitors` API. It matches each display device path to its corresponding taskbar handle:

```csharp
// Locates all secondary taskbars owned by explorer.exe
while ((hwnd = SafeFindWindowEx(IntPtr.Zero, hwnd, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
{
    // Associate secondary HWND with corresponding monitor rect
}
```

### Mixed-DPI & Per-Monitor Coordinate Mapping

Multi-monitor systems frequently combine displays with different scale factors (e.g. 150% laptop screen and 100% desktop monitor):

1. **Per-Monitor DPI Discovery**: The overlay queries `GetDpiForWindow(hwnd)` or `GetDpiForMonitor` to determine the exact display scale factor.
2. **Independent Layout Calculation**: Each `TaskbarOverlay` calculates its font size, metric column spacing, and graph widths independently.
3. **Virtual Desktop Coordinates**: Secondary taskbars reside at non-zero virtual desktop coordinates (e.g. `X = -1920` or `X = 2560`). The overlay anchors child coordinates relative to parent taskbar bounds rather than absolute screen origin.

### Display Settings Synchronization

`TaskbarOverlayManager` subscribes to the `SystemEvents.DisplaySettingsChanged` event:

- When you connect or disconnect a monitor, Windows fires this notification.
- The manager marshals the update to the UI `SynchronizationContext` (`_uiCtx`) and invokes `SyncOverlays("DisplaySettingsChanged notification")`, refreshing visible overlays.
- It discards disposed overlay instances and instantiates new overlays based on user settings (`displayMode: "all"`, `"secondary"`, or `"custom"`). When `"custom"` selects no currently connected displays, `ResolveCustomDisplayIds` falls back to the primary display.

---

## :ruler: Taskbar Space Probing & Shell Controls

- **Non-Embedded Space Probing (`ProbeSpaceConstraint`)**: `TaskbarEmbedder.ProbeSpaceConstraint(Size)` (exposed via `TaskbarOverlay` and `TaskbarOverlayManager`) measures the target taskbar slot width and updates `AvailableSlotWidth` and `IsTaskbarSpaceConstrained` even before the overlay is embedded or shown.
- **Taskbar Shell Controls (`TaskbarItemsService`)**: When the overlay is visible and space is constrained, **Settings -> Overlay** displays a **Manage Taskbar Items** button that opens the **Free Taskbar Space** modal (`TaskbarSpaceModal.svelte`). `TaskbarItemsService` reads and updates Windows taskbar settings (`Widgets`, `Task View`, `Search` mode, and `Combine taskbar buttons`) directly from the modal.
