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

## UI & Styling

- [[UI/Themes]] — visual identity, color palette, and component styling rules.

## Operational Guides & Decisions

- Documentation Rules (`documentation-rules.md`, vault root) — how this wiki is maintained by Claude Code agents.

---
*This documentation was generated and will be updated automatically as the codebase evolves.*
