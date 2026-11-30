using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class PromptVariableMappings
{
    public static PromptVariableDefinitionModel ToModel(this PromptVariableDefinitionEntity entity)
    {
        return new PromptVariableDefinitionModel
        {
            Id = entity.Id,
            ProjectId = entity.ProjectId,
            Name = entity.Name,
            DisplayName = entity.DisplayName,
            Description = entity.Description,
            Category = entity.Category,
            Type = entity.Type,
            DefaultValue = entity.DefaultValue,
            ExampleValue = entity.ExampleValue,
            ValidationRegex = entity.ValidationRegex,
            AllowDelete = entity.AllowDelete,
            AllowEdit = entity.AllowEdit,
            IsHidden = entity.IsHidden,
            SortOrder = entity.SortOrder,
            Values = entity.Values.Select(v => v.ToModel()).ToList(),
        };
    }

    public static void UpdateEntity(
        this PromptVariableDefinitionModel model,
        PromptVariableDefinitionEntity entity
    )
    {
        entity.Name = model.Name;
        entity.DisplayName = model.DisplayName;
        entity.Description = model.Description;
        entity.Category = model.Category;
        entity.Type = model.Type;
        entity.DefaultValue = model.DefaultValue;
        entity.ExampleValue = model.ExampleValue;
        entity.ValidationRegex = model.ValidationRegex;
        entity.AllowDelete = model.AllowDelete;
        entity.AllowEdit = model.AllowEdit;
        entity.IsHidden = model.IsHidden;
        entity.SortOrder = model.SortOrder;

        // Sync values
        var valueDefinitionIdsInModel = model.Values.Select(v => v.VariableDefinitionId).ToList();
        var toRemove = entity
            .Values.Where(v => !valueDefinitionIdsInModel.Contains(v.VariableDefinitionId))
            .ToList();
        foreach (var item in toRemove)
        {
            entity.Values.Remove(item);
        }

        foreach (var valueModel in model.Values)
        {
            var existingValue = entity.Values.FirstOrDefault(v =>
                v.VariableDefinitionId == valueModel.VariableDefinitionId
            );
            if (existingValue != null)
            {
                valueModel.UpdateEntity(existingValue);
            }
            else
            {
                entity.Values.Add(valueModel.ToEntity());
            }
        }
    }

    public static PromptVariableDefinitionEntity ToEntity(this PromptVariableDefinitionModel model)
    {
        var entity = new PromptVariableDefinitionEntity
        {
            Id = model.Id, // Use the model's ID instead of generating a new one
            ProjectId = model.ProjectId,
            Name = model.Name,
            DisplayName = model.DisplayName,
            Description = model.Description,
            Category = model.Category,
            Type = model.Type,
            DefaultValue = model.DefaultValue,
            ExampleValue = model.ExampleValue,
            ValidationRegex = model.ValidationRegex,
            AllowDelete = model.AllowDelete,
            AllowEdit = model.AllowEdit,
            IsHidden = model.IsHidden,
            SortOrder = model.SortOrder,
        };

        foreach (var valueModel in model.Values)
        {
            entity.Values.Add(valueModel.ToEntity());
        }

        return entity;
    }
}
