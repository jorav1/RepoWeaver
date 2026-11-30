using System;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class IssueSourceMappings
{
    /// <summary>
    /// Converts an IssueSourceEntity to an IssueSourceModel.
    /// </summary>
    public static IssueSourceModel ToModel(this IssueSourceEntity entity) => new()
    {
        Id = entity.Id,
        IssueConfigurationId = entity.IssueConfigurationId,
        Name = entity.Name,
        Provider = entity.Provider,
        BaseUrl = entity.BaseUrl,
        OwnerOrOrganization = entity.OwnerOrOrganization,
        RepositoryOrProject = entity.RepositoryOrProject,
        Username = entity.Username,
        Password = entity.Password,
        AccessToken = entity.AccessToken,
        Enabled = entity.Enabled,
        IsDefault = entity.IsDefault,
        ProviderSettingsJson = entity.ProviderSettingsJson,
        UpdatedAt = entity.UpdatedAt
    };

    /// <summary>
    /// Converts an IssueSourceModel to a new IssueSourceEntity.
    /// </summary>
    public static IssueSourceEntity ToEntity(this IssueSourceModel model) => new()
    {
        //Id = model.Id,
     //  IssueConfigurationId = model.IssueConfigurationId,
        Name = model.Name,
        Provider = model.Provider,
        BaseUrl = model.BaseUrl,
        OwnerOrOrganization = model.OwnerOrOrganization,
        RepositoryOrProject = model.RepositoryOrProject,
        Username = model.Username,
        Password = model.Password,
        AccessToken = model.AccessToken,
        Enabled = model.Enabled,
        IsDefault = model.IsDefault,
        ProviderSettingsJson = model.ProviderSettingsJson,
        UpdatedAt = model.UpdatedAt
    };

    /// <summary>
    /// Updates an IssueSourceEntity from an IssueSourceModel.
    /// </summary>
    public static void UpdateEntity(this IssueSourceEntity entity, IssueSourceModel model)
    {
      //  entity.IssueConfigurationId = model.IssueConfigurationId;
        entity.Name = model.Name;
        entity.Provider = model.Provider;
        entity.BaseUrl = model.BaseUrl;
        entity.OwnerOrOrganization = model.OwnerOrOrganization;
        entity.RepositoryOrProject = model.RepositoryOrProject;
        entity.Username = model.Username;
        entity.Password = model.Password;
        entity.AccessToken = model.AccessToken;
        entity.Enabled = model.Enabled;
        entity.IsDefault = model.IsDefault;
        entity.ProviderSettingsJson = model.ProviderSettingsJson;
        entity.UpdatedAt = model.UpdatedAt;
    }

    /// <summary>
    /// Converts an IssueSourceModel from an IssueSourceEntity.
    /// </summary>
    public static void UpdateModel(this IssueSourceModel model, IssueSourceEntity entity)
    {
        model.Id = entity.Id;
        model.IssueConfigurationId = entity.IssueConfigurationId;
        model.Name = entity.Name;
        model.Provider = entity.Provider;
        model.BaseUrl = entity.BaseUrl;
        model.OwnerOrOrganization = entity.OwnerOrOrganization;
        model.RepositoryOrProject = entity.RepositoryOrProject;
        model.Username = entity.Username;
        model.Password = entity.Password;
        model.AccessToken = entity.AccessToken;
        model.Enabled = entity.Enabled;
        model.IsDefault = entity.IsDefault;
        model.ProviderSettingsJson = entity.ProviderSettingsJson;
        model.UpdatedAt = entity.UpdatedAt;
    }

    /// <summary>
    /// Creates a stub IssueSourceModel for uniform handling.
    /// </summary>
    public static IssueSourceModel ToModelStub() => new();
}
