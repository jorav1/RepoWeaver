---
type: component
status: current
tags: [error-handling]
aliases: []
---

# Error Service

## Purpose

Provides a centralized, singleton mechanism for reporting and reacting to application errors across different layers of the system without interrupting execution flow.

## Responsibilities

- Capture error messages and optional exception details from various services (e.g., `SettingsService`, `IssueConfiguration`).
- Notify interested UI components or background workers through a globally accessible event.
- Decouple error reporting from the immediate response handling, allowing for non-intrusive monitoring of runtime exceptions.

## Dependencies

None (Uses a singleton pattern via `ErrorService.Instance`)

## Public Interfaces

### IErrorService

The contract for reporting errors throughout the application.

- **ReportError(string message, Exception? exception)**: Notifies subscribers that an error has occurred. The `exception` parameter is optional and provides detailed stack traces if available.
- **`ErrorOccurred`**: The event raised whenever a new error is reported via `ReportError` (signature: `Action<string, Exception?>`).

## Related

[[Architecture/Overview]] — General system architecture overview.
