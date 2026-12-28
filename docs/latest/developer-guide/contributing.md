# :git-branch: Contributing & Coding Standards

Contributions to **LocalTelemetry** are welcome. Follow these coding standards, development workflows, and pull request requirements when contributing.

---

## :monitor-pc: Development Prerequisites & Setup

Ensure the following tools are installed before contributing:

- **Operating System**: Windows 10 or Windows 11 (64-bit x64).
- **Runtime & SDK**: [.NET 11 SDK](https://dotnet.microsoft.com/download) (latest release).
- **Frontend Runtime**: [Bun](https://bun.sh/) (exclusive package manager for Svelte assets).
- **IDE**: Visual Studio 2026+ (with desktop workload) or VS Code (with C# Dev Kit).

### Initial Environment Setup

```powershell
# 1. Install frontend dependencies and build UI bundle
cd src/LocalTelemetry.App/Settings/wwwroot
bun install
bun run build
cd ../../../..

# 2. Build the full .NET 11 solution
dotnet build --configuration Debug

# 3. Verify tests pass
dotnet test --solution LocalTelemetry.slnx --configuration Debug
```

---

## :file-text: Coding Standards

### :file-code: C# Backend Standards (.NET 11 / C# 15)

- **File-Scoped Namespaces**: Use file-scoped namespaces for all C# files (`namespace LocalTelemetry.Core;`).
- **Class Sealing**: Mark all internal and concrete classes as `sealed` unless designing explicitly for inheritance.
- **Primary Constructors**: Use primary constructors where appropriate for DI service injection.
- **Structured Logging**: Use `ILogger<T>` for structured diagnostic output. Never write bare console messages.
- **Configuration Pattern**: Use `IOptions<T>` models for reading application configuration.
- **Exception Handling**: Never swallow exceptions silently. Log via `Log.Error(...)`, handle the failure, or rethrow.
- **XML Documentation**: Provide XML comments (`/// <summary>`) on all public types, methods, and properties.
- **Zero Suppressions Policy**: Never use `<NoWarn>`, `#pragma warning disable`, or `[SuppressMessage]`. Fix the underlying code directly.
- **Code Formatting**: Verify formatting before pushing changes:

```powershell
dotnet format --verify-no-changes
```

### :test-tube-diagonal: Hardware Mocking & Test Infrastructure

Physical hardware sensors (MSRs, SMU mailboxes, discrete GPUs, batteries) cannot run inside continuous integration runners. `LocalTelemetry.Core` provides `internal static` test seams to simulate hardware states deterministically:

- **Timer Control**: Set `HardwareMonitor.SuppressTimerForTesting = true` to prevent automatic polling in unit tests.
- **Hardware Fault Injection**:
    - `ThrowInReadGpuPctForTesting = true`: Simulates driver timeouts or GPU TDR resets.
    - `ThrowInReadBatteryForTesting = true`: Simulates missing or failed battery telemetry.
    - `ThrowInNetworkChangeForTesting = true`: Simulates network interface disconnects.
- **Synthetic Sensor Readings**:
    - `MockBatteryRatesForTesting = (chargeRate, dischargeRate)`: Supplies mock charge and discharge values in Watts.
- **Cleanup**: Always reset test flags in an `IDisposable` fixture or `finally` block to prevent test pollution across suites.

### :squares-subtract: Svelte 5 Frontend Standards

- **Bun Package Manager**: Always use **Bun** (`bun install`, `bun run build`, `bun run test`). Never use npm, yarn, or pnpm.
- **Svelte 5 Runes**: Build state using runes (`$state`, `$derived`, `$effect`, `$props`). Never use legacy reactive syntax (`$:`) or `export let`.
- **TypeScript Strict Mode**: Enforce complete type annotations. Avoid `any` types.
- **Frontend Testing**: Write unit tests using Vitest in `tests/LocalTelemetry.App.Tests/Settings/wwwroot/`.

### :book-open: Documentation Standards

- Keep sentences short, direct, and unambiguous (maximum 20-25 words per sentence).
- Use active voice and consistent technical terms. One instruction per sentence.

---

## :git-pull-request: Branching & Pull Request Lifecycle

### Branch Naming Conventions

Prefix branch names with the category of change:

- `feature/<description>`: New capabilities or hardware drivers.
- `fix/<description>`: Defect repairs in production code.
- `refactor/<description>`: Code structure updates without behavior changes.
- `docs/<description>`: Documentation additions and corrections.
- `test/<description>`: Test suite additions and coverage improvements.

### Pull Request Checklist

Before submitting a pull request:

1. Verify that `dotnet build` succeeds without compiler warnings.
2. Run `dotnet format --verify-no-changes` to confirm code style compliance.
3. Run all unit tests with `dotnet test --solution LocalTelemetry.slnx --configuration Debug` and ensure all test cases pass.
4. Run Svelte tests with `bun run test` in the test directory.
5. Provide a descriptive title and fill out the pull request template completely.

---

## :palette: Contributing Hardware Brand Colors

LocalTelemetry detects installed hardware components and applies official vendor brand colors in [BrandColorDefaults.cs](https://github.com/Nicconike/LocalTelemetry/blob/master/src/LocalTelemetry.Core/Models/BrandColorDefaults.cs).

If your hardware uses a generic fallback color, you can contribute official vendor colors:

1. **Authoritative Source**: The hex code must originate from an official brand portal, press kit, or official SVG asset. Provide a verification link in your pull request.
2. **Contrast & Legibility**: Avoid near-black tones or low-contrast pastels that become invisible on default Windows taskbars.
3. **Implementation (`BrandColorDefaults.cs`)**:
    - Add the canonical vendor name and 6-character hex code to `_brand`.
    - Add the vendor key into the appropriate hardware category array (`cpu`, `gpu`, `ram`, `disk`, `nic`, `oem`, or `battery`).
    - If Windows WMI returns abbreviations (e.g. `WD` for `Western Digital`), map the alias in `_alias`.
4. **Verification**: Run `dotnet test --project tests/LocalTelemetry.Core.Tests/LocalTelemetry.Core.Tests.csproj` to verify that `BrandColorDefaultsTests` passes.

---

## :git-commit-horizontal: Commit Message Conventions

This repository strictly enforces the [Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/) specification:

```text
<type>(<scope>): <summary>
```

### Commit Types

- `feat`: New features or capabilities in production code.
- `fix`: Runtime defect repairs in production code only.
- `test`: Adding, updating, or expanding tests.
- `refactor`: Production code changes that do not fix defects or add features.
- `build` / `chore`: Dependency updates, build configurations, or tooling changes.
- `docs`: Documentation updates only.
- `style`: Formatting, whitespace, or lint styling without logic changes.

### Order of Importance

When drafting combined commit messages, changelogs, or summaries, order changes strictly by importance in descending order:

1. Breaking Changes
2. Features (`feat`)
3. Bug Fixes (`fix`)
4. Performance Improvements (`perf`) & Reverts (`revert`)
5. Architecture & Code Refactoring (`refactor`)
6. Build System & Dependencies (`build`)
7. Continuous Integration & Workflows (`ci`)
8. Code Quality, Lints, & Tests (`test`)
9. Documentation & Housekeeping (`docs`, `style`, `chore`)
