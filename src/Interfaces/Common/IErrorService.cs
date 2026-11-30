using System;

namespace RepoWeaver.Interfaces;

public interface IErrorService
{
    /// <summary>
    /// Reports an error to be displayed in the UI.
    /// </summary>
    /// <param name="message">The user-friendly error message.</param>
    /// <param name="exception">The actual exception, if available.</param>
    void ReportError(string message, Exception? exception = null);

    /// <summary>
    /// Event that triggers when an error is reported.
    /// </summary>
    event Action<string, Exception?> ErrorOccurred;
}