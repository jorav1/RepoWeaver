using System.Threading;
using System.Threading.Tasks;

namespace RepoWeaver.Interfaces;

public interface IOpenAiChatService
{
    /// <summary>Sends the issue description to an OpenAI-compatible chat endpoint for enhancement and returns the model's text.</summary>
    Task<string> EnhanceIssueDescriptionAsync(
        string endpoint,
        string modelName,
        string? authToken,
        string issueDescription,
        CancellationToken cancellationToken);
}
