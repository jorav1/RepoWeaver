using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class PromptTemplateMappings
{
    public static PromptTemplateModel ToModel(this PromptTemplateEntity entity)
    {
        return new PromptTemplateModel
        {
            Id = entity.Id,
            Role = entity.Role,
            Content = entity.Content,
            ContentHash = entity.ContentHash,
            Updated = entity.Updated,
            TemplateVariables = entity.TemplateVariables.Select(tv => tv.ToModel()).ToList(),
        };
    }

    public static void UpdateEntity(this PromptTemplateModel model, PromptTemplateEntity entity)
    {
        entity.Role = model.Role;
        entity.Content = model.Content;
        entity.ContentHash = model.ContentHash;
        entity.Updated = DateTime.UtcNow;

        // Sync template variables
        var variableDefinitionIdsInModel = model
            .TemplateVariables.Select(tv => tv.PromptVariableDefinitionId)
            .ToList();
        var toRemove = entity
            .TemplateVariables.Where(tv =>
                !variableDefinitionIdsInModel.Contains(tv.PromptVariableDefinitionId)
            )
            .ToList();
        foreach (var item in toRemove)
        {
            entity.TemplateVariables.Remove(item);
        }

        foreach (var variableModel in model.TemplateVariables)
        {
            var existingVariable = entity.TemplateVariables.FirstOrDefault(tv =>
                tv.PromptVariableDefinitionId == variableModel.PromptVariableDefinitionId
            );
            if (existingVariable != null)
            {
                variableModel.UpdateEntity(existingVariable);
            }
            else
            {
                entity.TemplateVariables.Add(variableModel.ToEntity());
            }
        }
    }

    public static PromptTemplateEntity ToEntity(this PromptTemplateModel model)
    {
        var entity = new PromptTemplateEntity
        {
            Id = Guid.NewGuid(),
            Role = model.Role,
            Content = model.Content,
            ContentHash = model.ContentHash,
            Updated = DateTime.UtcNow,
        };

        foreach (var variableModel in model.TemplateVariables)
        {
            entity.TemplateVariables.Add(variableModel.ToEntity());
        }

        return entity;
    }
}
