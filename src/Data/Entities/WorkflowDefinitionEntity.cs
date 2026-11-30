using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Models;

namespace RepoWeaver.Data.Entities;

public class WorkflowDefinitionEntity
{
    public Guid Id { get; set; } = Guid.Empty;
    public Guid ProjectId { get; set; }
    public ProjectEntity Project { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime Created { get; set; }
    public DateTime Updated { get; set; }
    public bool IsActive { get; set; }

    public string OutputVariable { get; set; } = string.Empty;

    public ICollection<WorkflowStepDefinitionEntity> Steps { get; set; } =
        new List<WorkflowStepDefinitionEntity>();
}
