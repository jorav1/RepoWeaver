using System;
using System.Collections.Generic;
using System.Linq;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class WorkflowDefinitionMappings
{
    public static WorkflowDefinitionModel ToModel(this WorkflowDefinitionEntity entity)
    {
        return new WorkflowDefinitionModel
        {
            Id = entity.Id,
            Name = entity.Name,
            Description = entity.Description,

            IsActive = entity.IsActive,
     
            Steps = entity.Steps.Select(s => s.ToModel()).ToList(),
        };
    }

    public static void UpdateEntity(
        this WorkflowDefinitionModel model,
        WorkflowDefinitionEntity entity
    )
    {
        entity.Name = model.Name;
        entity.Description = model.Description;
        entity.IsActive = model.IsActive;
    
        entity.Updated = DateTime.UtcNow;

        // In a real implementation, we would handle the collection update (Add/Remove/Update)
        // more carefully to avoid issues with EF Core change tracking.
        // For this purpose, we'll replace the collection for simplicity in this mapping.
        entity.Steps = model.Steps.Select(s => s.ToEntity()).ToList();
    }

    public static WorkflowDefinitionEntity ToEntity(this WorkflowDefinitionModel model)
    {
        return new WorkflowDefinitionEntity
        {
            Id = model.Id == Guid.Empty ? Guid.NewGuid() : model.Id,
            Name = model.Name,
            Description = model.Description,
            IsActive = model.IsActive,
          

            Steps = model.Steps.Select(s => s.ToEntity()).ToList(),
        };
    }

    public static WorkflowStepDefinitionModel ToModel(this WorkflowStepDefinitionEntity entity)
    {
        return new WorkflowStepDefinitionModel
        {
            Id = entity.Id,
            Name = entity.Name,
            Description = entity.Description,
            Role = entity.Role,
            PromptContent = entity.PromptTemplate?.Content ?? "",
            OutputVariable = entity.OutputVariable,
            Enabled = entity.Enabled,
            Order = entity.Order,
            ContinueOnFailure = entity.ContinueOnFailure,
            BuiltInStepName = entity.BuiltInStepName,
            PromptTemplateId = entity.PromptTemplateId,
            RetryCount = entity.RetryCount,
            Condition = entity.Condition,
            ModelName = entity.ModelName,
        };
    }

    public static WorkflowStepDefinitionEntity ToEntity(this WorkflowStepDefinitionModel model)
    {
        return new WorkflowStepDefinitionEntity
        {
            Id = model.Id == Guid.Empty ? Guid.NewGuid() : model.Id,
            Order = model.Order,
            Type = !string.IsNullOrEmpty(model.BuiltInStepName)
                ? WorkflowStepType.BuiltIn
                : WorkflowStepType.Agent,
            Name = model.Name,
            Description = model.Description,
            BuiltInStepName = model.BuiltInStepName,
            PromptTemplateId = model.PromptTemplateId,
            Role = model.Role,
            OutputVariable = model.OutputVariable,
            ContinueOnFailure = model.ContinueOnFailure,
            RetryCount = model.RetryCount,
            Enabled = model.Enabled,
            Condition = model.Condition,
            ModelName = model.ModelName
        };
    }
}
