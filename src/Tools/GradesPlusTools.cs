using System.ComponentModel;
using System.Text.RegularExpressions;

using ModelContextProtocol.Server;

using TechnionMcp.GradesPlus;
using TechnionMcp.Moodle;

namespace TechnionMcp.Tools;

/// <summary>Read-only tools over the student's own GR++ account (Technion CS grades site). They only read pages.</summary>
[McpServerToolType]
public sealed partial class GradesPlusTools(GradesPlusClient gr, TimeFormat time)
{
    private const string SemesterHelp = "GR++ semester code (year + 01 winter, 02 spring, 03 summer, e.g. 202601 = winter 2026-27). Default: the current semester.";

    [McpServerTool(Name = "grp_list_courses", ReadOnly = true, OpenWorld = false)]
    [Description("GR++ (Technion CS grades site): the CS courses the student is registered to in a semester, with the 8-digit course numbers other grp_ tools need.")]
    public Task<string> ListCourses(
        [Description(SemesterHelp)] string? semester = null,
        CancellationToken ct = default) => ToolRunner.Run(async () =>
    {
        var sem = Semester.Normalize(semester, time.Now.DateTime);
        var html = await gr.GetPageAsync($"homeworks/{sem}/", ct);
        return GradesPlusParser.ParseCourses(html).Select(c => new RegisteredCourse(CourseId: c.Id, Name: c.Name, Semester: c.Semester)).ToList();
    });

    [McpServerTool(Name = "grp_get_homeworks", ReadOnly = true, OpenWorld = false)]
    [Description("GR++: homework assignments across the student's CS courses with due dates (soonest first), attached file names and how many classmates marked them done. Hides past-due ones unless includePast is true.")]
    public Task<string> GetHomeworks(
        [Description(SemesterHelp)] string? semester = null,
        [Description("Also list assignments whose due date has passed.")] bool includePast = false,
        CancellationToken ct = default) => ToolRunner.Run(async () =>
    {
        var sem = Semester.Normalize(semester, time.Now.DateTime);
        var html = await gr.GetPageAsync($"homeworks/{sem}/", ct);
        var now = time.Now.DateTime;
        return GradesPlusParser.ParseHomeworks(html)
            .Where(h => includePast || h.Due is null || h.Due >= now)
            .OrderBy(h => h.Due ?? DateTime.MaxValue)
            .Select(h => new HomeworkItem(
                CourseId: h.CourseId,
                Course: h.CourseName,
                Title: h.Title,
                Due: time.FromLocal(h.Due),
                Files: h.Files.Count == 0 ? null : h.Files,
                ClassmatesDone: h.StudentsDone))
            .ToList();
    });

    [McpServerTool(Name = "grp_get_exams", ReadOnly = true, OpenWorld = false)]
    [Description("GR++: exam dates (moed A/B) for the student's CS courses in a semester, plus when grades are due and when they were published.")]
    public Task<string> GetExams(
        [Description(SemesterHelp)] string? semester = null,
        CancellationToken ct = default) => ToolRunner.Run(async () =>
    {
        var sem = Semester.Normalize(semester, time.Now.DateTime);
        var html = await gr.GetPageAsync($"homeworks/{sem}/", ct);
        return GradesPlusParser.ParseExams(html)
            .OrderBy(e => e.Date ?? DateTime.MaxValue)
            .Select(e => new ExamItem(
                CourseId: e.CourseId,
                Course: e.CourseName,
                Moed: e.Moed,
                Date: time.FromLocal(e.Date)?[..10],
                GradesDueBy: time.FromLocal(e.GradesDueBy)?[..10],
                GradesPublished: time.FromLocal(e.GradesPublished)?[..10]))
            .ToList();
    });

    [McpServerTool(Name = "grp_get_grades", ReadOnly = true, OpenWorld = false)]
    [Description("GR++: the student's published grades per CS course (homework, midterm, finals), each next to the course average. An empty list means nothing is published yet.")]
    public Task<string> GetGrades(
        [Description(SemesterHelp)] string? semester = null,
        CancellationToken ct = default) => ToolRunner.Run(async () =>
    {
        var sem = Semester.Normalize(semester, time.Now.DateTime);
        var html = await gr.GetPageAsync($"grades/{sem}/", ct);
        return GradesPlusParser.ParseGrades(html)
            .Select(c => new CourseComponents(
                CourseId: c.CourseId,
                Course: c.CourseName,
                Grades: c.Components.Select(x => new ComponentGrade(Item: x.Name, Grade: x.Grade, CourseAverage: x.CourseAverage)).ToList()))
            .ToList();
    });

    [McpServerTool(Name = "grp_get_announcements", ReadOnly = true, OpenWorld = false)]
    [Description("GR++: latest staff announcements of one CS course, newest first.")]
    public Task<string> GetAnnouncements(
        [Description("8-digit course number from grp_list_courses, e.g. 01234568.")] string courseId,
        [Description(SemesterHelp)] string? semester = null,
        [Description("How many announcements. Default 10, max 30.")] int limit = 10,
        CancellationToken ct = default) => ToolRunner.Run(async () =>
    {
        if (!CourseIdRegex().IsMatch(courseId ?? string.Empty))
        {
            throw new GradesPlusException("courseId must be an 8-digit course number like 01234568 (see grp_list_courses).");
        }

        var sem = Semester.Normalize(semester, time.Now.DateTime);
        var html = await gr.GetPageAsync($"{courseId}/{sem}/", ct);
        return GradesPlusParser.ParseAnnouncements(html)
            .Take(Math.Clamp(limit, 1, 30))
            .Select(a => new AnnouncementItem(
                Title: a.Title,
                Posted: time.FromLocal(a.Posted),
                Updated: time.FromLocal(a.Updated),
                Message: a.Body.Length <= 1200 ? a.Body : a.Body[..1200] + "…"))
            .ToList();
    });

    [GeneratedRegex(@"^\d{8}$")]
    private static partial Regex CourseIdRegex();

    internal sealed record RegisteredCourse(string CourseId, string Name, string Semester);

    internal sealed record HomeworkItem(
        string CourseId,
        string Course,
        string Title,
        string? Due,
        IReadOnlyList<string>? Files,
        int? ClassmatesDone);

    internal sealed record ExamItem(
        string CourseId,
        string Course,
        string Moed,
        string? Date,
        string? GradesDueBy,
        string? GradesPublished);

    internal sealed record CourseComponents(string CourseId, string Course, List<ComponentGrade> Grades);

    internal sealed record ComponentGrade(string Item, string? Grade, string? CourseAverage);

    internal sealed record AnnouncementItem(string Title, string? Posted, string? Updated, string Message);
}