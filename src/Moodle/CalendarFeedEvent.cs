namespace TechnionMcp.Moodle;

/// <summary>One event from Moodle's iCal export.</summary>
public sealed record CalendarFeedEvent(string Uid, string Summary, string? Course, DateTimeOffset? Start, DateTimeOffset? End, string? Description);