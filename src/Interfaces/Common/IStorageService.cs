using System;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;

namespace RepoWeaver.Interfaces;

public interface IStorageService
{
    Task<string?> OpenFolderAsync();
    Task<string?> OpenFileAsync();
}
