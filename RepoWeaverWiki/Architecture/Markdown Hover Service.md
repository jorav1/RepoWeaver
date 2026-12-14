---
type: architecture
status: current
tags:
  - architecture
  - hover
  - markdown
aliases: []
---
# Markdown Hover Service

A specialized service designed to provide IDE-like hover tooltips for prompt variables within the `MarkdownEditor`.

## Purpose

To enhance the user experience in the Markdown editor by providing contextual information about variables (name, description, and current value) without requiring the user to leave the editor or open a separate dialog.

## Responsibilities

* **Mouse Tracking**: Monitors mouse movement within the `TextEditor` to identify when a cursor is hovering over a variable token.
* **Offset Detection**: Converts visual mouse coordinates into document offsets to find the specific character position.
* **Variable Lookup**: Resolves a pointer offset to a precomputed variable span, then resolves its name against the live dictionary of `PromptVariableDefinitionModel` entries.
* **Popup Lifecycle**: Manages the creation, positioning, display, and automatic dismissal of the hover popup.

## Dependencies

* `AvaloniaEdit`: Used for document offset calculation and event handling.
* `PromptVariableDefinitionModel`: The domain model providing the metadata to display.
* `MarkdownEditorView`: The view that hosts the service.

## Implementation Details

The service implements a highly optimized lookup mechanism:

1. **Precomputed spans**: The highlighter tokenizer computes `{{...}}`-delimited variable spans over the whole document on content changes into a lock-guarded `VariableSpanCache` — hovering does no regex scanning.
2. **Range lookup**: Pointer offsets resolve to a span via ordered range check (`FindByOffset`); name → tooltip metadata is a dictionary read.
3. **Throttled Display**: A `DispatcherTimer` implements a 250ms "dwell time" before showing the popup, preventing flickering during fast mouse movements.

## Related

* [[Components/MarkdownEditorView]]
* [[Components/Variable Hover Popup]]
* [[Features/Variable Hover Tooltips]]
