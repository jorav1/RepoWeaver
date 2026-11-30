using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using RepoWeaver.Interfaces;

namespace RepoWeaver.Services;

public class StorageService : IStorageService
{
    public async Task<string?> OpenFolderAsync()
    {
        var lifetime =
            Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (lifetime?.MainWindow == null)
            return null;

        var storageProvider = lifetime.MainWindow.StorageProvider;
        var folders = await storageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "Select Folder", AllowMultiple = false }
        );

        return folders.Count > 0 ? folders[0].Path.LocalPath : null;
    }

    public async Task<string?> OpenFileAsync()
    {
        var lifetime =
            Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (lifetime?.MainWindow == null)
            return null;

        var storageProvider = lifetime.MainWindow.StorageProvider;
        var files = await storageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions { Title = "Select File", AllowMultiple = false }
        );

        return files.Count > 0 ? files[0].Path.LocalPath : null;
    }
}
