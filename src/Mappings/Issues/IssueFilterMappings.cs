using System;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class IssueFilterMappings
{
    /// <summary>
    /// Converts an IssueFilterEntity to an IssueFilterModel.
    /// </summary>
    public static IssueFilterModel ToModel(this IssueFilterEntity entity) => new()
    {
        Id = entity.Id,
        IssueConfigurationId = entity.IssueConfigurationId,
        Name = entity.Name,
        FilterExpression = entity.FilterExpression,
        Priority = entity.Priority,
        Enabled = entity.Enabled,
        UpdatedAt = entity.UpdatedAt
    };

    /// <summary>
    /// Converts an IssueFilterModel to a new IssueFilterEntity.
    /// </summary>
    public static IssueFilterEntity ToEntity(this IssueFilterModel model) => new()
    {
       // Id = model.Id,
       // IssueConfigurationId = model.IssueConfigurationId,
        Name = model.Name,
        FilterExpression = model.FilterExpression,
        Priority = model.Priority,
        Enabled = model.Enabled,
        UpdatedAt = model.UpdatedAt
    };

    /// <summary>
    /// Updates an IssueFilterEntity from an IssueFilterModel.
    /// </summary>
    public static void UpdateEntity(this IssueFilterEntity entity, IssueFilterModel model)
    {
       // entity.IssueConfigurationId = model.IssueConfigurationId;
        entity.Name = model.Name;
        entity.FilterExpression = model.FilterExpression;
        entity.Priority = model.Priority;
        entity.Enabled = model.Enabled;
        entity.UpdatedAt = model.UpdatedAt;
    }

    /// <summary>
    /// Converts an IssueFilterModel from an IssueFilterEntity.
    /// </summary>
    public static void UpdateModel(this IssueFilterModel model, IssueFilterEntity entity)
    {
        model.Id = entity.Id;
        model.IssueConfigurationId = entity.IssueConfigurationId;
        model.Name = entity.Name;
        model.FilterExpression = entity.FilterExpression;
        model.Priority = entity.Priority;
        model.Enabled = entity.Enabled;
        model.UpdatedAt = entity.UpdatedAt;
    }

    /// <summary>
    /// Creates a stub IssueFilterModel for uniform handling.
    /// </summary>
    public static IssueFilterModel ToModelStub() => new();
}
