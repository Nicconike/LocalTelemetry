# :gamepad-2: Gaming OSD & Native Hook Architecture

LocalTelemetry provides an in-game **Gaming OSD** built across managed C# (.NET 11) and an optional native C++ hook DLL (`LocalTelemetry.OsdHook`).

## :layers: System Architecture

```mermaid
flowchart TD
    subgraph CoreFps["Core FPS, Detection & Hook Stats"]
        Etw["<b>EtwFpsCaptureProvider.cs</b><br/>DXGI Present ETW Events"]
        Agg["<b>FrameTimeAggregator.cs</b><br/>FPS, 1% / 0.1% Lows & Graph"]
        Detector["<b>GameDetector & GameDiscovery</b><br/>Foreground & Library Detection"]
        FpsReader["<b>HookFpsReader</b><br/>Reads HookFpsStats from Shared Mem"]
    end

    subgraph ManagedOsd["Managed Gaming OSD (LocalTelemetry.App)"]
        Manager["<b>GamingOsdManager.cs</b><br/>Lifecycle, Presets & Z-Order"]
        Window["<b>GamingOsdWindow.cs</b><br/>Layered Window (Borderless)"]
        ShmPub["<b>OsdSharedMemoryPublisher.cs</b><br/>LocalTelemetry_OsdSharedMem"]
        Rtss["<b>RtssSharedMemoryWriter.cs</b><br/>RTSSSharedMemoryV2"]
        Injector["<b>OsdHookInjector.cs</b><br/>DLL Injection & Vulkan Layer"]
    end

    subgraph NativeHook["Native C++17 Hook (LocalTelemetry.OsdHook.dll)"]
        ShmRead["<b>SharedMemReader</b><br/>Reads ARGB & Writes HookFpsStats"]
        HookDll["<b>Graphics API Renderers</b><br/>DX9 • DX11 • DX12 • OpenGL • Vulkan"]
    end

    Etw -->|"Present timestamps"| Agg
    Agg -->|"FrameTimeSnapshot"| Manager
    Detector -->|"Active game PID"| Manager
    FpsReader -.->|"Hook FPS"| Manager

    Manager -->|"Borderless / Windowed"| Window
    Manager -->|"ARGB frame buffer"| ShmPub
    Manager -->|"Formatted OSD text"| Rtss
    Manager -->|"Exclusive fullscreen"| Injector

    ShmPub -->|"Frame buffer"| ShmRead
    ShmRead -->|"Overlays frame"| HookDll
    Injector -->|"Injects"| HookDll

    class Etw,Agg,Detector,FpsReader coreNode
    class Manager appNode
    class Window,ShmPub,Rtss,Injector shellNode
    class ShmRead,HookDll nativeNode

    classDef coreNode fill:#1e1b4b,stroke:#6366f1,stroke-width:2px,color:#ffffff
    classDef appNode fill:#0c2b4d,stroke:#3b82f6,stroke-width:2px,color:#ffffff
    classDef shellNode fill:#062d1f,stroke:#10b981,stroke-width:2px,color:#ecfdf5
    classDef nativeNode fill:#3b1406,stroke:#f97316,stroke-width:2px,color:#ffedd5
```

## :cpu: Managed Components (`Core` & `App`)

- **`EtwFpsCaptureProvider` & `FrameTimeAggregator`**: Capture DXGI present events via ETW and compute average FPS, 1% low, 0.1% low, min/max FPS, frame time (ms), and present mode (`FrameTimeSnapshot`).
- **`GameDetector` & `GameDiscovery`**: Detect installed Steam, Epic, Xbox, GOG, and custom folder games, plus foreground 3D processes.
- **`GamingOsdManager`**: Coordinates `GamingOsdWindow` (including `PrivateFontCollection` custom `.ttf`/`.otf` font loading, 96 DPI pixel-baseline rendering to prevent double-scaling, and monitor bounds clamping), `GlobalHotkeyManager`, `OsdHookInjector`, `HookFpsReader`, refresh timers, and foreground Z-order recovery.
- **`OsdSharedMemoryPublisher`**: Publishes rendered `Format32bppPArgb` bitmaps to `Local\LocalTelemetry_OsdSharedMem` (24-byte header + pixel buffer).
- **`RtssSharedMemoryWriter`**: Publishes formatted OSD text into `RTSSSharedMemoryV2` when RivaTuner Statistics Server is active.
- **`OsdHookInjector`**: Injects `LocalTelemetry.OsdHook.dll` (`TryEnsureInjected`) and manages the Vulkan implicit layer (`SyncVulkanImplicitLayer`).

## :code-xml: Native C++ Hook (`src/LocalTelemetry.OsdHook/`)

The native DLL builds with **CMake** (C++17) and **MinHook v1.3.3**:

- **`SharedMemReader`**: Maps `Local\LocalTelemetry_OsdSharedMem` to read ARGB frames and publishes `HookFpsStats` (`ProcessId`, `CurrentFps`, `FrameTimeMs`, `ApiName`) back to `HookFpsReader`.
- **Graphics API Renderers**:
    - `Dx9OverlayRenderer`: Direct3D 9 `Present` / `Reset` hooks.
    - `Dx11OverlayRenderer`: DXGI `IDXGISwapChain::Present` D3D11 overlay compositing.
    - `Dx12OverlayRenderer`: DXGI `IDXGISwapChain3` D3D12 command-queue compositing.
    - `OpenGlOverlayRenderer`: `wglSwapBuffers` OpenGL texture compositing.
    - `VulkanOverlayRenderer`: Vulkan implicit layer (`LocalTelemetry_VulkanLayer.json`) `vkQueuePresentKHR` compositing.
