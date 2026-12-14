---
type: component
status: current
tags:
  - component
  - service
aliases: []
---
# Knowledge Base Service

The `KnowledgeBaseService` manages the project's "Project Memory"—an Obsidian-style Markdown vault used to document architecture, decisions, and technical knowledge. It serves as a bridge between the codebase and the developer's high-level understanding.

## Responsibilities

- **Vault Management**: Creates and maintains the folder structure for the knowledge base (e.g., Architecture, Decisions, Features, etc.).
- **Content Synchronization**: Provides methods to refresh the view of the knowledge base, scanning the filesystem to discover new notes and files.
- **Knowledge Structuring**: Manages the creation and deletion of folders and Markdown files within the vault.
- **Template Management**: Initializes the knowledge base with standard templates and structure (`Index.md`, `Project.md`, `Documentation Rules.md`) to ensure consistency.
- **External Integration**: Provides the ability to open the knowledge base folder directly in the user's operating system.

## Key Methods

- `CreateAsync(ProjectModel project)`: Initializes a new knowledge base for a project, creating the directory structure and default templates.
- `RefreshAsync(KnowledgeBaseModel model)`: Scans the vault's filesystem to build a model of all existing folders and Markdown files.
- `GetAsync(ProjectModel project)`: Retrieves the current state of the knowledge base for a project.
- `CreateFolderAsync(...)`: Adds a new folder to the vault.
- `CreateMarkdownAsync(...)`: Creates a new Markdown file within a specified folder.
- `OpenVaultAsync(KnowledgeBaseModel model)`: Opens the vault directory in the system's default file explorer/Markdown editor.
- Plus: `ExistsAsync`, `CreateFolder/DeleteFolder` & `CreateMarkdown/DeleteMarkdown` pairs, and `RegenerateTemplatesAsync(model, project)` — rewrites `Index.md`/`Project.md`; `GetVaultPath(project)` resolves root as `{ProjectFolder}/{DocumentationFolder}`.

## Dependencies

- `ProjectModel`: For determining the location of the project folder.

## Related

- [[Services/Project Service]]
- [[Services/Prompt Service]]
