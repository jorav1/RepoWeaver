---
type: architecture
status: current
tags: [architecture]
aliases: []
---

# Architecture Overview

RepoWeaver is designed as a **distributed orchestration system** for autonomous software development. It separates the high-level business logic (workflow management, project context, issue tracking) from the low-level execution environment (AI agent runtime).

## High-Level Structure

The architecture follows a clear separation of concerns between two primary environments:

### 1. The Orchestrator (.NET Application)

This is the "brain" of RepoWeaver. It manages everything related to human interaction, project state, and long-running workflows.

* **Context Management**: Tracks active projects, repository settings, and user sessions via `ProjectSessionService`.
* **Workflow Engine**: Orchestrates complex multi-agent handoffs using an **Artifact-driven Workflow**. Agent stages come from per-project step definitions persisted in EF Core, executed as an ordered walk over the enabled steps — the default set is Planner → Worker → Reviewer → Documenter; worker-less workflows run every enabled step one-shot instead. Each issue run follows a git lifecycle around those steps: feature branch, worker/reviewer loop with an implementation commit between attempts (retry cap enforced), optional documenter pass and its own documentation commit, then merge back to the configured default branch (or batch-branch PR delivery in pull-request mode).
* **Domain Services**: Handles specific domain logic such as fetching issues (`IssueService`), managing prompts (`PromptService`), and performing Git operations (`RepositoryService`).

### 2. The Execution Engine (Pi CLI / Node.js AgentWorker)

This is the "muscle" of RepoWeaver. It provides a lightweight, disposable environment to host AI agent runtimes.

* **Process Runner**: One-shot stages (planner, reviewer, documenter) spawn an independent short-lived `pi` process per run via `PiProcessService`; the worker loop instead reuses one open persistent session across retry attempts of the same issue (`IPersistentAgentRuntime`). A new session always means a fresh context.
* **Model Selection**: Runs are launched with the project's `DefaultModelName` as `--model`; persistent sessions add `--mode rpc`. (Endpoint/token config lives on the project for direct-HTTP features such as vision captioning.)
* **Protocol Handling**: Exposes a message-based protocol over `stdin`/`stdout`, allowing for streaming progress events back to the orchestrator.
* **Execution Isolation**: Ensures that each AI request is independent, stateless, and isolated from other concurrent tasks or global state.

## Key Architectural Patterns

### Artifact-driven Workflow & Pipeline

RepoWeaver uses an artifact-driven approach where agents do not share a persistent conversation history. Instead:

1. Each agent receives only the structured inputs (artifacts) relevant to its role from the `WorkflowContext`.
2. The agent produces a structured result, which is then saved back into the context for the next stage.
3. This ensures that errors or hallucinations in one stage do not contaminate subsequent stages.

### Event-Driven Progress Streaming

To support long-running AI tasks, RepoWeaver uses an event-driven approach for progress reporting. Instead of blocking until completion, agents stream `AgentProgressEventModel` objects back through the worker, allowing the UI to provide real-time feedback (e.g., "Planning...", "Coding...").

### Knowledge Base & Documentation Agent

RepoWeaver maintains a project-specific **Knowledge Base** (an Obsidian-styled wiki).

* The **Documentation Agent** is responsible for maintaining this knowledge base, ensuring it accurately reflects the current implementation after successful code changes.
* This acts as the institutional memory of the project, allowing agents to consult existing patterns and architectural decisions without relying on a shared conversation history.

### MVVM in Avalonia UI

The frontend follows a strict **Model-View-ViewModel (MVVM)** pattern:

* **Views**: Purely declarative presentation logic using Avalonia XAML.
* **ViewModels**: Coordinate service calls and manage the reactive state of the UI. They do not contain business logic; they delegate to domain services.
* **Models**: POCOs representing data entities (e.g., `ProjectModel`, `IssueModel`).

### Service-Oriented Abstraction Layer

Every major subsystem is accessed via an interface (`I...Service`). This ensures:

1. **Testability**: Services can be easily mocked for unit and integration testing.
2. **Replaceability**: The system can swap backends (e.g., switching from a Pi-based coder to another engine) without modifying the orchestration logic.

## Dependencies & Integrations

* **Data Layer**: Uses EF Core with SQLite for persistent storage of projects, settings, and history.
* **Git Integration**: Leverages `libgit2sharp` via a dedicated abstraction layer to perform branch management and merges.
* **AI Providers**: Agent runs go through `pi` with per-project model config; image captioning hits an OpenAI-compatible endpoint directly via `IOpenAiVisionService`, and issue-description enhancement via `IOpenAiChatService`.

## Related Pages

* [[Services/Workflow Service]] — Orchestrates the full issue lifecycle and agent handoffs.
* [[Architecture/Pi Integration]] — Details on the process-based runner and isolation model.
* [[Architecture/Knowledge Base]] — Documentation of the Obsidian-styled wiki and institutional memory.
* [[Architecture/Git Service]] — Handles branch creation, checkout, commit, merge via a clean abstraction over libgit2sharp.
* [[Patterns/MVVM in Avalonia UI]] — Details on frontend architecture.
