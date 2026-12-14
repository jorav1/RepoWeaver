---
type: ui
status: current
tags: [ui, avalonia]
aliases: []
---

# UI Architecture & Layout

RepoWeaver uses the **Avalonia UI** framework to provide a responsive, desktop-native experience. The application follows an MVVM (Model-View-ViewModel) pattern where all interaction logic is decoupled from the presentation layer via reactive bindings and commands.

## Navigation Structure

The primary navigation layout consists of three main regions:

### 1. Sidebar / Project Context

* **Project Selector**: Allows users to switch between different project contexts, which reloads the global state (Repository paths, AI connections).
* **Navigation Menu**: Provides access to high-level modules: Issues / Tickets, Workflow, Prompts, Settings, History, and Knowledge Base.

### 2. Main Content Area

The central region dynamically swaps views based on the selected navigation item:

* **Issues View**: A searchable list of tickets fed by the configured issue source — Gitea is implemented today; GitHub/GitLab/Jira/Azure DevOps are stubs. Supports filtering by state/label.
* **Prompts View**: Management interface for the DB-backed prompt templates and workflow step definitions — edit step prompts, reorder steps, and manage per-project prompt variables. (Prompt collections/packs were removed; everything is database-backed now.)
* **Workflow View**: per-project workflow and step management — create workflows/steps, reorder steps, set conditions and run gates, and open a step's prompt template in the editor (`WorkflowSetupViewModel` on top of `IPromptService`).
* **Knowledge Base View**: browse the project's markdown vault (folders + files) via `IKnowledgeBaseService`.
* **Settings Views**: Context-specific configuration panels:
  * **Project Settings**: Repository paths, Git branch prefixes, and local folder mappings.
  * **Issue Config**: Mapping logic for external sources and filter expressions.
### 3. History View

A post-hoc audit browser over persisted workflow runs — it loads recorded data via `IHistoryService` for the active project rather than streaming live updates (live monitoring is the [[Components/Workflow Execution UI]] window). The layout is a master-detail split:

* **Run index** (left): one card per run with status icon, issue title, remote issue ref, branch, start time and duration.
* **Run summary** (top right): full facts for the selected run — status, issue ref, branch, started/finished/duration, final commit SHA and the run summary text.
* **Step timeline** (bottom right): every recorded `WorkflowEvent` in chronological order as an expandable row — stage badge, title, offset from run start (`+MM:SS`). Expanding a step reveals its event type, absolute timestamp, description and output (the JSON payload unwrapped to raw text).

Empty states are plain `[ObservableProperty]` bools on `HistoryViewModel` (e.g. `ShowNoRunsHint`) — the app has no value-converter infrastructure, so visibility is driven by booleans rather than converters.

## ViewModels & Interaction Patterns

### Reactive Coordination

All Views are bound to corresponding **ViewModels** which utilize `ViewModelBase` as a foundation:

* **Command Pattern**: User interactions (e.g., "Save Settings", "Run Workflow") are handled via `RelayCommand`, ensuring thread safety and clear separation of concerns.
* **Reactive Updates**: ViewModels subscribe to events from the underlying Services (like `CurrentProjectChanged`) to automatically refresh UI state without manual polling.

### Key Interaction Flows

1. **Issue Lifecycle**: User selects an issue $\rightarrow$ ViewModel triggers a workflow via `IWorkflowService` $\rightarrow$ Progress is streamed back into the [[Components/Workflow Execution UI]] window; completed runs are auditable in the History View.
2. **Prompt Management**: User edits a prompt template or step definition $\rightarrow$ ViewModel validates input $\rightarrow$ `IPromptService` persists changes to SQLite; UI updates instantly upon success.

## Design Principles

* **Passive Views**: XAML files contain only layout logic; all state-dependent behavior is pushed into the ViewModels.
* **Context Awareness**: All settings views are context-aware, automatically loading data based on the currently active `ProjectModel`.
* **Streaming Feedback**: The UI prioritizes "live" feedback for long-running AI tasks to prevent perceived latency during agent execution.

## Related Pages
* [[Architecture/Overview]] — High level structure of these models within the system.
* [[Domain/EntitiesAndModels#Issue Management]] — Detailed view of issue data structures.
* [[Architecture/ProjectSessionService]] — The service that manages project context for all views.
