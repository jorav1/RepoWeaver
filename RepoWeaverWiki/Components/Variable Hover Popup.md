---
type: component
status: current
tags:
  - ui
  - popup
  - editor
aliases: []
---
# Variable Hover Popup

A lightweight, highly-optimized popup control used to display metadata for prompt variables during hover interactions in the Markdown editor.

## Purpose

To present variable context with minimal overhead: a single italic line showing what will fill the token — its default value if one is set, otherwise its description (`PromptVariableDefinitionModel.DisplayContent`).

## Responsibilities

* **Data Presentation**: Binds to `DisplayContent` on the hovered variable's definition model (default value first, description as fallback).
* **Lifetime**: Shown/hidden by [[Architecture/Markdown Hover Service]] — idempotent open-or-update while hovering a token; auto-dismissed after a 250 ms dwell timer when the pointer leaves.

## Visual Fidelity

Themed with app resources only: secondary background, silver border, tertiary text (no extra chrome).

## Implementation Details

The popup is implemented as a dedicated `UserControl` to ensure:

* **Decoupling**: One `UserControl` — no state machine of its own; visibility entirely owned by [[Architecture/Markdown Hover Service]].
* **Rendering cost**: one bound TextBlock; the hover service only swaps its DataContext.
* **Styling**: It utilizes standard application theme resources for its appearance, ensuring consistency with the rest of the UI.

## Related

* [[Components/MarkdownEditorView]]
* [[Architecture/Markdown Hover Service]]
* [[Features/Variable Hover Tooltips]]
