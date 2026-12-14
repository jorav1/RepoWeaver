---
type: ui
status: current
tags:
  - ui
  - theme
aliases: []
---

# UI Themes

The RepoWeaver UI uses a custom theme system built on top of Avalonia's styling engine. The theme is designed to be high-contrast, professional, and consistent across all components.

## Core Colors

The primary color palette is derived from Gold, Silver, and deep background tones:

* **Gold**: Primary action color (Buttons, Highlights).
* **Silver**: Secondary accents, borders, and inactive states.
* **Backgrounds**: A tiered system of dark grays/blacks for primary, secondary, and tertiary surfaces.

## Brushes

The theme provides a set of standard brushes used across the application:

| Brush | Usage |
| ------- | ------- |
| `GoldBrush` | Primary buttons and active highlights. |
| `GoldBrightBrush` | Button hover state (primary + secondary border). |
| `SilverBrush` | Borders, dividers, and inactive text. |
| `BackgroundBrush` | Main window background. |
| `BackgroundSecondaryBrush` | Cards, panels, and list backgrounds. |
| `BackgroundTertiaryBrush` | Input fields, secondary panels, and modal content. |
| `TextBrush` | Primary text color (White). |
| `TextSecondaryBrush` | Secondary text, placeholders, and labels. |
| `SuccessBrush` | Success indicators. |
| `WarningBrush` | Warnings and "Modified" status. |
| `ErrorBrush` | Error states and "Danger" buttons. |
| `BorderBrush` | Default control border color from the palette. |
| `OverlayBrush` | Dimmed overlay backdrop (e.g. behind the Markdown editor's hover surface). |

## Component Styles

### Buttons

* **Standard**: Gold background with black text.
* **Secondary**: Tertiary background with gold border.
* **Danger**: Error brush background with white text.
* **NavButton**: Transparent background, silver text, highlights to gold on hover.

### Cards & Panels

* **Card/Panel**: Secondary background with a 1px GoldDark border and 8px corner radius.

### Inputs

* **TextBox**: Tertiary background with silver borders.

## Implementation Details

Themes are managed in `src/Themes`:

* `Colors.axaml`: Defines the raw hex values for the palette.
* `Brushes.axaml`: Maps colors to SolidColorBrushes.
* `Styles.axaml`: Contains the global Avalonia styles (Window, TextBlock, Button, etc.).
* `Theme.axaml`: The entry point for the theme resources.

## Related

* [[Patterns/MVVM in Avalonia UI]]
* [[Components/MarkdownEditorView]]
* [[Components/Workflow Execution UI]]
