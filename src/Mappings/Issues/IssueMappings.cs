using System;
using System.Collections.Generic;
using System.Linq;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class IssueMappings
{
    public static IssueModel ToModel(this IssueEntity entity)
    {
        var model = new IssueModel
        {
            Id = entity.Id,
            ProjectId = entity.ProjectId,
            RemoteIssueId = entity.RemoteIssueId,
            Title = entity.Title,
            Description = entity.Description,
            State = entity.State,
            Status = entity.Status,
            Labels = entity.Labels,
            Assignee = entity.Assignee,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            LastSynced = entity.LastSynced,
            Hash = entity.Hash,
            Context = entity.Context.Select(c => c.ToModel()).ToList(),
        };

        return model;
    }

    public static IssueContextModel ToModel(this IssueContextEntity entity)
    {
        return new IssueContextModel
        {
            Id = entity.Id,
            IssueId = entity.IssueId,
            Type = entity.Type,
            Reference = entity.Reference,
            Title = entity.Title,
            Description = entity.Description,
            Order = entity.Order,
            Enabled = entity.Enabled,
        };
    }

    public static IssueContextEntity ToEntity(this IssueContextModel model)
    {
        return new IssueContextEntity
        {
            Id = model.Id == Guid.Empty ? Guid.NewGuid() : model.Id,
            IssueId = model.IssueId,
            Type = model.Type,
            Reference = model.Reference,
            Title = model.Title,
            Description = model.Description,
            Order = model.Order,
            Enabled = model.Enabled,
        };
    }
}
