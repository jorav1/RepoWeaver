using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using RepoWeaver.Helpers;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.Services.Ai;

public class OpenAiVisionService : IOpenAiVisionService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<OpenAiVisionService> _logger;

    public OpenAiVisionService(
        IHttpClientFactory httpClientFactory,
        ILogger<OpenAiVisionService> logger
    )
    {
        _httpClientFactory = httpClientFactory;

        _logger = logger;
    }

  
    public async Task<ImageDescriptionResult> DescribeImageAsync(
       string endpoint, string modelName, string? authToken, string imagePath, CancellationToken cancellationToken
    )
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        _logger.LogInformation(
            "Starting image description for {Filename}",
            Path.GetFileName(imagePath)
        );

        try
        {
            if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            {
                return CreateFailure($"File not found: {imagePath}", sw.Elapsed);
            }

            // Hard cap before any network call: an unbounded image would blow the request body and the model's context.
            const long maxImageBytes = 10L * 1024 * 1024;
            if (new FileInfo(imagePath).Length > maxImageBytes)
                return CreateFailure($"Image too large ({new FileInfo(imagePath).Length / 1024 / 1024} MB) — limit is {maxImageBytes / 1024 / 1024} MB.", sw.Elapsed);

            // Check file-based cache
            var lastWrite = File.GetLastWriteTimeUtc(imagePath);
            string cacheFilePath = Path.ChangeExtension(imagePath, ".description.md");

            if (File.Exists(cacheFilePath))
            {
                var fileLastWrite = File.GetLastWriteTimeUtc(cacheFilePath);
                if (fileLastWrite >= lastWrite)
                {
                    _logger.LogInformation(
                        "File cache hit for {Filename}",
                        Path.GetFileName(imagePath)
                    );
                    var cachedImageDescription = await File.ReadAllTextAsync(cacheFilePath, cancellationToken);
                    // The cache file carries the "## Description" header (it mirrors the wiki artifact format) — strip it so Description is always raw text and the caller owns the single header.
                    const string cacheHeader = "## Description\n\n";
                    if (cachedImageDescription.StartsWith(cacheHeader))
                        cachedImageDescription = cachedImageDescription[cacheHeader.Length..];
                    return new ImageDescriptionResult
                    {
                        Success = true,
                        Description = cachedImageDescription,
                        ElapsedTime = sw.Elapsed,
                    };
                }
            }

          
            if (
              
                 string.IsNullOrWhiteSpace(endpoint) 
                 || string.IsNullOrWhiteSpace(modelName)
            )
            {
                return CreateFailure("LLM endpoint is not configured in the project.", sw.Elapsed);
            }

            var requestPayload = BuildRequestPayload(imagePath, DefaultPrompt, modelName);

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                endpoint.TrimEnd('/') + "/v1/chat/completions"
            );
            if (!string.IsNullOrEmpty(authToken))
            {
                request.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue(
                        "Bearer",
                        authToken
                    );
            }
            request.Content = JsonContent.Create(requestPayload);

            using var client = _httpClientFactory.CreateClient();
            client.Timeout = new TimeSpan(0,15,0);
            var response = await client.SendAsync(request, cancellationToken);
            var rawContent = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return CreateFailure(
                    $"API error: {response.StatusCode} - {rawContent}",
                    sw.Elapsed,
                    rawContent
                );
            }

            var chatResponse = JsonSerializer.Deserialize<ChatCompletionResponse>(
                rawContent,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
            );
            var description = chatResponse?.Choices?[0]?.Message?.Content;

            if (string.IsNullOrEmpty(description))
            {
                return CreateFailure("Model returned an empty response.", sw.Elapsed, rawContent);
            }

            // Save to file-based cache
            try
            {
                var markdownContent = $"## Description\n\n{description}";
                await File.WriteAllTextAsync(cacheFilePath, markdownContent, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to write description cache to {CacheFile}",
                    cacheFilePath
                );
            }

            _logger.LogInformation(
                "Successfully described {Filename} in {Elapsed}ms",
                Path.GetFileName(imagePath),
                sw.ElapsedMilliseconds
            );

            return new ImageDescriptionResult
            {
                Success = true,
                Description = description,
                RawResponse = rawContent,
                ElapsedTime = sw.Elapsed,
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error describing image {Filename}", Path.GetFileName(imagePath));
            return CreateFailure(ex.Message, sw.Elapsed);
        }
    }

    public async Task<IReadOnlyList<ImageDescriptionResult>> DescribeImagesAsync(
      string endpoint, string modelName, string? authToken, IEnumerable<string> imagePaths, CancellationToken cancellationToken
    )
    {
        var tasks = imagePaths.Select(path => DescribeImageAsync(endpoint, modelName, authToken, path, cancellationToken));
        var results = await Task.WhenAll(tasks);
        return results.ToList();
    }

    private object BuildRequestPayload(string imagePath, string prompt, string modelName)
    {
        var finalPrompt = string.IsNullOrWhiteSpace(prompt) ? DefaultPrompt : prompt;
        var base64DataUri = ImageEncodingHelper.EncodeToDataUri(imagePath);

        return new
        {
            model = modelName,
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = finalPrompt },
                        new { type = "image_url", image_url = new { url = base64DataUri } },
                    },
                },
            },
            max_tokens = 1000,
            temperature = 0.0,
        };
    }

    private ImageDescriptionResult CreateFailure(
        string message,
        TimeSpan elapsed,
        string? raw = null
    )
    {
        return new ImageDescriptionResult
        {
            Success = false,
            ErrorMessage = message,
            RawResponse = raw ?? string.Empty,
            ElapsedTime = elapsed,
        };
    }


    private record ChatCompletionResponse(List<ChatChoice>? Choices);

    private record ChatChoice(ChatMessage Message);

    private record ChatMessage(string Content);

      private static readonly string DefaultPrompt =
        @"Analyze the provided image thoroughly for use by a software engineer.

