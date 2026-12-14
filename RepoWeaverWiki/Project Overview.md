---
type: overview
status: current
tags:
  - overview
aliases: []
---
# Project Overview

RepoWeaver is an open-source autonomous software development orchestrator designed to coordinate multiple AI agents to plan, implement, review, and document software development tasks while keeping the human developer firmly in control.

Unlike traditional AI coding assistants that operate directly within an IDE, RepoWeaver acts as an orchestration layer. It manages workflows, repositories, issue trackers, project knowledge, and AI agents, transforming software development into a structured, repeatable, and transparent process.

## Vision & Philosophy

RepoWeaver's primary goal is to enable individuals and small teams to build software with the effectiveness of much larger engineering organizations by automating the "everything around writing code" aspects of development.

### Core Principles

* **Human in Control**: AI assists, but humans decide. Every workflow can be inspected, paused, modified, or rejected.
* **Offline First**: Whenever practical, RepoWeaver prefers local tools (local LLMs, Git, knowledge bases) to ensure privacy and reliability.
* **Provider Agnostic**: No hard-coded AI vendor — model choices (default, vision, and issue-enhancement) and endpoints are per-project configuration consumed by the agent runtime.
* **Agent Agnostic**: RepoWeaver talks to coding backends through DI abstractions (`IAgentRuntime` → the `pi` agent CLI), so other runtimes can be swapped in.
* **Transparent**: Every critical action—from prompts to Git operations—is recorded and visible, ensuring nothing happens invisibly.

## Core Architecture

RepoWeaver is built using a clean, service-oriented architecture designed for maintainability and AI navigability.

* **Avalonia UI**: Provides the user interface. ViewModels handle presentation logic, keeping business rules out of the UI layer.
* **Application Services**: The heart of the system. Services like `ProjectService`, `IssueService`, and `WorkflowService` own all business logic and are injected via Dependency Injection (DI).
* **Mappings Layer**: Uses explicit extension methods (`ToModel`/`ToEntity`) for converting between persistence entities and UI models, ensuring type safety and avoiding reflection-heavy mapping libraries.
* **Persistence**: Powered by **Entity Framework Core** over **SQLite**, storing project configurations, issue sources/filters, workflow definitions & runs, prompt templates/variables and per-project LLM settings.

## The Orchestration Workflow

RepoWeaver manages a sequential pipeline for handling issues, ensuring each stage is documented and verifiable:

1. **Issue Fetching**: Pulls tickets from the configured source — Gitea is implemented today; GitHub/Jira/GitLab/Azure DevOps are stubbed. When `EnableDocumentation` is on, attachments are downloaded into local context folders.
2. **Branch Creation**: Opens a feature branch (`{BranchPrefix}/{sanitized issue title}`, default prefix `ai/`) in the LibGit2Sharp-managed repository — or, in pull-request mode, commits onto the session's shared batch branch.
3. **Planning**: A Planner agent run produces an implementation plan that feeds the following stages.
4. **Worker / Reviewer Loop**: The worker implements and commits ("Implementation of issue '…'"); a reviewer gate rejects failed rounds (`REJECTED`) up to the project's retry cap, then re-runs. Worker turns are watched for [[Features/Doom Loop Protection]] — a stuck loop is aborted and recovered in the same Pi session before the retry cap is ever consulted.
5. **Optional Documentation Step**: Gated by both `EnableDocumentation` *and* that workflow step being enabled — doc updates are committed before merge.
6. **Merge & History**: Merges back to the configured default branch (or delivers via batch-branch PR in pull-request mode); every stage is logged as a `WorkflowEvent` under the run for replay/audit.
7. **Worker-less / conditional steps**: A workflow with no Worker runs all enabled steps one-shot in `Order` (no retry composite); per-step condition gates on an upstream step's non-empty output — bare variable name, e.g. `ArchitectOutput`, plus optional case-sensitive substring check for branching (`RequiredString`) — and `ContinueOnFailure` applies to those one-shot passes, while a worker-bearing pipeline's composite stays fatal by design.

## Key Subsystems

* **Issue Management**: Source configuration, multi-provider filtering by key=value expressions (`state=`, `label=`, …) and local issue tracking.
* **Prompt Management**: DB-backed prompt templates per agent role (+ variables), editable so AI behavior can be tuned without code changes.
* **Git Integration**: Manages branches, commits, and working tree states using `LibGit2Sharp`, ensuring every change is traceable to a specific issue.
* **Knowledge Base Integration**: A markdown vault under the project's documentation folder — a scan of the vault root plus one subdirectory level keeps a browsable "project memory".

## Technology Stack

* **Language/Runtime**: C# / .NET
* **UI Framework**: Avalonia UI
* **Database**: SQLite with Entity Framework Core
* **Coding Backend**: The `pi` agent CLI — launched per run as a JSON-RPC over stdio session (`PiProcessService`).
* **Knowledge Management**: Obsidian Vault (Markdown-based)
