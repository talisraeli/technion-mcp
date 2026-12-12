namespace TechnionMcp.Grades;

/// <summary>A non-HTML file fetched from the grades site, such as a chart image.</summary>
public sealed record GradesFile(byte[] Content, string ContentType);