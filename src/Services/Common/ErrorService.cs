using System;
using RepoWeaver.Interfaces;

namespace RepoWeaver.Services;

public class ErrorService : IErrorService
{
    private static readonly Lazy<ErrorService> _instance = new(() => new ErrorService());
    public static ErrorService Instance => _instance.Value;

    public event Action<string, Exception?>? ErrorOccurred;

    // Private constructor for singleton
    private ErrorService() { }

    public void ReportError(string message, Exception? exception = null)
    {
        ErrorOccurred?.Invoke(message, exception);
    }
}