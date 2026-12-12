namespace TechnionMcp.Grades;

/// <summary>A problem with the Technion grades site (not configured, bad login, unexpected page). The message is safe to show the model.</summary>
public sealed class GradesException(string message) : Exception(message);