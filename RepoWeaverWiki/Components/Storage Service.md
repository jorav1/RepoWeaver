---
type: component
status: current
tags:
  - component
  - infrastructure
aliases: []
---

# Storage Service

## Purpose

Provides a platform-agnostic way to interact with the host operating system's file system and storage providers. This abstraction allows the application to use native system dialogs for folder and file selection without being tightly coupled to Avalonia's UI implementation details.

## Responsibilities

* **Folder Selection**: Opening native system folder pickers.
* **File Selection**: Opening native system file pickers.
* **Abstraction**: Decoupling ViewModels from the `Window` or `TopLevel` instances required for storage operations.

## Dependencies

* Avalonia desktop lifetime (`IClassicDesktopStyleApplicationLifetime`) — the pickers are driven off `MainWindow.StorageProvider`; no database or configuration involved.

## Public Interfaces

* `IStorageService`: The primary interface used by ViewModels to request user interaction for file/folder selection.

## Implementation Details

The current implementation uses Avalonia's `StorageProvider` via the `ApplicationLifetime` to access the main window's storage capabilities.

### Methods

* `OpenFolderAsync()`: Returns the path of the selected directory.
* `OpenFileAsync()`: Returns the path of the selected file.

## Related

* [[Architecture/IssueService]] — Attachment pickers in the issues view feed its local context processing.
* Callers today: create-new-project dialog (repo folder), issue context attachments (`IssueContextDialogViewModel`), and project settings (repository path).
