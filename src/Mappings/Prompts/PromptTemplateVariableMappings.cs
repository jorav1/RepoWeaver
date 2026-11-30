using System;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class PromptTemplateVariableMappings
{
    public static PromptTemplateVariableModel ToModel(this PromptTemplateVariableEntity entity)
    {
        return new PromptTemplateVariableModel
        {
            Id = entity.Id,
            PromptTemplateId = entity.PromptTemplateId,
            PromptVariableDefinitionId = entity.PromptVariableDefinitionId,
            Required = entity.Required,
            SortOrder = entity.SortOrder,
        };
    }

    public static void UpdateEntity(
        this PromptTemplateVariableModel model,
        PromptTemplateVariableEntity entity
    )
    {
        entity.Required = model.Required;
        entity.SortOrder = model.SortOrder;
    }

    public static PromptTemplateVariableEntity ToEntity(this PromptTemplateVariableModel model)
    {
        return new PromptTemplateVariableEntity
        {
            Id = Guid.NewGuid(),
            PromptTemplateId = model.PromptTemplateId,
            PromptVariableDefinitionId = model.PromptVariableDefinitionId,
            Required = model.Required,
            SortOrder = model.SortOrder,
        };
    }
}
