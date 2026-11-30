using System;
using System.Collections.Generic;
using RepoWeaver.Data;

namespace RepoWeaver.Models;

public class IssueContextModel
{
    public Guid Id { get; set; } = Guid.Empty;

    public Guid IssueId { get; set; }

    public IssueContextType Type { get; set; }

    public string Reference { get; set; } = "";

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    public int Order { get; set; }

    public bool Enabled { get; set; } = true;
}
