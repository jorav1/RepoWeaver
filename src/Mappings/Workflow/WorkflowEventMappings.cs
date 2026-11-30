using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

public static class WorkflowEventMappings
{
    public static WorkflowEventModel ToModel(
        this WorkflowEventEntity entity)
    {
        return new WorkflowEventModel
        {
            Id = entity.Id,

            WorkflowRunId = entity.WorkflowRunId,

            Type = entity.Type,
            Stage = entity.Stage,

            Timestamp = entity.Timestamp,

            Success = entity.Success,

            Title = entity.Title,

            Description = entity.Description,

            PayloadJson = entity.PayloadJson
        };
    }

    public static WorkflowEventEntity ToEntity(
        this WorkflowEventModel model)
    {
        return new WorkflowEventEntity
        {
            Id = model.Id,

            WorkflowRunId = model.WorkflowRunId,

            Type = model.Type,
            Stage = model.Stage,

            Timestamp = model.Timestamp,

            Success = model.Success,

            Title = model.Title,

            Description = model.Description,

            PayloadJson = model.PayloadJson
        };
    }

    public static void UpdateEntity(
        this WorkflowEventModel model,
        WorkflowEventEntity entity)
    {
        entity.WorkflowRunId = model.WorkflowRunId;

        entity.Type = model.Type;
        entity.Stage = model.Stage;

        entity.Timestamp = model.Timestamp;

        entity.Success = model.Success;

        entity.Title = model.Title;

        entity.Description = model.Description;

        entity.PayloadJson = model.PayloadJson;
    }
}