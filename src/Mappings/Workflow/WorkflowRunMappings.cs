using System.Linq;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;
public static class WorkflowRunMappings
{
    public static WorkflowRunModel ToModel(
        this WorkflowRunEntity entity)
    {
        return new WorkflowRunModel
        {
            Id = entity.Id,
            ProjectId = entity.ProjectId,

            RemoteIssueId = entity.RemoteIssueId,
            IssueTitle = entity.IssueTitle,

            Branch = entity.Branch,

            Status = entity.Status,

            StartedAt = entity.StartedAt,
            FinishedAt = entity.FinishedAt,

            FinalCommitSha = entity.FinalCommitSha,

            Summary = entity.Summary,

            Events = entity.Events
                .Select(x => x.ToModel())
                .ToList()
        };
    }

    public static WorkflowRunEntity ToEntity(
        this WorkflowRunModel model)
    {
        return new WorkflowRunEntity
        {
            Id = model.Id,
            ProjectId = model.ProjectId,

            RemoteIssueId = model.RemoteIssueId,
            IssueTitle = model.IssueTitle,

            Branch = model.Branch,

            Status = model.Status,

            StartedAt = model.StartedAt,
            FinishedAt = model.FinishedAt,

            FinalCommitSha = model.FinalCommitSha,

            Summary = model.Summary,

            Events = model.Events
                .Select(x => x.ToEntity())
                .ToList()
        };
    }

    public static void UpdateEntity(
        this WorkflowRunModel model,
        WorkflowRunEntity entity)
    {
        entity.ProjectId = model.ProjectId;

        entity.RemoteIssueId = model.RemoteIssueId;
        entity.IssueTitle = model.IssueTitle;

        entity.Branch = model.Branch;

        entity.Status = model.Status;

        entity.StartedAt = model.StartedAt;
        entity.FinishedAt = model.FinishedAt;

        entity.FinalCommitSha = model.FinalCommitSha;

        entity.Summary = model.Summary;
    }
}