using System;

namespace RepoWeaver.Models;

public class GitBranchModel
{
    public string Name { get; set; } = "";

    public bool IsCurrent { get; set; }

    public bool IsRemote { get; set; }

    public string LastCommitSha { get; set; } = "";

    public string LastCommitMessage { get; set; } = "";

    public DateTime LastCommitDate { get; set; }
}