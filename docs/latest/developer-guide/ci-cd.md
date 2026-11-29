# :rocket: CI/CD Pipelines & GitHub Workflows

LocalTelemetry uses **GitHub Actions** for continuous integration, code quality analysis, documentation deployment, and automated release packaging.

All workflows pin actions to immutable 40-character commit SHAs in compliance with OpenSSF Scorecard supply-chain standards.

## :settings: Workflows Breakdown

All workflow definitions are located in `.github/workflows/`:

```cmd
.github/workflows/
├── ci.yml          # CI build, format check, and automated test pipeline
├── release.yml     # Automated semantic release, Inno Setup, and SLSA provenance
├── docs.yml        # VitePress documentation build and GitHub Pages deployment
├── sync.yml        # Pull request branch auto-sync and Dependabot rebase
├── project.yml     # GitHub Projects v2 automated issue triage
├── codeql.yml      # CodeQL static security analysis
├── scorecard.yml   # OpenSSF Scorecard supply-chain audit
└── sonar.yml       # SonarCloud code quality analysis
```

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'fontSize': '13px'}, 'flowchart': {'nodeSpacing': 24, 'rankSpacing': 30, 'padding': 14, 'subGraphTitleMargin': {'top': 12, 'bottom': 18}, 'curve': 'linear'}}}%%
flowchart LR
    %% COLUMN 1: CONTINUOUS INTEGRATION
    subgraph TrackCI["1. Continuous Integration (ci.yml)"]
        direction TB
        TriggerCI["<b>Push / Pull Request</b><br/>master & develop"]
        Commitlint["<b>1. Commitlint</b><br/>Conventional Commits"]
        Vitest["<b>2. Bun Vitest</b><br/>Svelte 5 Runes Tests"]
        ReleaseTest["<b>3. Release Tests</b><br/>Changelog & Release Suite"]
        DotNetBuild["<b>4. .NET 11 Build</b><br/>Compile & Format Check"]
        DotNetTest["<b>5. xUnit Tests</b><br/>Core • App • Notifier"]
        Coverage["<b>6. Code Coverage</b><br/>Codecov & SonarCloud"]

        TriggerCI --> Commitlint
        Commitlint --> Vitest
        Vitest --> ReleaseTest
        ReleaseTest --> DotNetBuild
        DotNetBuild --> DotNetTest
        DotNetTest --> Coverage
    end

    %% COLUMN 2: CODE QUALITY & SECURITY
    subgraph TrackQuality["2. Security & Quality Analysis"]
        direction TB
        TriggerQuality["<b>Push, PR & Schedules</b><br/>Master commits & cron"]
        CodeQL["<b>CodeQL Analysis</b><br/>Vulnerability Scanner"]
        Sonar["<b>SonarCloud Gate</b><br/>Maintainability & Coverage"]
        Scorecard["<b>OpenSSF Scorecard</b><br/>Supply-Chain Security"]
        SyncPR["<b>PR Auto-Sync</b><br/>Branch Rebase Engine"]
        Triage["<b>Projects v2 Triage</b><br/>Issue & PR Sorting"]

        TriggerQuality --> CodeQL
        CodeQL --> Sonar
        Sonar --> Scorecard
        Scorecard --> SyncPR
        SyncPR --> Triage
    end

    %% COLUMN 3: AUTOMATED RELEASE PIPELINE
    subgraph TrackRelease["3. Automated Release <br> (release.yml)"]
        direction TB
        TriggerRelease["<b>Push to Branch</b><br/>master & develop"]
        SemRel["<b>Semantic Release</b><br/>Calculate Next Version"]
        BuildPkg["<b>Build & Inno Setup</b><br/>Win-x64 & Installer"]
        CosignSign["<b>Cosign Signing</b><br/>Keyless OIDC Bundles"]
        SignedCommit["<b>Signed Release Commit</b><br/>Release Bot via REST API"]
        GHRelease["<b>GitHub Release</b><br/>Publish ZIP & SHA-256"]
        Scoop["<b>Scoop & WinGet</b><br/>Manifest Synchronization"]
        Attestation["<b>SLSA Provenance</b><br/>Build Attestation Upload"]

        TriggerRelease --> SemRel
        SemRel --> BuildPkg
        BuildPkg --> CosignSign
        CosignSign --> SignedCommit
        SignedCommit --> GHRelease
        GHRelease --> Scoop
        Scoop --> Attestation
    end

    TrackCI ~~~ TrackQuality ~~~ TrackRelease

    class TriggerCI,TriggerQuality,TriggerRelease triggerNode
    class Commitlint,Vitest,CodeQL,Sonar,Scorecard,SyncPR,Triage,SemRel,CosignSign,SignedCommit,Scoop,Attestation stepNode
    class DotNetBuild,DotNetTest,BuildPkg,GHRelease buildNode
    class Coverage dataNode

    classDef triggerNode fill:#0b1329,stroke:#38bdf8,stroke-width:1.5px,color:#e0f2fe
    classDef stepNode fill:#18181b,stroke:#a1a1aa,stroke-width:1.5px,color:#f4f4f5
    classDef buildNode fill:#0369a1,stroke:#67e8f9,stroke-width:2px,color:#ffffff
    classDef dataNode fill:#18181b,stroke:#eab308,stroke-width:1.5px,color:#fef08a
