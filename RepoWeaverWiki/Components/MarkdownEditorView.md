---
type: component
status: current
tags:
  - ui
  - editor
  - avaloniaedit
aliases: []
---
# MarkdownEditorView

A reusable, IDE-like markdown editing component used throughout the application for high-fidelity text manipulation.

## Purpose

Provides a rich text editing experience specifically optimized for Markdown content, allowing users to edit project documentation, prompt templates, and knowledge base articles directly within the RepoWeaver interface.

## Responsibilities

* **Syntax Highlighting**: Provides high-performance, custom visual feedback for Markdown syntax using a lightweight `AvaloniaEdit` implementation (see [[Components/Markdown Syntax Highlighting]]).
* **Text Manipulation**: Line numbers are enabled natively by `AvaloniaEdit`; native editor undo/redo is available.
* **State Synchronization**: Maintains a reactive link between the visual editor state and the underlying `MarkdownEditorViewModel`.
* **Visual Feedback**: A status bar shows the file name, a static "Markdown / UTF-8" label and an "unsaved changes" (Modified) indicator.

## Dependencies

* `AvaloniaEdit`: The core text editing engine.
* `MarkdownEditorViewModel`: The specialized ViewModel managing the editor's state and file I/O operations.

## Implementation Details

The component uses a decoupled architecture to ensure it can be reused in different contexts (e.g., Prompt Management, Knowledge Base editing).

It implements a manual synchronization pattern for the `Text` property because `AvaloniaEdit.TextEditor` does not support standard two-way data binding on its text content. Instead, it listens to `TextChanged` events to push changes to the ViewModel and provides methods for the ViewModel to push updates back to the editor.

The code-behind also wires up the companion services: a syntax highlighter that owns variable spans (see [[Architecture/Markdown Hover Service]]) and the hover popup itself. A collapsible variables side pane lists the active prompt's `{{...}}` tokens.

## Related

* [[Architecture/Markdown Hover Service]]
* [[Components/Variable Hover Popup]]
