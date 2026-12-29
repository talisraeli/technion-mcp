using System.ComponentModel;
using System.Text.RegularExpressions;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using TechnionMcp.Grades;
using TechnionMcp.Moodle;

namespace TechnionMcp.Tools;

/// <summary>Read-only tools over the student's own grades on the Technion grades site (grades.technion.ac.il). They only read pages.</summary>
[McpServerToolType]
public sealed partial class GradesTools(GradesClient grades, TimeFormat time)
{
    private const string SemesterHelp = "Semester code: year + 01 winter, 02 spring, 03 summer (e.g. 202503 = summer 2025/26). Default: all semesters, newest first.";

    [McpServerTool(Name = "grades_list_courses", ReadOnly = true, OpenWorld = false)]
    [Description("Technion grades site (grades.technion.ac.il): the courses the student has grades pages for, newest semester first, with the 8-digit course numbers the other grades_ tools need.")]
    public Task<string> ListCourses(
        [Description(SemesterHelp)] string? semester = null,
        CancellationToken ct = default) => ToolRunner.Run(async () =>
    {
        var sem = GradesSemester.Normalize(semester);
        return (await LoadCoursesAsync(sem, ct))
            .Select(c => new SiteCourse(CourseId: c.CourseId, Name: c.Name, Group: c.Group, Semester: c.Semester))
            .ToList();
    });

    [McpServerTool(Name = "grades_get_course_grades", ReadOnly = true, OpenWorld = false)]
    [Description("Technion grades site: every grade item of one course (final grade, exam moed A/B, homework, ...) with exam dates, grade publication dates and whether a scan of the exam exists. Defaults to the newest semester in which the student took the course.")]
    public Task<string> GetCourseGrades(
        [Description("8-digit course number from grades_list_courses, e.g. 01234567.")] string courseId,
        [Description(SemesterHelp)] string? semester = null,
        CancellationToken ct = default) => ToolRunner.Run(async () =>
    {
        if (!CourseIdRegex().IsMatch(courseId ?? string.Empty))
        {
            throw new GradesException("courseId must be an 8-digit course number like 01234567 (see grades_list_courses).");
        }

        var sem = GradesSemester.Normalize(semester);
        var course = (await LoadCoursesAsync(sem, ct)).FirstOrDefault(c => c.CourseId == courseId)
            ?? throw new GradesException($"Course {courseId} isn't in the grades list{(sem is null ? string.Empty : " for semester " + sem)}. See grades_list_courses.");

        var items = GradesParser.ParseCourseGrades(await grades.GetPageAsync($"content.aspx?cID={course.InternalId}", ct));
        return new CourseReport(
            CourseId: course.CourseId,
            Name: course.Name,
            Semester: course.Semester,
            Items: items.Select(i => new ReportItem(
                Task: i.Task,
                Category: i.Category,
                Grade: i.Grade,
                ExamDate: time.FromLocal(i.ExamDate)?[..10],
                GradePublished: time.FromLocal(i.Published)?[..10],
                Scan: i.HasScan,
                ScanDate: time.FromLocal(i.ScanDate)?[..10],
                Calculated: i.Calculated)).ToList());
    });

    [McpServerTool(Name = "grades_get_semester_grades", ReadOnly = true, OpenWorld = false)]
    [Description("Technion grades site: the final grade of every course in one semester (defaults to the newest semester on the site). A null finalGrade means it isn't published yet.")]
    public Task<string> GetSemesterGrades(
        [Description(SemesterHelp)] string? semester = null,
        CancellationToken ct = default) => ToolRunner.Run(async () =>
    {
        var sem = GradesSemester.Normalize(semester);
        var all = await LoadCoursesAsync(sem, ct);
        var target = sem ?? all.FirstOrDefault()?.Semester;
        var courses = all.Where(c => c.Semester == target).ToList();

        var finals = await Task.WhenAll(courses.Select(async c =>
        {
            var items = GradesParser.ParseCourseGrades(await grades.GetPageAsync($"content.aspx?cID={c.InternalId}", ct));
            return items.FirstOrDefault(i => i.Category == "Finals")?.Grade;
        }));

        return courses.Select((c, i) => new CourseFinal(CourseId: c.CourseId, Name: c.Name, Semester: c.Semester, FinalGrade: finals[i])).ToList();
    });

