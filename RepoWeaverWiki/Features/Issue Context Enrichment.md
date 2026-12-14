---
type: feature
status: current
tags:
  - feature
  - documentation
  - ai-readiness
aliases: []
---

# Issue Context Enrichment

## Overview

Issue Context Enrichment is a feature that automatically turns remote issue/comment attachments — implemented today only for the **Gitea** source (`IIssueService`; other providers are stubs) — into local files. This process ensures that AI agents have direct access to the files referenced in discussions and issues.

## Purpose

To bridge the gap between remote issue metadata and local documentation. By downloading attachments and creating local file references, we enable:

* **AI-Ready Context**: Agents can read the actual content of an attachment mentioned in a comment.
* **Traceability**: Every local file is linked back to its original source (issue/comment).
* **Offline Availability**: Documentation remains complete even without an active connection to the issue tracker.

## Workflow

1. **Detection**: During issue synchronization, the system checks if `EnableDocumentation` is enabled for the project.
2. **Asset Identification**: The service scans `GiteaIssueResponse` and `GiteaCommentResponse` for assets.
3. **Parallel Download**: Attachments are downloaded in parallel to optimize performance.
4. **Local Storage**: Files are organized into a structured directory:

* Issue assets → `{ProjectFolder}/{DocumentationFolder}/issues/{issue title}/context/`
* Comment assets → same tree under `.../issues/{issue title}/comments/context/`

  Each attachment also gets a sibling `.md` sidecar (its text caption — from the comment body, or an AI vision description for issue attachments) that is what agents actually read.
1. **Context Creation**: An `IssueContextModel` is created for each file, containing:
    * **Title**: The filename.
    * **Reference**: The local filesystem path.
    * **Description**: (For comments) The text of the comment containing the attachment.

## Implementation Details

* **File I/O**: Plain BCL (`FileStream`/`Directory.CreateDirectory`) — this path does *not* go through `IStorageService`. Vision sidecars come from the OpenAI-compatible vision service (`IOpenAiVisionService`).
* **Concurrency**: Utilizes `Task.WhenAll` and `ConcurrentBag` to perform high-speed parallel downloads.
* **Data Model**: Leverages `IssueContextType.Document` to distinguish these assets from other context types like comments or URLs.

## Related

* [[Integrations/Gitea Integration]]
* [[Services/Issue Service]]
