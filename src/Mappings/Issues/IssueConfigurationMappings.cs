using System.Linq;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class IssueConfigurationMappings
{
    public static IssueConfigurationModel ToModel(this IssueConfigurationEntity entity)
    {
        return new IssueConfigurationModel
        {
            Id = entity.Id,
            MaxIssuesToRetrieve = entity.MaxIssuesToRetrieve,
            Sources = entity.Sources.Select(s => s.ToModel()).ToList(),
            Filters = entity.Filters.Select(f => f.ToModel()).ToList(),
        };
    }

    public static IssueConfigurationEntity ToEntity(this IssueConfigurationModel model)
    {
        return new IssueConfigurationEntity
        {
            MaxIssuesToRetrieve = model.MaxIssuesToRetrieve,
            Sources = model.Sources.Select(s => s.ToEntity()).ToList(),
            Filters = model.Filters.Select(f => f.ToEntity()).ToList(),
        };
    }
}
