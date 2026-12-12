namespace TechnionMcp.GradesPlus;

public sealed record CourseGrades(string CourseId, string CourseName, IReadOnlyList<GradeComponent> Components);