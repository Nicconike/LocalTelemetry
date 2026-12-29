# :rocket: CI/CD Pipelines & GitHub Workflows

LocalTelemetry uses **GitHub Actions** for continuous integration, code quality analysis, documentation deployment, and automated release packaging.

All workflows pin actions to immutable 40-character commit SHAs in compliance with OpenSSF Scorecard supply-chain standards.

## :settings: Workflows Breakdown

All workflow definitions are located in `.github/workflows/`:

```cmd
.github/workflows/
├── ci.yml           # CI build, format check, and automated test pipeline
├── release.yml      # Automated semantic release, Inno Setup, NuGet, and SLSA provenance
├── docs.yml         # VitePress documentation build and GitHub Pages deployment
├── sync.yml         # Pull request branch auto-sync and Dependabot rebase
├── project.yml         # GitHub Projects v2 automated issue & PR triage
├── issues.yml          # Automated issue closing on develop, feedback clearing, and stale cleanup
├── labeler.yml         # Automatic PR labeling based on changed file paths
├── codeql.yml       # CodeQL static security analysis
├── scorecard.yml    # OpenSSF Scorecard supply-chain audit
└── sonar.yml        # SonarCloud code quality analysis
```

```mermaid
flowchart LR
    %% COLUMN 1: CONTINUOUS INTEGRATION
    subgraph TrackCI["1. Continuous Integration (ci.yml)"]
        direction TB
        TriggerCI["<b>Push / Pull Request</b><br/>master & develop (filtered paths)"]
        Commitlint["<b>Commit Lint</b><br/>Conventional Commits (parallel)"]
        Vitest["<b>Frontend & Release Tests</b><br/>Svelte 5 Vitest • Release Suite (parallel)"]
        DotNetBuild["<b>.NET 11 & C++ OsdHook Build</b><br/>Format Check • CMake • dotnet build"]
        DotNetTest["<b>xUnit Tests & Coverage</b><br/>Core • App • Notifier • Codecov"]

        TriggerCI --> Commitlint
        Commitlint --> Vitest
        Vitest --> DotNetBuild
        DotNetBuild --> DotNetTest
    end

    %% COLUMN 2: SECURITY, QUALITY & REPO AUTOMATION
    subgraph TrackQuality["2. Security, Quality & Automation"]
        direction TB
        TriggerQuality["<b>Push, PR, Issues & Schedules</b><br/>Events & daily/weekly crons"]
        CodeQL["<b>CodeQL & Scorecard</b><br/>codeql.yml • scorecard.yml"]
        Sonar["<b>SonarCloud Gate</b><br/>sonar.yml (Quality & Coverage)"]
        DocsDeploy["<b>VitePress Docs</b><br/>docs.yml (GitHub Pages)"]
        RepoAuto["<b>PR Sync, Labeler & Triage</b><br/>sync.yml • labeler.yml<br/>project.yml • issues.yml"]

        TriggerQuality --> CodeQL
        CodeQL --> Sonar
        Sonar --> DocsDeploy
        DocsDeploy --> RepoAuto
    end

    %% COLUMN 3: AUTOMATED RELEASE PIPELINE
    subgraph TrackRelease["3. Automated Release (release.yml)"]
        direction TB
        TriggerRelease["<b>Push to Branch</b><br/>master & develop"]
        BuildPkg["<b>Build, OsdHook & Inno Setup</b><br/>Win-x64 • NuGet Pack • Scoop • Cosign"]
        SemRel["<b>Semantic Release & Commit</b><br/>Signed Commit & GitHub Release"]
        NuGetPub["<b>NuGet Trusted Publishing</b><br/>Push LocalTelemetry.Core"]
        WinGetSub["<b>WinGet Submission</b><br/>master only (wingetcreate)"]
        Attestation["<b>SLSA Provenance</b><br/>Build Attestation Upload"]

        TriggerRelease --> BuildPkg
        BuildPkg --> SemRel
        SemRel --> NuGetPub
        NuGetPub --> WinGetSub
        WinGetSub --> Attestation
    end

    TrackCI ~~~ TrackQuality ~~~ TrackRelease

    class TriggerCI,TriggerQuality,TriggerRelease triggerNode
    class Commitlint,Vitest,CodeQL,Sonar,DocsDeploy,RepoAuto,SemRel,NuGetPub,WinGetSub,Attestation stepNode
    class DotNetBuild,DotNetTest,BuildPkg buildNode

    classDef triggerNode fill:#0b1329,stroke:#38bdf8,stroke-width:1.5px,color:#e0f2fe
    classDef stepNode fill:#18181b,stroke:#a1a1aa,stroke-width:1.5px,color:#f4f4f5
    classDef buildNode fill:#0369a1,stroke:#67e8f9,stroke-width:2px,color:#ffffff
```

---

## :workflow: Workflows & Pipelines Reference

