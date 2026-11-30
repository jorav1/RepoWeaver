using System;

namespace RepoWeaver.Models;

public class ImageDescriptionResult
{
    public bool Success { get; init; }
    public string Description { get; init; } = string.Empty;
    public string RawResponse { get; init; } = string.Empty;
    public string? ErrorMessage { get; init; }
    public TimeSpan ElapsedTime { get; init; }
}
