using System;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IWorkflowLogger
{
    void Log(
        WorkflowContext context,
        WorkflowStage stage,
        string title,
        WorkflowEventType type,
        bool success = true,
        string? message = null,
        object? payload = null
    );
}
