namespace TechnionMcp.GradesPlus;

public sealed record Homework(string CourseId, string CourseName, DateTime? Due, string Title, IReadOnlyList<string> Files, int? StudentsDone);