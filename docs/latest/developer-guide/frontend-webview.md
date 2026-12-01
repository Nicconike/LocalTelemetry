# :palette: Svelte 5 Frontend & WebView2 Bridge

LocalTelemetry's settings panel is built with **Svelte 5 Runes**, **TypeScript**, and **Vite**, hosted inside Microsoft WebView2.

## :settings: Tech Stack & Tooling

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
%%{init: {'theme': 'dark', 'themeVariables': {'fontSize': '13px'}, 'sequence': {'useMaxWidth': false, 'showSequenceNumbers': true}}}%%
sequenceDiagram
    autonumber

    box "WPF Host Process (.NET 11)" #0c2b4d
    participant CSharp as SettingsShell.xaml.cs<br/>(C# WPF Controller)
    end

    box "Embedded Chromium Runtime" #062d1f
    participant WebView as Microsoft WebView2<br/>(CoreWebView2 Engine)
    end

    box "Svelte 5 Frontend (Bun / Vite)" #3b1406
    participant Svelte as Svelte 5 Single-Page App<br/>(TypeScript & $state Runes)
    end

    rect rgba(56, 189, 248, 0.08)
    Note over CSharp, Svelte: Phase 1: Window Initialization & Handshake
    Svelte->>+WebView: window.chrome.webview.postMessage({ type: 'getSettings' })
    WebView->>+CSharp: OnWebMessageReceived("getSettings")
    CSharp->>-WebView: CoreWebView2.PostWebMessageAsJson(settingsDto)
    WebView->>-Svelte: CustomEvent('settings') -> Hydrate $state(settings)

    Svelte->>+WebView: postMessage({ type: 'getSystemInfo' })
    WebView->>+CSharp: OnWebMessageReceived("getSystemInfo")
    CSharp->>-WebView: PostWebMessageAsJson(systemInfoDto)
    WebView->>-Svelte: Populate Hardware & System Specs
    end

    rect rgba(99, 102, 241, 0.08)
    Note over CSharp, Svelte: Phase 2: Live Telemetry & Update Queries
    Svelte->>+WebView: postMessage({ type: 'checkForUpdates', payload: { force: true } })
    WebView->>+CSharp: OnWebMessageReceived("checkForUpdates")
    CSharp->>CSharp: Query GitHub Releases API
    CSharp->>-WebView: PostWebMessageAsJson(updateCheckResultDto)
    WebView->>-Svelte: Show Update Badge & Download Button
    end

    rect rgba(245, 158, 11, 0.08)
    Note over CSharp, Svelte: Phase 3: Preference Persistence & Atomic Commit
    Svelte->>+WebView: postMessage({ type: 'saveSettings', payload })
    WebView->>+CSharp: OnWebMessageReceived("saveSettings")
    CSharp->>CSharp: Validate Schema, Diff Audit Log & Atomic Commit
    CSharp->>-WebView: PostWebMessageAsJson({ type: 'saved' })
    WebView->>-Svelte: Show Save Confirmation Banner
    end
```

---

## :bridge: Bridge Messaging Workflow

1. **State Hydration**: On mount, `bridge.ts` dispatches `getSettings` and `getSystemInfo`. The C# host responds with serialized DTOs that hydrate Svelte `$state` stores.
2. **Settings Persistence**: When the user edits preferences, `saveSettings` sends updated values to C#. The host validates the payload, logs differences, and performs an atomic file swap on `settings.json`.
3. **External Actions**: Specialized messages handle folder browsing (`openFolder`), URL navigation (`openUrl`), database export (`exportDatabase`), and Windows SRUM extraction (`importWindowsUsage`).

::: tip Definitive IPC Message Specification
For complete JSON request and response payloads across all 25 bridge messages, see the [WebView2 & Named Pipe IPC Protocol Reference](./reference/ipc-protocol.md).
:::
