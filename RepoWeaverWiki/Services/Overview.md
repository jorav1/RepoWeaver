---
type: architecture
status: current
tags:
  - architecture
aliases: []
---
# Services Architecture

RepoWeaver uses a service-oriented architecture where business logic is encapsulated within specialized services. These services are registered via Dependency Injection and are typically accessed through interfaces.

## Core Services

- [[Services/Project Service]] — Manages the lifecycle of a project, including creation, configuration, and persistence of project-specific settings.
- [[Services/Issue Service]] — Handles the aggregation and retrieval of issues from various external providers.
- [[Services/Prompt Service]] — Manages prompt templates and variable definitions used by AI agents.
- [[Services/Workflow Service]] — Orchestrates the execution of multi-agent workflows and their state transitions.
- [[Services/Prompt Variable Service]] — Manages per-project prompt variable definitions/values.
- [[Services/Git Workflow Service]] — Manages Git-related operations such as branch creation, commits, and merges.
- [[Services/Knowledge Base Service]] — Provides an interface to the Obsidian-based knowledge base (the project's "memory").

## Infrastructure & Utility Services

- [[Services/Repository Service]] — Interacts with the underlying repository structure.
- [[Components/Storage Service]] — OS file-dialog abstractions (open folder/file pickers) used by the views.
- [[Services/Error Service]] — Provides centralized error reporting and tracking.
- [[Services/Settings Service]] — Manages application-wide configuration settings.

## Workflow & Execution Services

- [[Services/Workflow Progress Service]] — Tracks the real-time progress of running workflows.
- [[Services/Workflow Logger]]
- [[Services/History Service]] — Retrieves past workflow runs/events for the history view.

## Specialized Services

- [[Architecture/AI Services Overview]] — Agent runtime + OpenAI-compatible vision captioning and issue-description enhancement (services live under `src/Services/Ai`).
- [[Architecture/Markdown Hover Service]] — Handles interactive Markdown hover and variable tooltips.
- [[Features/Doom Loop Protection]] — `DoomLoopDetector` + `DoomLoopRecoveryPromptBuilder` (`src/Services/DoomLoop/`): scores repetitive Pi-agent behavior per step execution and builds the same-session recovery prompt; wired into [[Services/Workflow Service]].
- [[Features/Agent Steering]] — `AgentControlService` (`src/Services/Agent/`): per-project registry routing steering messages to the live worker turn.
- [[Features/Pull Request Automation]] — `PullRequestService` (`src/Services/Git/`): opens/updates the batch-branch PR at session end via the Gitea API.
