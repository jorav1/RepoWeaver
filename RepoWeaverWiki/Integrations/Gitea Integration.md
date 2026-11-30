---
type: integration
status: current
tags:
  - integration
  - gitea
aliases: []
---

# Gitea Integration

## Overview

The Gitea integration synchronizes issues, comments, and attachments from a Gitea instance into the RepoWeaver local knowledge base, and — with **Auto Pull Request** enabled — creates the session's pull request on the same instance (see [[Features/Pull Request Automation]]).

## Workflow

1. **Fetch Issues**: Retrieves issue data via the Gitea API.
2. **Enrich Context**: If `EnableDocumentation` is active for the current project, the service automatically processes attachments.
3. **Download Attachments**:
    * Issue-level assets are downloaded to `{ProjectFolder}/{DocumentationFolder}/issues/{issue title}/context/`.
    * Comment-level assets go under `.../issues/{issue title}/comments/context/`.
4. **Local Linking**: Creates `IssueContextModel` entries that link the local file path to the issue context, allowing the UI and AI agents to reference actual files on disk.

## Key Components

* **IssueService**: Orchestrates the fetching and synchronization process.
* **GiteaIssueResponse / GiteaCommentResponse**: Data models representing the API response structure.

## Pull Request Creation

With **Auto Pull Request** enabled in the project's repository settings, a finished workflow run pushes its shared batch branch and opens a pull request listing every completed issue (`Closes #N` lines auto-close them on merge). An existing open PR for that branch is updated instead of duplicated. See [[Features/Pull Request Automation]].

## Documentation Enrichment

When documentation is enabled, the integration transforms remote attachments into local knowledge assets. This ensures that any file referenced in a Gitea issue or comment is available locally for AI agents to read and process during the documentation phase.

## Related

* [[Architecture/IssueService]]
* [[Features/Issue Context Enrichment]]