```

---

## :workflow: Workflows & Pipelines Reference

### 1. Continuous Integration (`ci.yml`)
- **Triggers**: Pushes and pull requests targeting `master` and `develop`.
- **Validation**: Enforces Conventional Commits using `commitlint`.
- **Frontend Verification**: Executes Svelte 5 Vitest unit tests with coverage reporting via Bun.
- **Backend Verification**: Compiles `.NET 11` solution in `Debug`, validates code formatting with `dotnet format --verify-no-changes`, and executes xUnit v3 (MTP) test suites for `Core`, `App`, and `Notifier`.
- **Coverage**: Collects Coverlet MTP Cobertura coverage metrics and uploads reports to Codecov.

### 2. Automated Release & Packaging (`release.yml`)
- **Triggers**: Pushes to `master` (stable release) and `develop` (beta release).
- **Versioning**: Calculates semantic versions automatically using conventional commit history.
- **Packaging**: Compiles single-file win-x64 binaries, downloads PawnIO setup, and builds `LocalTelemetrySetup.exe` with Inno Setup 7.
- **Signing & Attestation**: Signs release binaries using Sigstore Cosign (keyless OIDC) and generates SLSA build provenance attestations.
- **Distribution**: Publishes GitHub Releases with ZIP archives, installers, and SHA-256 hashes. Synchronizes Scoop and WinGet package manifests on stable releases.

### 3. Documentation Site (`docs.yml`)
- **Triggers**: Pushes to `master` and pull requests affecting `docs/**`.
- **Versioning**: Snapshots releases and generates multi-version navigation with `build-versions.mjs`.
- **Deployment**: Compiles the VitePress static documentation bundle and deploys to GitHub Pages.

### 4. Static Application Security Testing (`codeql.yml`)
- **Triggers**: Pushes and pull requests targeting `master` and `develop`.
- **Analysis**: Initializes GitHub CodeQL for C# and scans the backend telemetry engine for semantic vulnerabilities, CWE compliance, and memory safety issues.
- **Reporting**: Uploads SARIF security scan results directly to GitHub Security Advisories.

### 5. Code Quality & Maintainability (`sonar.yml`)
- **Triggers**: Pushes to `master` and opened/synchronized pull requests.
- **Inspection**: Analyzes C# and Svelte code with SonarCloud, evaluating test coverage, cognitive complexity, code duplication, and architectural code smells.
- **Quality Gate**: Enforces a strict Zero Suppressions policy and blocks pull requests that fail Quality Gate thresholds.

### 6. Supply-Chain Security Audit (`scorecard.yml`)
- **Triggers**: Branch protection events, scheduled weekly crons, and pushes to `master`.
- **Supply-Chain Verification**: Executes OpenSSF Scorecard to evaluate repository security hygiene, including 40-character commit SHA action pinning, branch protection rules, and dependency security policies.
- **Provenance**: Publishes signed results to the OpenSSF public REST API.

### 7. Branch Auto-Sync & Dependabot Rebase (`sync.yml`)
- **Triggers**: Pushes to `master`/`develop`, pull request lifecycle events, and completed upstream CI workflows.
- **Automation**: Synchronizes open pull request branches against latest base branch commits using fast-forward merges or automated rebase operations.
- **Dependabot**: Automatically rebases Dependabot dependency upgrade PRs when conflicts occur.

### 8. GitHub Projects v2 Triage Automation (`project.yml`)
- **Triggers**: Issues and pull requests opened, closed, reopened, or converted.
- **Triage**: Automatically attaches incoming issues, bug reports, feature requests, and pull requests to the LocalTelemetry GitHub Projects v2 roadmap board.
- **Status Tracking**: Updates item status fields through active development, review, and resolution phases.
