using System;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IWorkflowProgressService
{
    // Plain workflow-level report: one message line, nothing typed to carry.
    void Report(
        WorkflowContext context,
        string message,
        WorkflowStage stage,
        WorkflowEventType eventType
    );

    /// <summary>Reports a fully built event (typed Pi activity rides through); per-run fields backfill from the context.</summary>
    void Report(WorkflowContext context, AgentProgressEventModel progressEvent);
}
