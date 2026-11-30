using System;
using RepoWeaver.Data;

namespace RepoWeaver.Data.Entities;

public sealed class WorkflowEventEntity
{
    public Guid Id { get; set; }

    public Guid WorkflowRunId { get; set; }

    public WorkflowRunEntity WorkflowRun { get; set; } = null!;

    public int Sequence { get; set; }

    public WorkflowEventType Type { get; set; }

    public WorkflowStage Stage { get; set; }

    public AgentType Agent { get; set; }

    public DateTime Timestamp { get; set; }

    public bool Success { get; set; }

    public string Title { get; set; } = "";

    public string Message { get; set; } = "";

    public string Description { get; set; } = "";

    public string PayloadJson { get; set; } = "";
}
