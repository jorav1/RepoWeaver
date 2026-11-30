---
type: architecture
status: current
tags: [architecture]
aliases: []
---

# Knowledge Base

The **Knowledge Base** serves as the institutional memory for RepoWeaver projects. It is an Obsidian-styled wiki that allows both human developers and AI agents to share, discover, and maintain project-specific knowledge.

## Philosophy

Unlike a shared conversation history (which can be noisy or inconsistent), the Knowledge Base provides:

* **Persistence**: Information remains available across different workflow runs.
* **Structure**: Organized by folders (Architecture, Components, Workflows, etc.) to facilitate easy navigation.
* **Interconnectivity**: Uses Obsidian-style wiki links (`[[...]]`) to connect related concepts, documents, and decisions.

## Role in the Workflow

The **Documentation Agent** is responsible for maintaining this knowledge base. After a successful workflow run:

1. It identifies which parts of the project were modified.
2. It updates existing documentation or creates new pages as needed.
3. It ensures that architectural decisions, implementation lessons, and status updates are recorded accurately.

## Key Components

* **Vault Path**: A directory inside each project's repo, configured per project at creation (`ProjectModel.DocumentationFolder`, resolved as `ProjectFolder + DocumentationFolder`).
* **Templates**: Standardized formats for project overviews, documentation rules, and other core documents.
* **KnowledgeBaseService**: The backend service that handles vault initialization, folder management, and file synchronization.

## Related Pages

* [[Architecture/Overview]] — General architectural philosophy.
* [[Architecture/Documentation Agent]] — Details on the agent responsible for wiki maintenance.
* [[Services/Workflow Service]] — Where the Documenter step sits in the issue run.