Your job is to extract and describe **only information that is actually visible in the image**. Do not guess, infer, or invent details that cannot be established from the image.

## Analyze the Following

### 1. Overall Context

* What type of image is this?
* What appears to be its purpose?
* Describe the overall structure and composition.

### 2. UI and Layout

If the image contains a user interface, describe:

* Windows, panels, dialogs, tabs, menus, toolbars, sidebars, and sections
* Relative positions and hierarchy of elements
* Buttons, inputs, dropdowns, checkboxes, lists, tables, and other controls
* Selected, disabled, focused, expanded, or highlighted elements
* Alignment, spacing, grouping, and visual hierarchy
* Important colors, borders, icons, and visual states

### 3. Text

Extract all readable text that could be useful to a software engineer, including:

* Headings and labels
* Button names
* Error messages and warnings
* Status messages
* Filenames and paths
* URLs
* Variable, class, method, or property names
* Configuration values
* Code snippets
* Log output

Preserve the text as accurately as possible.

If text is partially readable, mark it as `[partially readable]`.

If text cannot be read, explicitly state that it is unreadable rather than guessing.

### 4. Code and Technical Content

If code, configuration, logs, diagrams, or technical documentation are visible:

* Transcribe readable code as accurately as possible.
* Preserve indentation and structure when practical.
* Identify programming languages or file formats when visually apparent.
* Highlight error messages, stack traces, compiler errors, warnings, or suspicious values.
* Identify filenames and source locations when visible.

### 5. Diagrams and Architecture

If the image contains a diagram, flowchart, architecture diagram, graph, or schematic:

* Identify every clearly visible component.
* Describe relationships between components.
* Describe arrows, connections, dependencies, and direction of flow.
* Describe labels associated with connections.
* Explain the visible structure without inventing the meaning of ambiguous elements.

### 6. Software-Engineering-Relevant Details

Prioritize details that could help with:

* Implementing or modifying software
* Reproducing a UI
* Debugging an error
* Understanding an architecture
* Understanding a workflow
* Identifying files or components
* Understanding user interactions
* Reconstructing a configuration
* Implementing a design from a screenshot or wireframe

### 7. Visual Relationships

Describe important relationships between elements, such as:

* Which control belongs to which section
* Which component is connected to another
* Which item is selected
* Which elements appear before or after others
* Parent/child or hierarchical relationships
* Alignment and spatial relationships

## Accuracy Rules

* **Never invent information.**
* **Never assume hidden content.**
* **Never infer implementation details that are not visible.**
* Clearly distinguish between what is visible and what is uncertain.
* If something is ambiguous, say so.
* If text is unreadable, say so.
* Do not claim that an icon, control, or component has a specific function unless that function is explicitly indicated by visible text or context.
* Do not omit technically relevant details simply because they appear minor.

## Output Format

Use this structure:

### Image Type

Brief description of what the image appears to contain.

### Overall Layout

Description of the overall composition and structure.

### Visible UI Elements

Detailed description of relevant UI components and their positions.

### Visible Text

Transcription of readable text.

### Code / Technical Content

Transcription and explanation of visible code, logs, configuration, or other technical content.

### Diagrams / Relationships

Description of diagrams, connections, hierarchy, and information flow.

### Software Engineering Notes

A concise summary of the details most useful when implementing, debugging, or modifying the software represented by the image.

### Uncertain / Unreadable Information

Explicitly list anything that could not be reliably determined from the image.

Do not add information that is not supported by the image.
";

}
