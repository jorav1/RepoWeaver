using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RepoWeaver.Data;

namespace RepoWeaver.Models;

public partial class IssueModel : ObservableObject
{
    public Guid Id { get; set; } = Guid.Empty;

    public Guid ProjectId { get; set; }

    public string RemoteIssueId { get; set; } = "";

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    public string State { get; set; } = "";

    [ObservableProperty]
    private WorkflowStatus _status = WorkflowStatus.Pending;

    public List<string> Labels { get; set; } = new();

    public string Assignee { get; set; } = "";

    public string Author { get; set; } = "";

    public List<IssueContextModel> Context { get; set; } = new();

    [ObservableProperty]
    private ObservableCollection<IssueContextModel>? _contextItems;

    [ObservableProperty]
    private int _order;

    public void RefreshContext()
    {
        ContextItems = new ObservableCollection<IssueContextModel>(Context);
    }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public DateTime LastSynced { get; set; } = DateTime.UtcNow;

    public string Hash { get; set; } = "";
}
