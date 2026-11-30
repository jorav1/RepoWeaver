using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using RepoWeaver.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.ViewModels;

namespace RepoWeaver.ViewModels;

public partial class IssueConfigurationViewModel : ViewModelBase
{
    [ObservableProperty]
    private ObservableCollection<IssueSourceModel>? _issueSources;

    [ObservableProperty]
    private ObservableCollection<IssueFilterModel>? _issueFilters;

    [ObservableProperty]
    private IssueConfigurationModel? _issueConfig;

    [ObservableProperty]
    // Enum member names match the strings the UI displayed, so no converter is needed for the ComboBox items.
    private IssueProvider[] _providers = System.Enum.GetValues<IssueProvider>();

    [ObservableProperty]
    private string _newFilterExpression = "";

    private readonly IProjectSessionService _projectSessionService;
    private readonly ISettingsService _settingsService;

    public IssueConfigurationViewModel(IProjectSessionService projectSessionService, ISettingsService settingsService)
    {
        _projectSessionService = projectSessionService;
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
          // Subscribe to MainWindowViewModel's ProjectChanged event
        _projectSessionService.CurrentProjectChanged += OnCurrentProjectChanged;
    }

    [RelayCommand]
    private void AddFilter()
    {
        if (IssueFilters == null || string.IsNullOrWhiteSpace(NewFilterExpression))
            return;
        IssueFilters.Add(new IssueFilterModel { FilterExpression = NewFilterExpression, Enabled = true });
        NewFilterExpression = "";
    }

    [RelayCommand]
    private async Task SaveAllFiltersAsync()
    {
        if (IssueConfig == null || IssueFilters == null)
            return;

        var project = _projectSessionService.CurrentProject;
        if (project == null)
            return;

        // Sync the editable collection into the model so the service persists exactly what is shown.
        IssueConfig.Filters = IssueFilters.ToList();
        await _settingsService.UpdateIssueConfigurationAsync(IssueConfig, project.Id);

        // Reload from DB so newly created filters get their generated Ids (prevents duplicate rows on re-save).
        var reloaded = await _settingsService.GetIssueConfigurationAsync(project.Id);
        if (reloaded != null)
        {
            IssueConfig = reloaded;
            IssueFilters = new ObservableCollection<IssueFilterModel>(reloaded.Filters);
        }
    }


    private async void OnCurrentProjectChanged(object? sender, ProjectModel? project)
    {
        if (project == null)
            return;
        IssueConfig = project.IssueConfiguration;
        IssueFilters = new ObservableCollection<IssueFilterModel>(project.IssueConfiguration?.Filters ?? []);
        IssueSources = new ObservableCollection<IssueSourceModel>(project.IssueConfiguration?.Sources ?? []);
    }
 
}
