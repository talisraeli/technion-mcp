namespace TechnionMcp.Grades;

/// <summary>A chart page: the statistics plus the path (on the same site) of the histogram image, if it has one.</summary>
public sealed record GradeHistogram(GradeStatistics Statistics, string? ImagePath);