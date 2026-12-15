namespace TechnionMcp.GradesPlus;

/// <summary>A GR++ problem (not configured, bad login, unexpected page). The message is safe to show the model.</summary>
/// <param name="message">What went wrong, safe to show the model.</param>
/// <param name="credentialsRejected">True only when GR++ rejected the username or password, which starts the sign-in lockout.</param>
public sealed class GradesPlusException(string message, bool credentialsRejected = false) : Exception(message)
{
    /// <summary>Gets a value indicating whether GR++ rejected the configured username or password.</summary>
    public bool CredentialsRejected { get; } = credentialsRejected;
}
