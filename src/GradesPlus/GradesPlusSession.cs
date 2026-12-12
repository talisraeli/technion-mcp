namespace TechnionMcp.GradesPlus;

/// <summary>Shared (singleton) login state: HttpClients are transient, the session must outlive them.</summary>
public sealed class GradesPlusSession
{
    public SemaphoreSlim Gate { get; } = new(1, 1);

    public string? Token { get; set; }

    public string? LastFailure { get; set; }

    public DateTimeOffset LastFailureAt { get; set; }
}