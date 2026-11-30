---
type: feature
status: current
tags:
  - editor
  - user-experience
aliases: []
---
# Variable Hover Tooltips

Provides IDE-style hover tooltips for prompt variables — the `{{variable}}` form (the highlighter's compiled regex matches double braces only) — within the Markdown editor, so a user can quickly inspect a variable's description/value without leaving the editing context.

## Overview

Provides a rich, non-intrusive way to understand context-sensitive variables within the editor, similar to modern IDEs (VS Code, Rider).

## Workflow

1. **Detection**: As the user moves the mouse, the `MarkdownHoverService` calculates the document offset at the cursor's position.
2. **Lookup**: If the offset falls within a `{{VARIABLE_NAME}}` token, the service performs a quick $O(1)$ lookup in the variable dictionary.
3. **Display**: After a 250ms dwell time (to prevent flickering during rapid movement), a lightweight `VariableHoverPopup` is shown near the mouse cursor.
4. **Dismissal**: The popup is automatically hidden when the user:
    - Moves the mouse off the variable.
    - Scrolls the editor.
    - Changes focus away from the editor.
    - Presses the `ESC` key.

## Components

- **[[Architecture/Markdown Hover Service]]**: The engine responsible for mouse tracking, offset detection, and popup lifecycle.
- **[[Components/Variable Hover Popup]]**: A lightweight `UserControl` designed for high-performance rendering of variable metadata.
- **Data model** (`PromptVariableDefinitionModel`, see [[Domain/EntitiesAndModels]]): name/description (+ optional per-project value) for each variable; the popup renders one computed `DisplayContent`.

## Technical Implementation

- **Performance Optimization**: Spans are computed once per text change (the highlighter's compiled double-brace regex) into a cached span list; hover lookup is an offset probe (`FindByOffset`) against that cache — no live scanning, so mouse movement stays cheap.
- **Decoupled Architecture**: The implementation follows a "Service-View" pattern where the `ViewModel` remains completely unaware of the hover rendering, keeping the business logic clean and testable.
- **Extensibility**: The service is architected to allow future hover providers (e.g., for Markdown links, code fence language names, or JSON schemas) to be plugged into the same event-driven lifecycle.

## Related

- [[Components/MarkdownEditorView]]
- [[Services/Prompt Variable Service]] — where the variable definitions/values behind tooltips are managed.
