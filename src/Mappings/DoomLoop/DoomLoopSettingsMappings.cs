using System;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class DoomLoopSettingsMappings
{
    public static DoomLoopSettingsModel ToModel(this DoomLoopSettingsEntity entity) =>
        new()
        {
            Id = entity.Id,
            Enabled = entity.Enabled,
            MaximumAutomaticInterventions = entity.MaximumAutomaticInterventions,
            MaximumThreshold = entity.MaximumThreshold,
            ToolRepeatPenalty = entity.ToolRepeatPenalty,
            ErrorRepeatPenalty = entity.ErrorRepeatPenalty,
            CyclePenalty = entity.CyclePenalty,
            SimilarityPenalty = entity.SimilarityPenalty,
            NoProgressPenalty = entity.NoProgressPenalty,
            UpdatedAt = entity.UpdatedAt,
        };

    public static DoomLoopSettingsEntity ToEntity(this DoomLoopSettingsModel model) =>
        new()
        {
            Id = model.Id == Guid.Empty ? Guid.NewGuid() : model.Id,
            Enabled = model.Enabled,
            MaximumAutomaticInterventions = model.MaximumAutomaticInterventions,
            MaximumThreshold = model.MaximumThreshold,
            ToolRepeatPenalty = model.ToolRepeatPenalty,
            ErrorRepeatPenalty = model.ErrorRepeatPenalty,
            CyclePenalty = model.CyclePenalty,
            SimilarityPenalty = model.SimilarityPenalty,
            NoProgressPenalty = model.NoProgressPenalty,
            UpdatedAt = DateTime.UtcNow,
        };

    public static void UpdateEntity(this DoomLoopSettingsModel model, DoomLoopSettingsEntity entity)
    {
        entity.Enabled = model.Enabled;
        entity.MaximumAutomaticInterventions = model.MaximumAutomaticInterventions;
        entity.MaximumThreshold = model.MaximumThreshold;
        entity.ToolRepeatPenalty = model.ToolRepeatPenalty;
        entity.ErrorRepeatPenalty = model.ErrorRepeatPenalty;
        entity.CyclePenalty = model.CyclePenalty;
        entity.SimilarityPenalty = model.SimilarityPenalty;
        entity.NoProgressPenalty = model.NoProgressPenalty;
    }

    // The single translation point from user-facing settings to detector configuration (Phase 18 wiring). Signal thresholds stay at their defaults — the UI exposes penalties and the abort threshold only.
    public static DoomLoopOptions ToOptions(this DoomLoopSettingsModel model) =>
        new()
        {
            ToolRepeatPenalty = model.ToolRepeatPenalty,
            ErrorRepeatPenalty = model.ErrorRepeatPenalty,
            CyclePenalty = model.CyclePenalty,
            SimilarityPenalty = model.SimilarityPenalty,
            NoProgressPenalty = model.NoProgressPenalty,
            CriticalScoreThreshold = model.MaximumThreshold,
        };
}
