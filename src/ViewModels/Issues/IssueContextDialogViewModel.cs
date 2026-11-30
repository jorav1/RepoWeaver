using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.ViewModels;

public partial class IssueContextDialogViewModel : ViewModelBase
{
    private readonly Func<IssueContextModel, Task> _onSave;
    private readonly IStorageService _storageService;

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private string _reference = "";

    [ObservableProperty]
    private IssueContextType _type;

    [ObservableProperty]
    private bool _isBusy;

    public IssueContextDialogViewModel(
        Func<IssueContextModel, Task> onSave,
        IStorageService storageService
    )
    {
        _onSave = onSave;
        _storageService = storageService;
    }

    [RelayCommand]
    private async Task SelectFileAsync()
    {
        IsBusy = true;
        try 
        {
            var filePath = await _storageService.OpenFileAsync();
            if (!string.IsNullOrWhiteSpace(filePath))
            {
                Reference = filePath;
                Title = Path.GetFileName(filePath);

                string ext = Path.GetExtension(filePath).ToLowerInvariant();
                string[] imageExtensions = { ".jpg", ".jpeg", ".png", ".gif", ".webp" };
                Type = imageExtensions.Contains(ext) ? IssueContextType.Image : IssueContextType.SourceFile;
            }
        }
        finally 
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Reference)) return;

        IsBusy = true;
        try
        {
            var context = new IssueContextModel
            {
                Id = Guid.NewGuid(),
                Title = Title,
                Description = Description,
                Reference = Reference,
                Type = Type, // Use detected type
            };

            await _onSave(context);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        // Usually handled by closing the window from the view
    }
}