---
type: architecture
status: current
tags: [architecture]
aliases: []
---

# Components Index

A directory of each subsystem's documentation. Each entry links to the full component page, which details purpose, responsibilities and dependencies for that part of RepoWeaver. Use these as a starting point when exploring how any given feature is implemented.

* [[Architecture/Git Service]] — git operations (branching, committing, merging, remotes, push)
* [[Services/Issue Service]] — issue source configuration and Gitea-based issue fetching over HTTP (other providers in `IssueProvider` are unimplemented stubs)
* [[Services/Prompt Service]] — DB-backed prompt templates + workflow step definitions (agent runtime text is filled by the workflow service, not stored here)
* [[Architecture/ProjectSessionService]] — active project state; owns current repo path and session context
* [[Architecture/Markdown Hover Service]] — IDE-like hover tooltips for variables in the editor
* [[Architecture/Pi Integration]] — process-based execution model for AI agents
* [[Architecture/Workflow Session]] — per-window run state machine (start/cancel/retry, terminal states)
* [[Architecture/AI Services Overview]] — vision captioning, issue-description enhancement, prompt management
* [[Architecture/Knowledge Base]] — the project's markdown vault ("project memory")
* [[Architecture/Documentation Agent]] — the documenter pass and its commit
* [[Database/DbContext]] — EF Core model: entities, indexes, delete behaviour
* [[Database/Agent Stream Storage]] — raw pi JSONL frame persistence design
* [[Domain/EntitiesAndModels]] — entity/model reference
* [[Features/Agent Steering]] — mid-run message injection into the live worker turn
* [[Features/Issue Description Enhancement]] — LLM-rewritten issue descriptions with review gate
* [[Features/Pull Request Automation]] — batch-branch PR delivery per session
* [[Integrations/Gitea Integration]] — the implemented issue/PR provider
