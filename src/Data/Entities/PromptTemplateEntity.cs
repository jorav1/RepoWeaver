using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Models;

namespace RepoWeaver.Data.Entities;

public class PromptTemplateEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public PromptRole Role { get; set; }
    public string Content { get; set; } = string.Empty;
    public string ContentHash { get; set; } = string.Empty;
    public DateTime Updated { get; set; }

    public Guid? WorkflowStepId { get; set; }

    public ICollection<PromptTemplateVariableEntity> TemplateVariables { get; set; } =
        new List<PromptTemplateVariableEntity>();
}
