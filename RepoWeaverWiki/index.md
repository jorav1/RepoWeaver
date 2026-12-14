---
type: overview
status: current
tags:
  - overview
aliases: []
---
# RepoWeaver Wiki

The current state of the project, documented by its developers and used for onboarding new contributors. Each section below describes a subsystem or operational procedure in detail — click any page to learn more about that area.

## Overview & Concepts

- [[Project Overview]] — what RepoWeaver does and how it works at high level.

## Features

- [[Features/Variable Hover Tooltips]]
- [[Features/Issue Context Enrichment]]
- [[Features/Issue Description Enhancement]] — LLM-rewritten issue descriptions with a human review gate, before agents see them.
- [[Features/Agent Steering]] — inject a message into the live worker turn mid-run, routed per project.
- [[Features/Doom Loop Protection]] — detects a Pi agent stuck in a repetitive loop and recovers it in the same session.
- [[Features/Secret Protection]] — encrypts stored credentials at rest with machine-bound keys, plus an optional master-password layer.
- [[Features/Pull Request Automation]] — delivers a completed run as one pull request per session, partial on failure, idempotent across retries.
## Services

- [[Services/Overview]]
- [[Services/Project Service]]
- [[Services/Issue Service]]
- [[Services/Prompt Service]]
- [[Services/Workflow Service]]
- [[Services/Git Workflow Service]]
- [[Services/Knowledge Base Service]]
- [[Services/History Service]]
- [[Services/Prompt Variable Service]]
- [[Services/Repository Service]] — LibGit2Sharp abstraction: branches, commits, merges, remotes, push.
- [[Services/Error Service]] — centralized error reporting.
- [[Services/Settings Service]] — application-wide configuration (incl. doom-loop settings).
- [[Services/Workflow Logger]] — per-step execution logging.
- [[Services/Workflow Progress Service]] — real-time progress events for running workflows.

## Architecture

- [[Architecture/Overview]] — system architecture at a glance.
- [[Architecture/Components Index]] — directory of subsystem pages.
- [[Architecture/Pi Integration]] — process-based AI agent execution model.
- [[Architecture/Workflow Session]] — per-window run state machine.
- [[Architecture/ProjectSessionService]] — active project state and context.
- [[Architecture/AI Services Overview]] — vision, chat, and prompt services.
- [[Architecture/Knowledge Base]] — the project's markdown "memory".
- [[Architecture/Markdown Hover Service]] — IDE-like variable tooltips.
- [[Architecture/Documentation Agent]] — the documenter pass.

## Database & Domain

- [[Database/DbContext]] — EF Core model, indexes, and delete behaviour.
- [[Database/Agent Stream Storage]] — raw pi JSONL frame persistence.
- [[Domain/EntitiesAndModels]] — entities and models reference.
- [[Domain/PromptFileModel]] — legacy prompt-file shape (orphaned).

## UI & Styling

- [[UI/Architecture]] — layout, navigation, and interaction patterns.
- [[UI/Themes]] — visual identity, color palette, and component styling rules.

## Components & Patterns

- [[Components/Workflow Execution UI]] — the run hub window.
- [[Components/MarkdownEditorView]] — editor with hover tooltips.
- [[Components/Markdown Syntax Highlighting]]
- [[Components/Variable Hover Popup]]
- [[Components/Storage Service]] — OS file-dialog abstractions.
- [[Patterns/MVVM in Avalonia UI]] — binding conventions and model rules.

## Integrations

- [[Integrations/Gitea Integration]] — the implemented issue/PR provider.
## Operational Guides & Decisions

- Documentation Rules (`documentation-rules.md`, vault root) — how this wiki is maintained by Claude Code agents.

---
*This documentation was generated and will be updated automatically as the codebase evolves.*
