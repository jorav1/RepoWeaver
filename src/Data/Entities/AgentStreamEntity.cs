using System;
using RepoWeaver.Data.Entities;

namespace RepoWeaver.Data.Entities;

/// <summary>
/// One prompt send into pi: the exact text sent on that invocation plus the outcome of it. A rework turn row carries only
/// its short message — session history holds prior turns, and frames hold full replay fidelity for this one.
/// </summary>
public class AgentStreamEntity
{
    public Guid Id { get; set; } = Guid.Empty;

    public Guid ProjectId { get; set; }

    public ProjectEntity Project { get; set; } = null!;

    /// <summary>The run this send happened inside (per-issue row).</summary>
    public Guid WorkflowRunId { get; set; }

    public WorkflowRunEntity WorkflowRun { get; set; } = null!;

    // Nullable + SetNull on delete: stream audit history must survive a step definition being removed or renamed.
    public Guid? StepDefinitionId { get; set; }

    public WorkflowStepDefinitionEntity? StepDefinition { get; set; }

    /// <summary>The prompt text sent to pi verbatim for this invocation (rework turns carry only that turn's message).</summary>
    public string PromptText { get; set; } = "";

    /// <summary>Model name as resolved for the send.</summary>
    public string ModelName { get; set; } = "";

    /// <summary>0-based rework round index within this step (0 = first round).</summary>
    public int AttemptNumber { get; set; }

    public bool Success { get; set; }

    // Stderr tail of the process when a failed send dies — otherwise it only lives inside an exception message. NULL for clean sends and turns that never got a result back.
    public string? StdErrTail { get; set; }
}
