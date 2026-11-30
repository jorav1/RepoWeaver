using System;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class RepositoryMappings
{
    public static RepositorySettingsModel ToModel(this RepositorySettingsEntity entity)
    {
        return new RepositorySettingsModel
        {
            Id = entity.Id,
            Provider = entity.Provider,
            RepositoryUrl = entity.RepositoryUrl,
            Owner = entity.Owner,
            RepositoryName = entity.RepositoryName,
            DefaultBranch = entity.DefaultBranch,
            BranchPrefix = entity.BranchPrefix,
            Username = entity.Username,
            Password = entity.Password,
            AccessToken = entity.AccessToken,
            UseSsh = entity.UseSsh,
            SshKeyPath = entity.SshKeyPath,
            Enabled = entity.Enabled,
            AutoFetch = entity.AutoFetch,
            AutoPush = entity.AutoPush,
            AutoPullRequest = entity.AutoPullRequest,
        };
    }

    public static RepositorySettingsEntity ToEntity(this RepositorySettingsModel model) =>
        new()
        {
            Id = model.Id,
            Provider = model.Provider,
            RepositoryUrl = model.RepositoryUrl,
            Owner = model.Owner,
            RepositoryName = model.RepositoryName,
            DefaultBranch = model.DefaultBranch,
            BranchPrefix = model.BranchPrefix,
            Username = model.Username,
            Password = model.Password ?? "",
            AccessToken = model.AccessToken,
            UseSsh = model.UseSsh,
            SshKeyPath = model.SshKeyPath ?? "",
            Enabled = model.Enabled,
            AutoFetch = model.AutoFetch,
            AutoPush = model.AutoPush,
            AutoPullRequest = model.AutoPullRequest,
            UpdatedAt = DateTime.UtcNow,
        };

    public static void UpdateEntity(
        this RepositorySettingsModel model,
        RepositorySettingsEntity entity
    )
    {
        entity.Provider = model.Provider;
        entity.RepositoryUrl = model.RepositoryUrl;
        entity.Owner = model.Owner;
        entity.RepositoryName = model.RepositoryName;
        entity.DefaultBranch = model.DefaultBranch;
        entity.BranchPrefix = model.BranchPrefix;
        entity.Username = model.Username;
        entity.Password = model.Password;
        entity.AccessToken = model.AccessToken;
        entity.UseSsh = model.UseSsh;
        entity.SshKeyPath = model.SshKeyPath ?? "";
        entity.Enabled = model.Enabled;
        entity.AutoFetch = model.AutoFetch;
        entity.AutoPush = model.AutoPush;
        entity.AutoPullRequest = model.AutoPullRequest;
    }
}