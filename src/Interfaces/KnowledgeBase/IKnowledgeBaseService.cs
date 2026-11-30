using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IKnowledgeBaseService
{
    Task<KnowledgeBaseModel> GetAsync(ProjectModel project);

    Task<bool> ExistsAsync(ProjectModel project);

    Task<KnowledgeBaseModel> CreateAsync(ProjectModel project);

    Task RefreshAsync(KnowledgeBaseModel model);

    Task CreateFolderAsync(KnowledgeBaseModel model, string folderName);

    Task DeleteFolderAsync(KnowledgeBaseModel model, KnowledgeFolderModel folder);

    Task CreateMarkdownAsync(string vaultPath, KnowledgeFolderModel folder, string fileName);

    Task DeleteMarkdownAsync(string vaultPath, KnowledgeFolderModel folder, KnowledgeFileModel file);

    Task RegenerateTemplatesAsync(KnowledgeBaseModel model, ProjectModel projectModel);

    Task OpenVaultAsync(KnowledgeBaseModel model);

    string GetVaultPath(ProjectModel project);
}
