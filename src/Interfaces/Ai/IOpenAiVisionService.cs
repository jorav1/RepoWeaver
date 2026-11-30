using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IOpenAiVisionService
{
    Task<ImageDescriptionResult> DescribeImageAsync(
        string endpoint,
        string modelName,
        string? authToken,
        string imagePath,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<ImageDescriptionResult>> DescribeImagesAsync(
        string endpoint,
        string modelName,
        string? authToken,
        IEnumerable<string> imagePaths,
        CancellationToken cancellationToken
    );
}
