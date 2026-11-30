using System;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface ISettingsService
{
    Task<RepositorySettingsModel?> GetRepositorySettingsAsync(Guid projectId);

    Task<IssueConfigurationModel?> GetIssueConfigurationAsync(Guid projectId);

    Task<DoomLoopSettingsModel?> GetDoomLoopSettingsAsync(Guid projectId);


    Task UpdateRepositorySettingsAsync(RepositorySettingsModel model, Guid projectId);

    Task UpdateIssueConfigurationAsync(IssueConfigurationModel model, Guid projectId);

    Task UpdateDoomLoopSettingsAsync(DoomLoopSettingsModel model, Guid projectId);



}
