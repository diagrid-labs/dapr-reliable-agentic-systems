# Build reliable agentic systems with Dapr Workflow

This repository demonstrates how to build reliable agentic systems by combining Dapr Workflow orchestration with LLM-powered activities using the Dapr Conversation API.

## Overview

The demos showcase the patterns described in [Building Effective Agents](https://www.anthropic.com/engineering/building-effective-agents) by Anthropic, implemented using Dapr Workflow to orchestrate reliable multi-step processes and the Dapr Conversation API to interact with LLMs. OpenAI (`gpt-4.1-mini`) is used as the LLM provider for all demos.

## Benefits of Dapr Workflow and Conversation API

### Dapr Workflow

- **Deterministic control** over task execution with structured error handling and retries
- **Durable state management** that persists across failures and restarts
- **Built-in orchestration patterns** for complex multi-step processes
- **Reliable execution** with automatic recovery and compensation logic

### Dapr Conversation API

- **Flexibility and natural language understanding** through LLM integration
- **Provider-agnostic** interface supporting OpenAI, Azure OpenAI, Ollama, and more
- **Simplified LLM integration** with consistent API across different providers
- **Built-in caching** to optimize performance and reduce costs

### Combined Power

By combining deterministic workflows with the probabilistic nature of LLMs, you can build agentic systems that are both reliable and flexible, leveraging the best of both worlds.

## Agentic Patterns

| Pattern | Demo Project |
|---------|-------------|
| [Prompt Chaining](AnomalyAnalysis/README.md) | AnomalyAnalysis |
| [Routing](GalacticAnomalyClassifier/README.md) | GalacticAnomalyClassifier |
| [Parallelization](StarshipDiagnostics/README.md) | StarshipDiagnostics |
| [Orchestrator-Workers](SpaceColonyPlanner/README.md) | SpaceColonyPlanner |
| [Evaluator-Optimizer](AlienTranslator/README.md) | AlienTranslator |
| [Autonomous Agent](SpaceDebrisAgent/README.md) | SpaceDebrisAgent |

## Pattern Architectures

### Prompt Chaining - AnomalyAnalysis

```mermaid
graph TD
    Start([Workflow Start: SpatialAnomaly]) --> A1[ProcessSensorDataActivity]
    A1 --> Gate1{Data Valid?}
    Gate1 -->|No| Fail([Return Failed Result])
    Gate1 -->|Yes| A2[ClassifyAnomalyActivity]
    A2 --> A3[ScientificAnalysisActivity]
    A3 --> A4[RiskAssessmentActivity]
    A4 --> Gate2{Risk = CRITICAL?}
    Gate2 -->|Yes| Alert[AlertBridgeActivity]
    Gate2 -->|No| A5[GenerateRecommendationActivity]
    Alert --> A5
    A5 --> End([Return AnalysisResult])
    
    style Start fill:#e1f5ff
    style End fill:#d4edda
    style Fail fill:#f8d7da
    style Alert fill:#fff3cd
    style Gate1 fill:#fff3cd
    style Gate2 fill:#fff3cd
```

### Routing - GalacticAnomalyClassifier

```mermaid
graph TD
    Start([Workflow Start: SpaceAnomaly]) --> A1[ClassifyAnomalyActivity]
    A1 --> Router{Anomaly Type?}
    Router -->|Temporal Rift| A2[AnalyzeTemporalRiftActivity]
    Router -->|Dark Matter| A3[AnalyzeDarkMatterActivity]
    Router -->|Alien Artifact| A4[AnalyzeAlienArtifactActivity]
    Router -->|Stellar Phenomenon| A5[AnalyzeStellarPhenomenonActivity]
    Router -->|Dimensional Tear| A6[AnalyzeDimensionalTearActivity]
    A2 --> End([Return Analysis Result])
    A3 --> End
    A4 --> End
    A5 --> End
    A6 --> End
    
    style Start fill:#e1f5ff
    style End fill:#d4edda
    style Router fill:#fff3cd
    style A2 fill:#cfe2ff
    style A3 fill:#cfe2ff
    style A4 fill:#cfe2ff
    style A5 fill:#cfe2ff
    style A6 fill:#cfe2ff
```

### Parallelization - StarshipDiagnostics

```mermaid
graph TD
    Start([Workflow Start: Starship]) --> Parallel{Parallel Scans}
    Parallel -->|Parallel| S1[HullIntegrityScanActivity]
    Parallel -->|Parallel| S2[ReactorCoreScanActivity]
    Parallel -->|Parallel| S3[NavigationScanActivity]
    Parallel -->|Parallel| S4[LifeSupportScanActivity]
    Parallel -->|Parallel| S5[WeaponsScanActivity]
    S1 --> Gather[Gather Results]
    S2 --> Gather
    S3 --> Gather
    S4 --> Gather
    S5 --> Gather
    Gather --> Gate{Critical Findings?}
    Gate -->|Yes| Vote{Parallel Voting}
    Gate -->|No| Aggregate[AggregateResultsActivity]
    Vote -->|Parallel| V1[SafetyVoterActivity]
    Vote -->|Parallel| V2[SeverityVoterActivity]
    Vote -->|Parallel| V3[RecommendationVoterActivity]
    V1 --> GatherVotes[Gather Votes]
    V2 --> GatherVotes
    V3 --> GatherVotes
    GatherVotes --> Aggregate
    Aggregate --> End([Return DiagnosticReport])
    
    style Start fill:#e1f5ff
    style End fill:#d4edda
    style Parallel fill:#fff3cd
    style Gate fill:#fff3cd
    style Vote fill:#fff3cd
    style S1 fill:#cfe2ff
    style S2 fill:#cfe2ff
    style S3 fill:#cfe2ff
    style S4 fill:#cfe2ff
    style S5 fill:#cfe2ff
    style V1 fill:#ffd6cc
    style V2 fill:#ffd6cc
    style V3 fill:#ffd6cc
```

### Orchestrator-Workers - SpaceColonyPlanner

```mermaid
graph TD
    Start([Workflow Start: ColonyRequest]) --> A1[AnalyzePlanetActivity]
    A1 --> A2[DetermineStructuresActivity]
    A2 --> Router{Dynamic Structure Routing}
    Router -.->|HabitatDome| W1[PlanHabitatDomeActivity]
    Router -.->|PowerPlant| W2[PlanPowerPlantActivity]
    Router -.->|Agriculture| W3[PlanAgricultureActivity]
    Router -.->|MiningFacility| W4[PlanMiningFacilityActivity]
    Router -.->|ResearchLab| W5[PlanResearchLabActivity]
    Router -.->|DefenseSystem| W6[PlanDefenseSystemActivity]
    W1 --> Gather[Task.WhenAll - Gather Worker Results]
    W2 --> Gather
    W3 --> Gather
    W4 --> Gather
    W5 --> Gather
    W6 --> Gather
    Gather --> A3[SynthesizePlanActivity]
    A3 --> A4[OptimizeTimelineActivity]
    A4 --> End([Return ColonyMasterPlan])
    
    style Start fill:#e1f5ff
    style End fill:#d4edda
    style Router fill:#fff3cd
    style Gather fill:#fff3cd
    style W1 fill:#cfe2ff
    style W2 fill:#cfe2ff
    style W3 fill:#cfe2ff
    style W4 fill:#cfe2ff
    style W5 fill:#cfe2ff
    style W6 fill:#cfe2ff
```

### Evaluator-Optimizer - AlienTranslator

```mermaid
graph TD
    Start([Workflow Start: AlienText]) --> Check1{First Iteration?}
    Check1 -->|Yes| A1[TranslateActivity]
    Check1 -->|No| A3[RefineTranslationActivity]
    A1 --> A2[EvaluateTranslationActivity]
    A3 --> A2
    A2 --> Gate1{Quality ≥ 8.0 AND<br/>Meets Standards?}
    Gate1 -->|Yes| Success([Return Success Result])
    Gate1 -->|No| Gate2{Max Iterations<br/>Reached?}
    Gate2 -->|Yes| MaxReached([Return Best Effort Result])
    Gate2 -->|No| Restart[ContinueAsNew<br/>Restart Workflow]
    Restart -.-> Check1
    
    style Start fill:#e1f5ff
    style Success fill:#d4edda
    style MaxReached fill:#fff3cd
    style Gate1 fill:#fff3cd
    style Gate2 fill:#fff3cd
    style Restart fill:#e1f5ff
```

### Autonomous Agent - SpaceDebrisAgent

```mermaid
graph TD
    Start([Workflow Start: MissionParameters + AgentState]) --> A1[AgentReasoningActivity]
    A1 --> Router{Agent Decision?}
    Router -->|COMPLETE_MISSION| A2[GenerateReportActivity]
    A2 --> End([Return MissionResult])
    Router -->|SCAN_DEBRIS_FIELD| T1[ScanDebrisFieldActivity]
    Router -->|ANALYZE_DEBRIS| T2[AnalyzeDebrisActivity]
    Router -->|MOVE_TO_LOCATION| T3[MoveToLocationActivity]
    Router -->|CHECK_FUEL| T4[CheckFuelActivity]
    Router -->|CAPTURE_DEBRIS| T5[CaptureDebrisActivity]
    Router -->|REQUEST_HUMAN_APPROVAL| T6[RequestHumanApprovalActivity]
    T1 --> Update[UpdateAgentState]
    T2 --> Update
    T3 --> Update
    T4 --> Update
    T5 --> Update
    T6 --> Wait[WaitForExternalEvent: HumanApproval]
    Wait --> Update
    Update --> Check{Failure Conditions?}
    Check -->|Fuel Exhausted| Fail([Mission Aborted])
    Check -->|Max Steps| Fail
    Check -->|Continue| ContinueAsNew[ContinueAsNew: Next Step]
    ContinueAsNew --> A1
    
    style Start fill:#e1f5ff
    style End fill:#d4edda
    style Fail fill:#f8d7da
    style Router fill:#fff3cd
    style Check fill:#fff3cd
    style T1 fill:#cfe2ff
    style T2 fill:#cfe2ff
    style T3 fill:#cfe2ff
    style T4 fill:#cfe2ff
    style T5 fill:#cfe2ff
    style T6 fill:#e7d4ff
    style Wait fill:#e7d4ff
    style ContinueAsNew fill:#fff3cd
```

## Prerequisites

1. Install a container orchestration tool such as Docker Desktop or Podman.
2. Install [.NET 10 SDK](https://dotnet.microsoft.com/download) (the `global.json` pins 10.0.400 or a later 10.0 patch)
3. Install the [Aspire CLI](https://aspire.dev/get-started/install-cli/) 13.6.5 (see [Aspire CLI 13.6.5](#aspire-cli-1365)). The demos use Aspire 13.x packages, so don't install the 17.x CLI.
4. Install the [Dapr CLI](https://docs.dapr.io/getting-started/install-dapr-cli/) 1.19 and initialize Dapr runtime 1.19.2 (see [Dapr runtime 1.19.2](#dapr-runtime-1192))
5. Get an [OpenAI API key](https://platform.openai.com/api-keys) and set it as the `OPENAI_API_KEY` environment variable
6. Install the [Dapr Dev Dashboard](https://github.com/diagridio/dev-dashboard) (see the install commands in the demo READMEs). `aspire run` starts it automatically at http://localhost:9090/workflows

### Dapr runtime 1.19.2

If you have an older Dapr runtime initialized (for example 1.16 from an earlier demo), remove it first:

```shell
dapr uninstall
dapr init --runtime-version 1.19.2
dapr --version
```

`dapr --version` must show `Runtime version: 1.19.2`.

### Aspire CLI 13.6.5

Install exactly this version (macOS and Linux):

```shell
curl -fsSL https://aka.ms/aspire/get/install.sh | bash -s -- --version 13.6.5
```

On Windows (PowerShell):

```powershell
iex "& { $(irm https://aka.ms/aspire/get/install.ps1) } -Version 13.6.5"
```

Check it with `aspire --version`, which must show `13.6.5`. If you already have a newer Aspire CLI, run the command above again to replace it.

See the individual demo README files for specific instructions how to run the applications.

### Tests

Each demo has a `<Demo>.Tests` project with unit tests (no Dapr or LLM needed) and a `<Demo>.SmokeTests` project that starts the AppHost and needs Docker and Dapr. From the repo root:

```shell
dotnet test --project AnomalyAnalysis/AnomalyAnalysis.Tests
dotnet test --project AnomalyAnalysis/AnomalyAnalysis.SmokeTests
```

The smoke tests set `DEMO_CI=true`, which CI also sets. The AppHost then loads the Dapr components from `components-ci/`, where the conversation component is `conversation.echo` (it answers with the prompt, so no API key is needed). Don't set `DEMO_CI` when you present: the demos need the real OpenAI component. Stop `aspire run` before you start a smoke test, because both use the same fixed ports.

Every demo ships a Star Trek TNG (LCARS) styled web UI when started with `aspire run`. The Aspire dashboard always opens at https://localhost:15000, and each demo has its own UI port so a browser tab can stay open per demo:

| Demo | Web UI |
|------|--------|
| AlienTranslator | http://localhost:5501 |
| AnomalyAnalysis | http://localhost:5502 |
| GalacticAnomalyClassifier | http://localhost:5503 |
| SpaceColonyPlanner | http://localhost:5504 |
| SpaceDebrisAgent | http://localhost:5505 |
| StarshipDiagnostics | http://localhost:5506 |

The UIs show animated durability (a timeline of saved checkpoints that stays put while you stop the ApiService mid-run, so you can watch the run continue) and a per-demo animation driven by the real workflow state.

## Inspect the workflows with the Dapr Dev Dashboard

The [Dapr Dev Dashboard](https://github.com/diagridio/dev-dashboard) is a local dev tool that shows the Dapr apps running on your machine. It already runs when you start a demo with `aspire run`: each AppHost starts the `diagrid-dev-dashboard` executable on port 9090. Open it from the Aspire dashboard's resource list (`dapr-dev-dashboard`) or at http://localhost:9090/workflows to see the workflow instances, their status and execution history.

The executable must be installed on your machine first; see the [install commands](AlienTranslator/README.md#inspect-runs-with-the-dapr-dev-dashboard). If it is missing, only that resource fails to start and the demo keeps running.

If port 9090 is already used on your machine, free it before you run a demo, because every AppHost starts the dashboard on that port.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/diagridio/dev-dashboard/main/docs/images/workflow-overview-dark.png">
  <img alt="Dapr Dev Dashboard: workflow overview" src="https://raw.githubusercontent.com/diagridio/dev-dashboard/main/docs/images/workflow-overview-light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/diagridio/dev-dashboard/main/docs/images/workflow-detail-dark.png">
  <img alt="Dapr Dev Dashboard: workflow detail" src="https://raw.githubusercontent.com/diagridio/dev-dashboard/main/docs/images/workflow-detail-light.png">
</picture>

## Next Steps

- Join the [Dapr Discord](https://bit.ly/dapr-discord) to connect with the community.
- Explore the [Dapr Dev Dashboard](https://github.com/diagridio/dev-dashboard) for workflow observability.
- Run your workflows and AI Agents reliably with [Diagrid](https://www.diagrid.io/catalyst).
