# :laptop: Development Environment Setup

This guide explains how to clone, configure, build, and run **LocalTelemetry** from source code on Windows.

## :wrench: Prerequisites & Tools

Ensure the following tools are installed on your Windows machine:

1. **Operating System**: Windows 10 (v2004+ / build 19041+) or Windows 11 (64-bit x64).
2. **.NET 11 SDK**: Install the official [.NET 11.0 SDK](https://dotnet.microsoft.com/download/dotnet/11.0).
3. **Bun JavaScript Runtime**: Install [Bun](https://bun.sh/) for building the Svelte 5 frontend:
   ```powershell
   powershell -c "irm bun.sh/install.ps1 | iex"
   ```
4. **IDE / Editor**: Visual Studio 2022+ (with *.NET Desktop Development* workload) or VS Code (with *C# Dev Kit* and *Svelte* extensions).

> [!IMPORTANT]
> The Svelte 5 frontend must be managed and built using **Bun** (`bun install` and `bun run build`) to preserve `bun.lock` integrity. Do not use npm, yarn, or pnpm.

---

## :terminal: Setup Instructions

### 1. Clone the Repository

```powershell
git clone https://github.com/Nicconike/LocalTelemetry.git
cd LocalTelemetry
```

### 2. Build the Svelte 5 Frontend

Compile the frontend assets into `dist/` so WebView2 can embed them:

```powershell
cd src/LocalTelemetry.App/Settings/wwwroot
bun install
bun run build
cd ../../../..
```

### 3. Build the .NET Solution

Restore dependencies and build the C# backend solution from the repository root:

```powershell
dotnet build LocalTelemetry.slnx --configuration Debug
```

### 4. Run the Automated Test Suites

Run both frontend Vitest tests and backend C# unit tests:

```powershell
# Run frontend Vitest tests
cd tests/LocalTelemetry.App.Tests/Settings/wwwroot
bun install
bun run test
cd ../../../..

# Run backend C# unit tests
dotnet test LocalTelemetry.slnx --configuration Debug
```

---

## :play: Running in Development Mode

### Running the Host Application

Launch LocalTelemetry from an **elevated (Administrator) terminal**:

```powershell
dotnet run --project src/LocalTelemetry.App
```

> [!IMPORTANT]
> LocalTelemetry requires Administrator privileges to communicate with the `PawnIO` kernel sensor driver. Running from an unprivileged terminal will result in an elevation failure.

### Running Frontend with Hot-Module Reloading (Optional)

During UI development, you can run the Vite dev server with hot module replacement:

```powershell
cd src/LocalTelemetry.App/Settings/wwwroot
bun run dev
```

The dev server runs on `http://localhost:5173`. You can inspect and test Svelte components directly in your browser.

### Running the Documentation Site Locally

To preview documentation changes in real time:

```powershell
cd docs
bun install
bun run docs:dev
```
