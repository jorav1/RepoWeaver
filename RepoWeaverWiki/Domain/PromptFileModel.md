---
type: domain
status: current
tags: [domain, models]
aliases: []
---

# PromptFileModel

`Models/PromptFileModel.cs` — represents a single prompt **file as read from disk**: one file per agent role.

## Properties (verified in source)

- `Name`: The name of the prompt (e.g., "Planner").
- `Type`: A `PromptType` value identifying the intended role (`Planner`, `Worker`, `Reviewer`, `Documentation`).
- `FullPrompt`: The full rendered text for that file — one combined block, not separate system/user sections.
- `Path`: Where the file lives on disk.
- `DiscoveredVariables`: Variables found in its body (e.g., `{{IssueTitle}}`).

## Status: orphaned at runtime

No production code references this model today. The live execution path builds prompts from **DB-backed** prompt templates seeded with embedded full-prompt strings (`Helpers/FullPrompts`), and the `SwitchPromptPackAsync` / filesystem-pack APIs are empty no-ops on `ProjectSessionService`. Kept as a display/edit representation of prompt files, should disk-based packs ever be re-introduced.

## Related

- [[Domain/EntitiesAndModels]] — The current DB-backed model/entity picture.
- [[Services/Prompt Service]] — Where live prompts actually come from (EF Core `PromptTemplates`).
