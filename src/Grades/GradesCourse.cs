namespace TechnionMcp.Grades;

/// <param name="Semester">Code such as 202503: academic start year plus 01 winter, 02 spring, 03 summer.</param>
/// <param name="Group">Tutorial/lecture group number as the site shows it, e.g. "01".</param>
/// <param name="CourseId">8-digit Technion course number.</param>
/// <param name="Name">Course name.</param>
/// <param name="InternalId">The site's own id, used in its course page URLs.</param>
public sealed record GradesCourse(string Semester, string Group, string CourseId, string Name, string InternalId);