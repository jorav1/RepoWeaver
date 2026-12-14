---
type: pattern
status: current
tags: [architecture]
aliases: []
---

# MVVM in Avalonia UI

RepoWeaver follows a strict **MVVM** pattern for its frontend architecture, ensuring a clean separation between presentation and logic.

## Model

Models represent the data of the system. Many are no longer plain POCOs: those bound directly in the UI derive from `CommunityToolkit.Mvvm`'s `ObservableObject` with `[ObservableProperty]` (e.g., `ProjectModel`, `RepositorySettingsModel`, `IssueModel`) so bindings update automatically; pure DTO models like `WorkflowContext`, `AgentProgressEventModel` and `GitBranchModel` stay inert.

Models bound directly in the UI may also expose *derived display properties* — formatted strings and status colors computed from raw data (e.g. `WorkflowRunModel.StatusColor`, `WorkflowEventModel.PayloadText`). The app deliberately has **no value-converter infrastructure**: formatting happens once on the model/helper side, and visibility/empty states are plain `[ObservableProperty]` bools on ViewModels rather than converter-driven bindings.

## View

Views are declarative UI components defined in Avalonia XAML. They are responsible for:

* Defining the layout and visual structure of the application.
* Binding to properties exposed by ViewModels.
* Handling basic user interactions (clicks, keypresses) by delegating them to the ViewModel.

## ViewModel

ViewModels act as the "glue" between the Models and the Views. They are responsible for:

* **State Management**: Holding the reactive state of the UI (e.g., current selected issue, progress status).
* **Command Execution**: Handling user actions by calling appropriate domain services.
* **Data Transformation**: Converting raw data from models into a format suitable for display in the views.

## Benefits

1. **Testability**: ViewModels can be unit-tested independently of the UI.
2. **Maintainability**: Changes to the visual layout do not require changes to the underlying business logic.
3. **Reusability**: Components and services can be reused across different parts of the application or even in different projects.

## Related Pages

* [[Architecture/Overview]] — General architectural philosophy.
* [[Architecture/ProjectSessionService]] — Details on session management.
