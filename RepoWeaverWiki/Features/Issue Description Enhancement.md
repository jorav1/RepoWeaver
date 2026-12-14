---
type: feature
status: current
tags:
  - feature
  - ai
aliases: []
---

# Issue Description Enhancement

LLM-assisted rewriting of an issue's description before agents ever see it — with a human review gate. Nothing is posted back to the remote tracker; the enhanced text stays local.

## Flow

1. User triggers **Enhance Description** on an issue in the Issues view.
2. `IssuesViewModel.EnhanceDescriptionAsync` resolves the endpoint triple: the project's dedicated `IssueEnhancementEndpoint` / `IssueEnhancementModelName` / `IssueEnhancementAuthToken` when configured, otherwise it falls back to the vision connection (`LlmEndPoint` / `VisionModelName` / `LlmAuthToken`) so existing projects keep working.
3. A modal `IssueEnhancementDialog` (94% of the main window, centered) opens with an `IssueEnhancementDialogViewModel`: original and enhanced text areas, an `IsEnhancing` busy state and a `StatusText` line.
4. The enhancement call goes through `IOpenAiChatService.EnhanceIssueDescriptionAsync(endpoint, modelName, authToken, description, ct)` — a text-only client for OpenAI-compatible `/v1/chat/completions`. It throws when endpoint or model is not configured.
5. **Use this** saves: the dialog's `onSave` callback sets `issue.Description` and persists via `IIssueService.SaveIssueAsync`; the issues list refetches only when a save actually landed. **Cancel** (or a failed call) closes without changes.

## Configuration

The enhancement triple lives on `ProjectEntity` / `ProjectModel` alongside the default LLM config. The auth token is one of the six encrypted-at-rest columns covered by [[Features/Secret Protection]].

## Related

* [[Architecture/AI Services Overview]] — the AI service family this belongs to.
* [[Services/Issue Service]] — issues (and their descriptions) originate and persist there.
* [[UI/Architecture]] — where the Enhance action lives in the Issues view.