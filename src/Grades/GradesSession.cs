using System.Net;

namespace TechnionMcp.Grades;

/// <summary>Shared (singleton) login state: HttpClients are transient, the session cookies and lock-out guard must outlive them.</summary>
public sealed class GradesSession
{
    public SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>Gets the cookies of the signed-in session, shared by every HttpClient the factory creates.</summary>
    public CookieContainer Cookies { get; } = new();

    /// <summary>Gets or sets the number of successful logins so far; callers compare it to tell whether somebody else already renewed the session.</summary>
    public int Generation { get; set; }

    public string? LastFailure { get; set; }

    public DateTimeOffset LastFailureAt { get; set; }
}