using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;

public class WorkflowContext
{
    public ProjectModel Project { get; set; } = null!;
    public IssueModel Issue { get; set; } = null!;
    public IAgentRuntime AgentRuntime { get; set; } = null!;
    public IRepositoryService GitService { get; set; } = null!;

    public string Branch { get; set; } = string.Empty;

    /// <summary>Set in pull-request mode: every issue of the session commits onto this one shared branch instead of a per-issue feature branch.</summary>
    public string? BatchBranch { get; set; }

    public string OriginalSha { get; set; } = string.Empty;
    public string CommitSha { get; set; } = string.Empty;

    // Single source of truth for rejection: the reviewer output contains "REJECTED".
    public bool IsApproved
    {
        get
        {
            var review = Get<string>("ReviewerOutput");
            return !string.IsNullOrEmpty(review) && !(review ?? "").Contains("REJECTED");
        }
    }

    public Guid WorkflowRunId { get; set; } = Guid.NewGuid();

    // Pi-reported usage summed across every send of this run — one UsageReported progress event per completed send, accumulated at the single Report choke point.
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }


    // Per-session delivery for this run — assigned by the executor from its per-call progress parameter.
    // The global messenger bus is a transition dual-path until Phase D deletes it.
    public IProgress<AgentProgressEventModel>? Reporter { get; set; }

    public List<WorkflowEventModel> History { get; set; } = new();

    public void EmitProgress(
        WorkflowStage stage,
        string message,
        WorkflowEventType? eventType = null
    )
    {
        var historyEvent = new WorkflowEventModel
        {
            Id = Guid.NewGuid(),
            WorkflowRunId = this.WorkflowRunId,
            Type = eventType ?? (WorkflowEventType)stage,
            Stage = stage,
            Timestamp = DateTime.UtcNow,
            Success = true,
            Title = message,
            Description = message,
        };

        RecordHistory(stage, message, eventType ?? (WorkflowEventType)stage, true);

        OnProgress?.Invoke(
            new AgentProgressEventModel
            {
                Message = historyEvent.Description,
                Stage = stage,
                EventType = historyEvent.Type,
                CurrentBranch = this.Branch,
                HistoryTitle = historyEvent.Title,
                Success = historyEvent.Success,
            }
        );
    }

    public void RecordHistory(
        WorkflowStage stage,
        string title,
        WorkflowEventType type,
        bool success = true,
        string? message = null,
        object? payload = null
    )
    {
        var historyEvent = new WorkflowEventModel
        {
            Id = Guid.NewGuid(),
            WorkflowRunId = this.WorkflowRunId,
            Type = type,
            Stage = stage,
            Timestamp = DateTime.UtcNow,
            Success = success,
            Title = title,
            Description = message ?? title,
            PayloadJson = payload != null ? JsonSerializer.Serialize(payload) : "",
        };

        History.Add(historyEvent);
    }

    public Action<AgentProgressEventModel>? OnProgress;

    private readonly Dictionary<string, object> _data = new();

    public void Set<T>(string key, T value) => _data[key] = value!;

    public T? Get<T>(string key)
    {
        if (_data.TryGetValue(key, out var value))
            return (T)value;
        return default;
    }
}
