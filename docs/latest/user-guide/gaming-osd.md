# :gamepad-2: Gaming OSD & FPS Overlay

LocalTelemetry includes a low-overhead **Gaming OSD** that displays live FPS, frame-time graphs, and hardware metrics inside games.

## :sliders-horizontal: Configuration Tabs

Open **Settings -> Gaming OSD** to configure the overlay across four tabs:

![Gaming OSD Settings](/images/gaming-osd-settings.png)
*Configure the Gaming OSD presets, live preview, layout, metrics, and game rules.*

1. **General & Presets**: Enable the OSD, choose or save custom presets (**Save As...**), set the refresh rate (`1s`, `2s`, or `5s`), and pick a target process or preview on desktop.
2. **Appearance & Layout**: Set the screen corner (`Top Left` to `Bottom Right`), offsets, layout (`Vertical`, `Horizontal`, or `Compact 2-Column Grid`), scale, installed Windows or imported `.ttf`/`.otf` fonts, colors, and opacity.
3. **Metrics**: Toggle FPS, 1% / 0.1% lows, min/avg/max FPS, graphics API label, frame-time sparkline (height, background, and colors), GPU/CPU/fan/commit/disk/network/battery sensors, and FPS threshold colors.
4. **Games & Hotkeys**: Bind global hotkeys, choose which presets **Cycle Preset** (`Ctrl+Shift+P`) cycles through, assign per-game preset overrides, scan installed game libraries, add custom game folders, and manage included or excluded process lists.

## :layout-template: Gaming OSD Presets

Select from 7 built-in presets (plus **Custom** when you modify individual metric toggles):

- **Minimal FPS (Casual)**: Shows live FPS only.
- **Gaming (Default)**: Default preset with FPS, GPU, CPU, and RAM essentials.
- **Competitive / Esports**: Adds 1% low, frame time, and latency-focused stats.
- **Thermals & Fans**: Focuses on CPU/GPU temperatures, power draw, fan RPM, disk temperature, and limit indicators.
- **Laptop / Battery**: Adds battery percentage, charge/discharge wattage, and system clock (hidden on desktops).
- **Enthusiast**: Expands 1% low, frame time, CPU/GPU core and memory clocks, VRAM, RAM, and limit indicators.
- **Benchmark / Frame Pacing**: Enables 1% / 0.1% lows, min/avg/max FPS, Graphics API label, and the frame-time sparkline.
- **Saved & Custom Presets**: Use **Save As...** to store your own named presets, or customize individual toggles at any time.

<video controls autoplay loop muted playsinline style="width: 100%; max-width: 732px; border-radius: 8px; margin: 16px 0;">
    <source src="/videos/gaming-osd-settings.mp4" type="video/mp4" />
</video>

*Switch OSD presets, customize appearance and metrics, and manage auto-detected games and hotkeys.*

## :keyboard: Global Hotkeys

Control the Gaming OSD during gameplay using global hotkeys:

| Action | Default Hotkey | Behavior |
| :--- | :--- | :--- |
| **Toggle OSD** | `Ctrl+Shift+O` | Shows or hides the Gaming OSD. |
| **Cycle Preset** | `Ctrl+Shift+P` | Switches to the next OSD preset. |
| **Reset Benchmark Stats** | `Ctrl+Shift+R` | Clears accumulated min/max/avg and 1% / 0.1% low FPS counters. |
| **Toggle Benchmark** | `Ctrl+Shift+B` | Starts or stops a benchmark session. |

## :layers: Rendering Modes & Exclusive Fullscreen

- **Borderless / Windowed Games**: Renders a lightweight, click-through overlay above the game window.
- **Exclusive Fullscreen Hook (Optional)**: Enable **Exclusive Fullscreen Hook** to display the OSD inside exclusive fullscreen DirectX, OpenGL, and Vulkan games.
- **RTSS Integration**: If RTSS is running, LocalTelemetry can display OSD text through it automatically.
- **Hide from Screenshots**: Enable **Hide from Screenshots** to suppress the OSD during screen captures.

<video controls autoplay loop muted playsinline style="width: 100%; max-width: 732px; border-radius: 8px; margin: 16px 0;">
    <source src="/videos/gaming-osd-ingame.mp4" type="video/mp4" />
</video>

*Live Gaming OSD rendering CPU, GPU, RAM, frame time, and FPS in Counter-Strike 2 (exclusive fullscreen) with **Exclusive Fullscreen Hook** enabled and the `-allow_third_party_software` launch flag.*

> [!NOTE]
> Borderless windowed mode works out of the box with no hooking needed. For games with strict anti-cheat systems, borderless windowed mode is recommended.