### 1. Continuous Integration (`ci.yml`)
- **Triggers**: Pushes and pull requests targeting `master` and `develop` when source, test, build, or CI configuration files change.
- **Validation**: Enforces Conventional Commits using `commitlint`.
- **Frontend & Release Tests**: Runs Svelte 5 Vitest unit tests (`test-frontend`) and release changelog tests (`LocalTelemetry.Release.Tests`) in parallel.
- **Backend & Native Verification**: Compiles the native C++ `LocalTelemetry.OsdHook` DLL with CMake, builds the `.NET 11` solution in `Debug`, validates code formatting with `dotnet format --verify-no-changes`, and executes xUnit v3 (MTP) test suites for `Core`, `App`, and `Notifier`.
- **Coverage**: Collects Coverlet MTP Cobertura coverage metrics and uploads reports to Codecov.

### 2. Automated Release & Packaging (`release.yml`)
- **Triggers**: Pushes to `master` (stable release) and `develop` (beta release).
- **Versioning**: Calculates semantic versions automatically using conventional commit history.
- **Packaging**: Compiles single-file win-x64 binaries, builds `LocalTelemetry.OsdHook.dll` with CMake, packs `LocalTelemetry.Core` for NuGet, downloads PawnIO setup, and builds `LocalTelemetrySetup.exe` with Inno Setup 7.
- **Signing & Attestation**: Signs release binaries using Sigstore Cosign (keyless OIDC) and generates SLSA build provenance attestations.
- **Distribution**: Publishes GitHub Releases with ZIP archives, installers, and SHA-256 hashes, pushes `LocalTelemetry.Core` to NuGet via Trusted Publishing (`NuGet/login`) before WinGet submission, synchronizes Scoop and WinGet package manifests on stable releases, and merges `master` back into `develop` (`[skip ci]`, or opens a `chore(sync): merge master (<tag>) into develop` PR on conflict).

### 3. Documentation Site (`docs.yml`)
- **Triggers**: Pushes to `master` and `develop` affecting `docs/**` or `.github/workflows/docs.yml`, published releases, and `workflow_dispatch`.
- **Deployment**: Runs `bun install` and `bun run docs:build` to compile the VitePress static site and deploy it to GitHub Pages (release version snapshots are handled during `release.yml` via `build.ps1` / `build-versions.mjs`).

### 4. Static Application Security Testing (`codeql.yml`)
- **Triggers**: Pushes and pull requests targeting `master` and `develop`.
- **Analysis**: Initializes GitHub CodeQL for `csharp,cpp`, compiles the native C++ `LocalTelemetry.OsdHook` DLL and `.NET 11` solution, and scans both for semantic vulnerabilities, CWE compliance, and memory safety issues.
- **Reporting**: Uploads SARIF security scan results directly to GitHub Security Advisories.

### 5. Code Quality & Maintainability (`sonar.yml`)
- **Triggers**: Pushes to `master` and `pull_request` events (`opened`, `synchronize`, `reopened`) matching source, test, or workflow paths.
- **Inspection**: Analyzes C# and Svelte code with SonarCloud, evaluating test coverage, cognitive complexity, code duplication, and architectural code smells.
- **Quality Gate**: Enforces a strict Zero Suppressions policy and blocks pull requests that fail Quality Gate thresholds.

### 6. Supply-Chain Security Audit (`scorecard.yml`)
- **Triggers**: Branch protection events, scheduled weekly crons, and pushes to `master`.
- **Supply-Chain Verification**: Executes OpenSSF Scorecard to evaluate repository security hygiene, including 40-character commit SHA action pinning, branch protection rules, and dependency security policies.
- **Provenance**: Publishes signed results to the OpenSSF public REST API.

### 7. Branch Auto-Sync & Approval Merge (`sync.yml`)
- **Triggers**: Pushes to `master`/`develop`, pull request lifecycle events, pull request review approvals, and completed `CI` workflows.
- **Automation**: Normalizes Dependabot PR titles, rebases stale PR branches onto their base branch via `update-branch`, and enables squash auto-merge only after code owner approval (skipping `develop -> master` release PRs and `master -> develop` channel sync PRs).

### 8. GitHub Projects v2 Triage Automation (`project.yml`)
- **Triggers**: Issues and pull requests opened, closed, reopened, or converted.
- **Triage**: Automatically attaches incoming issues, bug reports, feature requests, and pull requests to the LocalTelemetry GitHub Projects v2 roadmap board.
- **Status Tracking**: Updates item status fields through active development, review, and resolution phases.

### 9. Issue Lifecycle Automation (`issues.yml`)
- **Triggers**: Pushes to `develop`, issue comments (`created`), and daily midnight `schedule` cron.
- **Automation**: Combines three jobs: `close-on-push` (closes issues referenced with closing keywords on `develop` as `completed`), `clear-feedback` (removes `Needs-Author-Feedback` when the author replies), and `close-stale` (marks and closes unanswered `Needs-Author-Feedback` issues as `not_planned` after 10 days stale + 4 days).

### 10. PR Labeler (`labeler.yml`)
- **Triggers**: `pull_request_target` (`opened`, `synchronize`, `reopened`).
- **Automation**: Applies labels automatically based on changed file paths configured in `.github/labeler.yml`.
