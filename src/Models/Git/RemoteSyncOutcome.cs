namespace RepoWeaver.Models;

/// <summary>
/// Result of reconciling the local default branch with its remote counterpart after a fetch.
/// </summary>
public enum RemoteSyncOutcome
{
    /// <summary>Local and remote default branches point at the same commit.</summary>
    UpToDate = 0,

    /// <summary>Local was strictly behind; it was fast-forwarded to the remote tip.</summary>
    FastForwarded = 1,

    /// <summary>Local is ahead (unpushed merges); nothing to do — the next push fast-forwards the remote.</summary>
    LocalAhead = 2,

    /// <summary>Both sides have unique commits; the caller must fail the run and let a human decide.</summary>
    Diverged = 3,
}
