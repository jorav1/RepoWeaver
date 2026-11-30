using System;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class PromptVariableValueMappings
{
    public static PromptVariableValueModel ToModel(this PromptVariableValueEntity entity)
    {
        return new PromptVariableValueModel
        {
            Id = entity.Id,
            ProjectId = entity.ProjectId,
            VariableDefinitionId = entity.VariableDefinitionId,
            Value = entity.Value,
            Updated = entity.Updated,
        };
    }

    public static void UpdateEntity(
        this PromptVariableValueModel model,
        PromptVariableValueEntity entity
    )
    {
        entity.Value = model.Value;
        entity.Updated = DateTime.UtcNow;
    }

    public static PromptVariableValueEntity ToEntity(this PromptVariableValueModel model)
    {
        return new PromptVariableValueEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = model.ProjectId,
            VariableDefinitionId = model.VariableDefinitionId,
            Value = model.Value,
            Updated = DateTime.UtcNow,
        };
    }
}
