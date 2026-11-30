using System;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

public class WorkflowLogger : IWorkflowLogger
{
    public void Log(
        WorkflowContext context,
        WorkflowStage stage,
        string title,
        WorkflowEventType type,
        bool success = true,
        string? message = null,
        object? payload = null
    )
    {
        context.RecordHistory(stage, title, type, success, message, payload);
    }
}
