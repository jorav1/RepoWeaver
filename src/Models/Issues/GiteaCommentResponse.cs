using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RepoWeaver.Models.HttpResponses;

public class GiteaCommentResponse
{
    [JsonPropertyName("assets")]
    public List<GiteaAsset>? Assets { get; set; }

    [JsonPropertyName("body")]
    public string Body { get; set; } = string.Empty;

    [JsonPropertyName("created_at")]
    public DateTime CreatedAt { get; set; }

    [JsonPropertyName("html_url")]
    public string HtmlUrl { get; set; } = string.Empty;

    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("issue_url")]
    public string IssueUrl { get; set; } = string.Empty;

    [JsonPropertyName("original_author")]
    public string OriginalAuthor { get; set; } = string.Empty;

    [JsonPropertyName("original_author_id")]
    public int OriginalAuthorId { get; set; }

    [JsonPropertyName("pull_request_url")]
    public string PullRequestUrl { get; set; } = string.Empty;

    [JsonPropertyName("updated_at")]
    public DateTime UpdatedAt { get; set; }

    [JsonPropertyName("user")]
    public GiteaUser? User { get; set; }
}
