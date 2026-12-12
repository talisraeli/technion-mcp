namespace TechnionMcp.GradesPlus;

public sealed record Exam(string CourseId, string CourseName, string Moed, DateTime? Date, DateTime? GradesDueBy, DateTime? GradesPublished);