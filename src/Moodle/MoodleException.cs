namespace TechnionMcp.Moodle;

/// <summary>An error that Moodle returned, or a configuration problem. The message is safe to show the model.</summary>
public sealed class MoodleException(string message, string? errorCode = null) : Exception(message)
{
    public string? ErrorCode { get; } = errorCode;
}