using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RepoWeaver.Helpers;
using RepoWeaver.Interfaces;

namespace RepoWeaver.Services.Ai;

/// <summary>Text-only chat client for OpenAI-compatible endpoints (/v1/chat/completions).</summary>
public class OpenAiChatService : IOpenAiChatService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<OpenAiChatService> _logger;

    public OpenAiChatService(
        IHttpClientFactory httpClientFactory,
        ILogger<OpenAiChatService> logger
    )
    {
        _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<string> EnhanceIssueDescriptionAsync(
        string endpoint,
        string modelName,
        string? authToken,
        string issueDescription,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
            throw new InvalidOperationException("LLM endpoint is not configured in the project.");
        if (string.IsNullOrWhiteSpace(modelName))
            throw new InvalidOperationException("Model name is not configured in the project.");

        var payload = new
        {
            model = modelName,
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = FullPrompts.GetIssueDescriptionEnhancement(issueDescription),
                },
            },
           // max_tokens = 4096,
            temperature = 0.1,
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            endpoint.TrimEnd('/') + "/v1/chat/completions"
        );
        if (!string.IsNullOrEmpty(authToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);
        }
        request.Content = JsonContent.Create(payload);

        using var client = _httpClientFactory.CreateClient();
        client.Timeout = new TimeSpan(0,15,0);
        var response = await client.SendAsync(request, cancellationToken);
        var rawContent = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"API error: {response.StatusCode} - {rawContent}");

        var chatResponse = JsonSerializer.Deserialize<ChatCompletionResponse>(
            rawContent,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
        );
        var content = chatResponse?.Choices?[0]?.Message?.Content;
        if (string.IsNullOrEmpty(content))
            throw new InvalidOperationException("Model returned an empty response.");

        _logger.LogDebug("Enhanced issue description via model {Model}", modelName);

        return content;
    }

    private record ChatCompletionResponse(List<ChatChoice>? Choices);

    private record ChatChoice(ChatMessage Message);

    private record ChatMessage(string Content);
}
