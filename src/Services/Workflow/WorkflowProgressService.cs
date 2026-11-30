using System;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

public class WorkflowProgressService : IWorkflowProgressService
{
    private readonly IWorkflowLogger _logger;

    public WorkflowProgressService(IWorkflowLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    // Plain workflow-level report: one message line, nothing typed to carry.
    public void Report(
        WorkflowContext context,
        string message,
        WorkflowStage stage,
        WorkflowEventType eventType
    ) =>
        Report(context, new AgentProgressEventModel { Message = message, Stage = stage, EventType = eventType, Success = true });

    // Session events arrive partly built (typed Pi activity included); backfill the per-run fields a caller can't know.
    public void Report(WorkflowContext context, AgentProgressEventModel progressEvent)
    {
        if (string.IsNullOrEmpty(progressEvent.CurrentBranch))
            progressEvent.CurrentBranch = context.Branch;

        if (string.IsNullOrEmpty(progressEvent.HistoryTitle))
            progressEvent.HistoryTitle = progressEvent.Message;

        // One UsageReported event per completed send: fold its counts into this run's totals so the persisted WorkflowRunEntity rows match what the window displayed.
        if (progressEvent.Activity == AgentActivity.UsageReported)
        {
            context.InputTokens += progressEvent.InputTokens ?? 0;
            context.OutputTokens += progressEvent.OutputTokens ?? 0;
        }


        // Session RPC frames feed only the live stream tab: keep them out of history so Logs list and database stay a workflow-level audit trail.
        if (!progressEvent.IsSessionFrame)
            _logger.Log(context, progressEvent.Stage, progressEvent.Message, progressEvent.EventType, progressEvent.Success);

        context.Reporter?.Report(progressEvent);   // per-session delivery — the sole progress path (global messenger channel deleted in Phase D)
    }
}
