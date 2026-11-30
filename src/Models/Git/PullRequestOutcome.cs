namespace RepoWeaver.Models;

public sealed class PullRequestOutcome
{
    public bool Created { get; init; }

    public bool Updated { get; init; }

    public string? Url { get; init; }

    public int CompletedIssueCount { get; init; }
}
