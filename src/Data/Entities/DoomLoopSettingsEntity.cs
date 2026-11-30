using System;

namespace RepoWeaver.Data.Entities;

// Project-level doom-loop protection configuration (ticket #17). Defaults mirror the detector's current hard-coded behavior so a fresh project behaves exactly like today until the user changes something.
public class DoomLoopSettingsEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }

    public ProjectEntity Project { get; set; } = null!;

    /// <summary>Master switch — when false the detector is bypassed entirely.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Automatic abort-and-recover budget per step execution; the next critical detection after this exhausts and fails the attempt.</summary>
    public int MaximumAutomaticInterventions { get; set; } = 2;

    /// <summary>Score at which the current turn is aborted and auto-correction (recovery prompt) is attempted — the critical band.</summary>
    public int MaximumThreshold { get; set; } = 70;

    /// <summary>Score added per repeated-tool-invocation detection.</summary>
    public int ToolRepeatPenalty { get; set; } = 30;

    /// <summary>Score added per repeated-error detection.</summary>
    public int ErrorRepeatPenalty { get; set; } = 15;

    /// <summary>Score added per repeated-cycle detection.</summary>
    public int CyclePenalty { get; set; } = 20;

    /// <summary>Score added per similar-reasoning detection.</summary>
    public int SimilarityPenalty { get; set; } = 15;

    /// <summary>Score added per no-progress detection.</summary>
    public int NoProgressPenalty { get; set; } = 15;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
