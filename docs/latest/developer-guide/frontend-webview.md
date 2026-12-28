# :palette: Svelte 5 Frontend & WebView2 Bridge

LocalTelemetry's settings panel is built with **Svelte 5 Runes**, **TypeScript**, and **Vite**, hosted inside Microsoft WebView2.

## :layers-arrow-up: Tech Stack & Tooling

- **Framework**: Svelte 5 using runes (`$state`, `$derived`, `$effect`).
- **Build Tool**: Vite (`vite.config.js`).
- **Package Manager**: **Bun** (`bun install`, `bun run build`).
- **CSS**: Scoped CSS custom properties and theme tokens (`app.css`, `themes.ts`).

> [!CAUTION]
> Always use Svelte 5 runes (`$state`, `$derived`, `$effect`). Do not use legacy Svelte 3/4 reactive syntax (`$:`) or `export let`.

---

## :radio: WebView2 IPC Bridge Architecture

Communication between the C# WPF host (`SettingsShell.xaml.cs`) and the Svelte frontend occurs asynchronously using JSON WebMessages:

- **Inbound (JavaScript -> C#)**: `window.chrome.webview.postMessage(JSON.stringify(envelope))`
- **Outbound (C# -> JavaScript)**: `CoreWebView2.PostWebMessageAsJson(jsonString)`

```mermaid
sequenceDiagram
    autonumber

    box "Background Monitor" #0f2942
    participant Monitor as App.xaml.cs<br/>(LiveTelemetryIpc)
    end

    box "Settings Host (.NET 11 + WebView2)" #1e1b4b
    participant CSharp as SettingsShell.xaml.cs<br/>(CoreWebView2 Bridge)
    end

    box "Svelte 5 SPA (Bun / Vite)" #11322b
    participant Svelte as bridge.ts & $state Stores<br/>(12 Pages)
    end

    rect rgba(56, 189, 248, 0.12)
    Note over CSharp, Svelte: Phase 1: Startup Hydration
    Svelte->>+CSharp: getSettings & getSystemInfo
    CSharp-->>-Svelte: settingsDto & systemInfoDto (Hydrate $state)
    end

    rect rgba(16, 185, 129, 0.12)
    Note over Monitor, Svelte: Phase 2: Live Dashboard Streaming
    Monitor->>Monitor: Publish snapshot & probes to Shared Memory
    Svelte->>+CSharp: getTelemetrySnapshot (DashboardPage poll)
    CSharp->>Monitor: LiveTelemetryIpc.TryRead()
    CSharp-->>-Svelte: telemetrySnapshot (Update Sparklines & GPU Processes)
    end

    rect rgba(139, 92, 246, 0.12)
    Note over CSharp, Svelte: Phase 3: Native Actions, OSD Discovery & Updates
    Svelte->>+CSharp: getDiscoveredGames / browseOsdExe / copyDiagnosticReport
    CSharp-->>-Svelte: discoveredGames / browsedOsdExe / diagnosticReportResult
    end

    rect rgba(245, 158, 11, 0.12)
    Note over CSharp, Svelte: Phase 4: Preference Persistence
    Svelte->>+CSharp: saveSettings(payload)
    CSharp->>CSharp: Validate Schema & Save settings.json
    CSharp-->>-Svelte: saved
    end
```

---

## :bridge: Bridge Messaging Workflow

1. **State Hydration**: On mount, `bridge.ts` dispatches `getSettings` and `getSystemInfo`. The C# host responds with serialized DTOs that hydrate Svelte `$state` stores.
2. **Live Dashboard Streaming**: `DashboardPage.svelte` polls `getTelemetrySnapshot`. `SettingsShell.xaml.cs` reads snapshots from `LiveTelemetryIpc` (`Local\LocalTelemetry_LiveTelemetry`) when running out-of-process, updating `Sparkline.svelte` and `MetricMeter.svelte`.
3. **Gaming OSD Discovery**: `GamingOsdPage.svelte` requests `getDiscoveredGames` and `getRunningProcesses`, and invokes native file/folder pickers via `browseOsdExe` and `browseOsdGameFolder`.
4. **Settings Persistence**: When the user edits preferences, `saveSettings` sends updated values to C#. The host validates the payload, logs differences, and writes the updated `settings.json` file.
5. **External Actions**: Specialized messages handle folder browsing (`openFolder`), URL navigation (`openUrl`), diagnostic copy (`copyDiagnosticReport`), database export (`exportDatabase`), and Windows SRUM extraction (`importWindowsUsage`).

::: tip Definitive IPC Message Specification
For complete JSON request and response payloads across all bridge messages, see the [WebView2 & Named Pipe IPC Protocol Reference](./reference/ipc-protocol.md).
:::
