namespace RepoWeaver.Models;

/// <summary>Evaluation tier for one Pi session's tool-call stream — report-only, carries no recovery or abort semantics.</summary>
public enum DoomLoopState
{
    Normal = 0,
    Suspicious,
    Critical,
}
