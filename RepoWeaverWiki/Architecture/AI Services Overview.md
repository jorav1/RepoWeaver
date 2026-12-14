---
type: architecture
status: current
tags: [architecture, ai]
aliases: []
---

# AI Services Overview

RepoWeaver leverages various specialized services to interact with Large Language Models (LLMs) and manage the orchestration of agentic workflows. The system is designed to be provider-agnostic through abstractions, allowing support for multiple backends like OpenAI or local LLM runners.

## Core Components

### Agent Orchestration

The orchestrator manages the high-level lifecycle of a task, transitioning from planning to execution (coding) and finally review. It relies on several specialized services to move between these stages using structured prompt templates.

### Vision & Multimodal Capabilities

Through `IOpenAiVisionService`, RepoWeaver can process image files by encoding them as data URIs and sending them alongside prompts to vision-capable models on any OpenAI-compatible endpoint. This allows agents to "see" UI screenshots or diagrams provided in the project context. A local file-based cache (`{image}.description.md` sidecars, validated by last-write time) is used for descriptions of previously processed images to optimize performance. A sibling text-only client, `IOpenAiChatService`, enhances issue descriptions via `/v1/chat/completions` — see [[Features/Issue Description Enhancement]].

### Prompt Management

The system maintains a collection of prompt templates (`PromptTemplate`) that define how instructions are structured for the agent roles — Planner, Worker, Reviewer plus Documenter when project documentation is enabled. The templates carry run variables (issue/project values and earlier-step outputs) which can be resolved by the orchestration layer or registered per-project in settings.

## Execution Model: The Pi Process

As detailed in [[Architecture/Pi Integration]], RepoWeaver interacts with AI agents through a process-based model using the **Pi CLI** (one-shot short-lived processes per stage, plus an open persistent worker session across retry attempts). This keeps each run free of prior-run state and streams progress events back from stdout.

## Key Abstractions

* **Provider Agnostic Interface**: Most interactions are mediated through interfaces (e.g., `IPromptService`), allowing the underlying LLM implementation to change without affecting core orchestration logic.
* **Workflow Context**: A shared, stateful object that travels with an execution run, carrying all necessary metadata and artifacts between different agent stages.

## Related Pages

* [[Architecture/Overview]] — The complete system architecture overview.
* [[Architecture/Pi Integration]] — Details on the process-based orchestration model for AI agents.
* [[Domain/EntitiesAndModels#AI & Prompts]] — Data structures used by these services.
