using System;
using System.Collections.Generic;

namespace RepoWeaver.Data.Entities;

public class IssueConfigurationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }

    public ProjectEntity Project { get; set; } = null!;

    public int MaxIssuesToRetrieve { get; set; }

    public DateTime UpdatedAt { get; set; }

    public List<IssueSourceEntity> Sources { get; set; } = new();

    public List<IssueFilterEntity> Filters { get; set; } = new();
}
