namespace TechnionMcp.Grades;

/// <summary>One row of a course's grade table: a task, an exam moed or the calculated final grade.</summary>
public sealed record GradeEntry(
    string Task,
    string Category,
    string? Grade,
    DateTime? ExamDate,
    DateTime? Published,
    bool HasScan,
    DateTime? ScanDate,
    bool Calculated,
    string? HistogramId);