    [McpServerTool(Name = "grades_get_histogram", ReadOnly = true, OpenWorld = false)]
    [Description("Technion grades site: the grade histogram of one grade item (e.g. a final exam moed): the class statistics (students, pass/fail, min, max, average, median, standard deviation, quartiles) plus the student's own grade and the histogram chart image. Defaults to the newest semester and to the first item that has a histogram.")]
    public async Task<CallToolResult> GetHistogram(
        [Description("8-digit course number from grades_list_courses, e.g. 01234567.")] string courseId,
        [Description("Grade item name or category as grades_get_course_grades lists it, e.g. \"Final A\". Case, spaces and underscores don't matter. Default: the first item that has a histogram.")] string? task = null,
        [Description(SemesterHelp)] string? semester = null,
        CancellationToken ct = default)
    {
        try
        {
            if (!CourseIdRegex().IsMatch(courseId ?? string.Empty))
            {
                throw new GradesException("courseId must be an 8-digit course number like 01234567 (see grades_list_courses).");
            }

            var sem = GradesSemester.Normalize(semester);
            var course = (await LoadCoursesAsync(sem, ct)).FirstOrDefault(c => c.CourseId == courseId)
                ?? throw new GradesException($"Course {courseId} isn't in the grades list{(sem is null ? string.Empty : " for semester " + sem)}. See grades_list_courses.");

            var withChart = GradesParser.ParseCourseGrades(await grades.GetPageAsync($"content.aspx?cID={course.InternalId}", ct))
                .Where(i => i.HistogramId is not null)
                .ToList();
            var item = task is null
                ? withChart.FirstOrDefault()
                : withChart.FirstOrDefault(i => Key(i.Task) == Key(task) || Key(i.Category) == Key(task));
            if (item is null)
            {
                throw new GradesException(task is null
                    ? $"Course {courseId} has no grade item with a histogram."
                    : $"No histogram for \"{task}\" in course {courseId}. Items with one: {(withChart.Count == 0 ? "none" : string.Join(", ", withChart.Select(i => i.Task)))}.");
            }

            var histogram = GradesParser.ParseHistogram(await grades.GetPageAsync($"chart.aspx?tID={item.HistogramId}", ct))
                ?? throw new GradesException($"The site has no statistics for \"{item.Task}\" yet.");

            string? imageError = null;
            GradesFile? image = null;
            if (histogram.ImagePath is { } path)
            {
                try
                {
                    image = await grades.GetFileAsync(path, ct);
                    if (!image.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    {
                        image = null;
                        imageError = "The site didn't return an image.";
                    }
                }
                catch (GradesException ex)
                {
                    imageError = ex.Message;
                }
            }
            else
            {
                imageError = "The page has no chart image.";
            }

            var text = Json.Write(new HistogramReport(
                CourseId: course.CourseId,
                Name: course.Name,
                Semester: course.Semester,
                Task: item.Task,
                Category: item.Category,
                YourGrade: item.Grade,
                Statistics: histogram.Statistics,
                ImageError: imageError));

            var content = new List<ContentBlock> { new TextContentBlock { Text = text } };
            if (image is not null)
            {
                content.Add(ImageContentBlock.FromBytes(image.Content, image.ContentType));
            }

            return new CallToolResult { Content = content };
        }
        catch (Exception ex) when (ex is GradesException or HttpRequestException or TaskCanceledException)
        {
            var message = ex is GradesException ? ex.Message : ex is HttpRequestException ? $"Couldn't reach the site: {ex.Message}" : "The site took too long to answer.";
            return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = message }] };
        }
    }

    private static string Key(string text) => text.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

    [GeneratedRegex(@"^\d{8}$")]
    private static partial Regex CourseIdRegex();

    private async Task<IReadOnlyList<GradesCourse>> LoadCoursesAsync(string? semester, CancellationToken ct)
    {
        var courses = GradesParser.ParseCourses(await grades.GetPageAsync("index.aspx", ct));
        return semester is null ? courses : courses.Where(c => c.Semester == semester).ToList();
    }

    internal sealed record SiteCourse(string CourseId, string Name, string Group, string Semester);

    internal sealed record CourseReport(string CourseId, string Name, string Semester, List<ReportItem> Items);

    internal sealed record ReportItem(
        string Task,
        string Category,
        string? Grade,
        string? ExamDate,
        string? GradePublished,
        bool Scan,
        string? ScanDate,
        bool Calculated);

    internal sealed record CourseFinal(string CourseId, string Name, string Semester, string? FinalGrade);

    internal sealed record HistogramReport(
        string CourseId,
        string Name,
        string Semester,
        string Task,
        string Category,
        string? YourGrade,
        GradeStatistics Statistics,
        string? ImageError);
}