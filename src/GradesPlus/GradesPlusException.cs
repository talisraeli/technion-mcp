namespace TechnionMcp.GradesPlus;

/// <summary>A GR++ problem (not configured, bad login, unexpected page). The message is safe to show the model.</summary>
public sealed class GradesPlusException(string message) : Exception(message);