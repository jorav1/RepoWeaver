using System.Text.Json.Serialization;

namespace RepoWeaver.Models;

/// <summary>Minimal pull-request payload shared by the Gitea and GitHub REST dialects.</summary>
public class PullRequestResponse
{
    [JsonPropertyName("number")]
    public int Number { get; set; }

    [JsonPropertyName("html_url")]
    public string HtmlUrl { get; set; } = "";
}
