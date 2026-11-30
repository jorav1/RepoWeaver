using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;

namespace RepoWeaver.Data;

public enum RepositoryProvider
{
    Unknown = 0,

    GitHub = 1,

    Gitea = 2,

    Bitbucket = 3,

    AzureDevOps = 4,

    GitLab = 5,
}

public enum IssueProvider
{
    Unknown = 0,

    GitHub = 1,

    Gitea = 2,

    Jira = 3,

    AzureDevOps = 4,

    GitLab = 5,
}

public enum AiProvider
{
    Unknown = 0,

    OpenAiCompatible = 1,

    AnthropicCompatible = 2,
}

public enum PromptType
{
    Planner = 1,

    Worker = 2,

    Reviewer = 3,

    Documentation = 4,
}

public enum AgentType
{
    Planner = 1,

    Worker = 2,

    Reviewer = 3,
    Documentation = 4,

    Testing = 5,

    Security = 6,

    Refactoring = 7,
}

public enum WorkflowStatus
{
    Pending = 1,

    Running = 2,

    Completed = 3,

    Failed = 4,

    Cancelled = 5,
}

public enum WorkflowEventType
{
    Started,

    PlannerStarted,
    PlannerFinished,

    WorkerStarted,
    WorkerFinished,

    ReviewerStarted,
    ReviewerFinished,

    BranchStarted,
    BranchFinished,

    SnapshotStarted,
    SnapshotFinished,

    BuildStarted,
    BuildFinished,

    CommitStarted,
    CommitFinished,

    MergeStarted,
    MergeFinished,

    DocumentationStarted,
    DocumentationFinished,

    Log,

    Error,

    Finished,

    WorkflowFinished,

    WorkflowFailed,

    InputSent,

    OutputReceived,
}

public enum WorkflowStage
{
    None = 0,

    CreatingBranch = 1,

    CreatingSnapshot = 2,

    Planning = 3,

    Coding = 4,

    Reviewing = 5,

    Building = 6,

    Committing = 7,

    Merging = 8,

    Completed = 9,

    Failed = 10,

    Documentation = 11,
}

// What a progress event is carrying on the wire; Text covers every pre-typed / workflow-level report.
public enum AgentActivity
{
    Text = 0,   // assistant text — streamed delta or plain log line.

    Thinking,  // one reasoning-content chunk.

    ToolStarted,   // a tool begins executing (ToolName set).

    ToolUpdate,    // accumulated output the running tool has produced so far.

    ToolCompleted,   // tool done — Success marks ok/err.

    UsageReported,   // token counts for one completed response batch (InputTokens/OutputTokens set) — no content delta rides with it.

    Steer,   // user steering text delivered into the live turn (Message carries the text).

    CompactionStarted,   // pi began folding session context (Message carries the reason).

    CompactionEnded,   // compaction settled — Message carries the outcome (finished/aborted/failed + tokens).

    PromptSent,        // a prompt actually written to pi's stdin (Message carries that text).

    Error,            // session-level failure at its moment (rejection / process exit) — diagnostic on Message.
    Abort,            // current pi operation aborted in-place — same session kept alive for a follow-up prompt.
}

public enum AgentProgressType
{
    Starting,

    Thinking,

    ReadingFiles,

    EditingFiles,

    CallingTool,

    RunningCommand,

    Building,

    Testing,

    Reviewing,

    Streaming,

    Finished,

    Error,
}

public enum IssueContextType
{
    Comment = 1,

    Image = 2,

    Document = 3,

    KnowledgeDocument = 4,

    Folder = 5,

    Url = 6,

    SourceFile = 7,
}
