---
type: component
status: current
tags:
  - ui
  - editor
  - syntax-highlighting
aliases: []
---
# Markdown Syntax Highlighting

A lightweight, high-performance, custom Markdown syntax highlighting system for the `MarkdownEditorView`.

## Purpose

To provide immediate visual feedback for Markdown syntax within the editor while maintaining maximum responsiveness. Unlike standard implementations that rely on heavy external engines (like TextMate or Monaco), this system is purpose-built for the RepoWeaver prompt editing workflow.

## Responsibilities

* **Visual Feedback**: Applies color to Markdown syntax elements (headings, lists, code, etc.) in real-time.
* **Performance Optimization**: Ensures smooth scrolling and typing on large files by avoiding allocations of `Regex` objects or `Brushes` during the line-coloring cycle.
* **Nesting Support**: Handles complex syntax nesting (e.g., bold inside inline code) using a prioritized coloring strategy.

## Architecture

The system is designed with a decoupled, cache-heavy architecture:

### Core Components

* **`MarkdownHighlighter`**: One sealed instance per editor (owned by the view's code-behind). `Attach(editor, spanCache)` wires up coloring plus variable-span updates for hover; `Attach(editor)` is a colorize-only mode for views without variables (e.g. Knowledge Base docs), so markdown there is still fully colorized.
* **`MarkdownColorizer`**: The engine of the system. It implements `DocumentColorizingTransformer` and contains the logic for determining which syntax rules apply to a given line.
* **`MarkdownTheme`**: A resource cache that retrieves and stores `IBrush` objects from the application's `Colors.axaml`, preventing expensive resource lookups during rendering.
* **`RegexCache`**: Stores pre-compiled `Regex` objects for all syntax patterns to avoid recompilation overhead.
* **`PromptKeywords`**: Provides an optimized `HashSet<string>` for rapid identification of prompt-specific section headers.

## Implementation Details

### Coloring Strategy: Reverse-Order Application

To support syntax nesting without the overhead of a complex Abstract Syntax Tree (AST) parser, the colorizer uses a **Reverse-Order Priority** strategy:

1. **Identification**: For a given line, all matching syntax patterns are identified.
2. **Prioritization**: Matches are sorted by their priority (from lowest to highest).
3. **Application**: Styles are applied to the line from the lowest priority pattern (e.g., Horizontal Rules) up to the highest priority pattern (e.g., Headings).

This ensures that higher-priority styles (like a heading color) correctly overwrite or encapsulate lower-priority styles (like a list bullet color) applied earlier in the process.

### Performance Constraints

To ensure zero-latency input, the `ColorizeLine` method adheres to strict performance rules:

* **Zero Allocation**: No `new` keywords for `Regex` or `Brush` objects inside the main coloring loop.
* **Minimal Complexity**: The complexity of `ColorizeLine` is bounded by the number of syntax patterns and the length of the line, ensuring $O(n)$ performance.

## Related

* [[Components/MarkdownEditorView]] — The UI component hosting the highlighter.
* [[UI/Themes]] — The source of the color palette.
