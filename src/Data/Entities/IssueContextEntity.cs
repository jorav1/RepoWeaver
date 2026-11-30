using System;
using System.Collections.Generic;

namespace RepoWeaver.Data.Entities;

public class IssueContextEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid IssueId { get; set; }

    public IssueEntity Issue { get; set; } = null!;

    public RepoWeaver.Data.IssueContextType Type { get; set; }

    public string Reference { get; set; } = "";

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    public int Order { get; set; }

    public bool Enabled { get; set; } = true;
}
