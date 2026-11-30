---
type: architecture
status: current
tags: [architecture]
aliases: []
---

# Components Index

A directory of each subsystem's documentation. Each entry links to the full component page, which details purpose, responsibilities and dependencies for that part of RepoWeaver. Use these as a starting point when exploring how any given feature is implemented.

* [[Architecture/Git Service]] — git operations (branching, committing, merging)
* [[Architecture/IssueService]] — issue source configuration and Gitea-based issue fetching over HTTP (other providers in `IssueProvider` are unimplemented stubs)
* [[Services/Prompt Service]] — DB-backed prompt templates + workflow step definitions (agent runtime text is filled by the workflow service, not stored here)
* [[Architecture/ProjectSessionService]] — active project state; owns current repo path and session context
* [[Architecture/Markdown Hover Service]] — IDE-like hover tooltips for variables in the editor
* [[Architecture/Pi Integration]] — process-based execution model for AI agents
