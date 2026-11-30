using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.Models;

// View-model-facing doom-loop protection settings (ticket #17) — bound by DoomLoopDetectorSettingsView, persisted via SettingsService.
public partial class DoomLoopSettingsModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id = Guid.Empty;

    [ObservableProperty]
    private bool _enabled = true;

    [ObservableProperty]
    private int _maximumAutomaticInterventions = 2;

    [ObservableProperty]
    private int _maximumThreshold = 70;

    [ObservableProperty]
    private int _toolRepeatPenalty = 30;

    [ObservableProperty]
    private int _errorRepeatPenalty = 15;

    [ObservableProperty]
    private int _cyclePenalty = 20;

    [ObservableProperty]
    private int _similarityPenalty = 15;

    [ObservableProperty]
    private int _noProgressPenalty = 15;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
