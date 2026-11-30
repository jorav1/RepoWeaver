---
type: component
status: current
tags: [architecture]
aliases: []
---

# Documentation Agent

The **Documentation Agent** is a specialized AI agent responsible for maintaining the project's institutional memory within the Knowledge Base (Obsidian-styled wiki).

## Role & Responsibility

Unlike other agents that focus on implementation, the Documentation Agent focuses on **reflection and synthesis**. Its goal is to ensure that every successful code change is reflected in the documentation.

### Key Tasks

* **Update Architecture Docs**: Modify descriptions of components or workflows when changes occur.
* **Record Decisions**: Document new architectural decisions made during a workflow run.
* **Link Management**: Create and maintain Obsidian wiki links (`[[...]]`) to ensure a connected knowledge graph.
* **Lesson Capture**: Summarize implementation lessons learned during the coding phase for future reference.

## Integration in Workflow

It runs as an enabled workflow step after reviewer approval, gated by the project's `EnableDocumentation` flag; its doc changes are committed before merge so main receives them too.

Its prompt carries run variables: issue title/body, worker output (implementation summary), reviewer output (review result), base + implementation commit SHAs and the wiki folder path — plus a working directory on the project repo, so it can inspect source.

## Constraints

* **No Implementation**: The agent is strictly forbidden from modifying source code or performing Git operations.
* **Wiki Only**: Its prompt forbids modifying any file outside `{{WikiFolder}}`; committing its doc changes is done by the workflow itself, not the agent.
* **Accuracy over Novelty**: It prioritizes updating existing documents accurately over creating new ones unless necessary.

## Related Pages

* [[Architecture/Knowledge Base]] — Details on the wiki structure and purpose.
* [[Architecture/Overview]] — General architectural philosophy.
