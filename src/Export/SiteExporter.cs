using System.Globalization;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Options;

using TechnionMcp.GradesPlus;
using TechnionMcp.Moodle;
using TechnionMcp.Tools;

namespace TechnionMcp.Export;

/// <summary>
/// Reads deadlines, assignments, submission status, exams and announcements from Moodle and GR++ through the same
/// tools Claude calls, so the export has the tools' names and fields. It leaves grades out.
/// </summary>
public sealed class SiteExporter(MoodleTools moodle, GradesPlusTools gr, IOptions<MoodleOptions> moodleOptions, IOptions<GradesPlusOptions> grOptions, TimeFormat time)
{
    public const string MoodleName = "Moodle";
    public const string GradesPlusName = "GR++";

    private const int DeadlineDays = 30;
    private const int AnnouncementsPerCourse = 5;

    /// <summary>Assignments that were due longer ago than this are left out.</summary>
    private static readonly TimeSpan KeepPastAssignments = TimeSpan.FromDays(14);

    public async Task<Snapshot> ReadAsync(CancellationToken ct = default)
    {
        var startedAt = time.FromUtc(DateTimeOffset.UtcNow)!;
        var hasMoodle = !string.IsNullOrWhiteSpace(moodleOptions.Value.Token) || !string.IsNullOrWhiteSpace(moodleOptions.Value.CalendarExportUrl);

        // The sites don't depend on each other, so read them side by side.
        var sources = await Task.WhenAll(
            ReadSourceAsync(MoodleName, hasMoodle, sections => ReadMoodleAsync(sections, ct), ct),
            ReadSourceAsync(GradesPlusName, grOptions.Value.IsConfigured, sections => ReadGradesPlusAsync(sections, ct), ct));
        return new Snapshot(startedAt, sources);
    }

    /// <summary>Runs one site's reader and turns what it collected into a status. A reader returns an error only when it gave up at the first call.</summary>
    private static async Task<SourceExport> ReadSourceAsync(string name, bool configured, Func<List<ExportSection>, Task<string?>> read, CancellationToken ct)
    {
        if (!configured)
        {
            return new SourceExport(name, SourceStatus.NotConfigured, null, []);
        }

        var sections = new List<ExportSection>();
        try
        {
            if (await read(sections) is { } error)
            {
                return new SourceExport(name, SourceStatus.Failed, error, []);
            }

            return new SourceExport(name, sections.Any(s => HasError(s.Data)) ? SourceStatus.Partial : SourceStatus.Ok, null, sections);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Only the type: an unexpected exception's message could carry a URL with a session in it.
            var message = $"Unexpected {ex.GetType().Name} while reading {name}.";
            return new SourceExport(name, sections.Count == 0 ? SourceStatus.Failed : SourceStatus.Partial, message, sections);
        }
    }

    private static async Task<JsonNode> Parse(Task<string> tool) => JsonNode.Parse(await tool) ?? new JsonObject();

    /// <summary>The message of a tool that failed (see <see cref="ToolRunner"/>), or null when it worked.</summary>
    private static string? ErrorOf(JsonNode data) => data is JsonObject o ? Json.Str(o["error"]) : null;

    private static bool HasError(JsonNode? data) => data switch
    {
        JsonObject o => o.ContainsKey("error") || o.Any(p => HasError(p.Value)),
        JsonArray a => a.Any(HasError),
        _ => false,
    };

    private static bool IsRecent(JsonNode assignment) =>
        Json.Str(assignment["due"]) is not { } due || DateTimeOffset.Parse(due, CultureInfo.InvariantCulture) >= DateTimeOffset.UtcNow - KeepPastAssignments;

    /// <summary>
    /// Moodle lists a daily event, like a standing Zoom link, once per day. This keeps the soonest one and puts the
    /// last date in "repeatsUntil". Only events with the same text and the same link count as repeats.
    /// </summary>
    private static void FoldRepeats(JsonNode deadlines)
    {
        // A long list comes as { events, truncated }.
        if ((deadlines as JsonArray ?? deadlines["events"]) is not JsonArray events)
        {
            return;
        }

        foreach (var repeats in events.OfType<JsonObject>().Where(e => e["url"] is not null).GroupBy(e => (Json.Str(e["what"]), Json.Str(e["url"]))).Where(g => g.Count() > 1).ToList())
        {
            repeats.First()["repeatsUntil"] = repeats.Last()["due"]?.DeepClone();
            foreach (var repeat in repeats.Skip(1))
            {
                events.Remove(repeat);
            }
        }
    }

    /// <summary>Reads one list per course, and keeps the course's id and name next to it.</summary>
    private static async Task<JsonArray> PerCourseAsync(JsonNode courses, string nameField, Func<JsonNode, Task<string>> read)
    {
        var result = new JsonArray();
        foreach (var course in Json.Items(courses))
        {
            // Typed as JsonNode: the generic JsonArray.Add<T> needs reflection, which Native AOT doesn't have.
            JsonNode entry = new JsonObject
            {
                ["courseId"] = (course["id"] ?? course["courseId"])?.DeepClone(),
                ["course"] = course[nameField]?.DeepClone(),
                ["announcements"] = await Parse(read(course)),
            };
            result.Add(entry);
        }

        return result;
    }

    private async Task<string?> ReadMoodleAsync(List<ExportSection> sections, CancellationToken ct)
    {
        // Works with the token or with only the calendar feed. If it fails, the other calls would only time out one by one.
        var deadlines = await Parse(moodle.GetUpcomingDeadlines(DeadlineDays, ct));
        if (ErrorOf(deadlines) is { } error)
        {
            return error;
        }

        FoldRepeats(deadlines);
        sections.Add(new("moodle_get_upcoming_deadlines", deadlines));
        if (string.IsNullOrWhiteSpace(moodleOptions.Value.Token))
        {
            return null;
        }

        var courses = await Parse(moodle.ListCourses(ct: ct));
        sections.Add(new("moodle_list_courses", courses));
        sections.Add(new("moodle_list_assignments", await ReadAssignmentsAsync(ct)));
        sections.Add(new("moodle_get_course_announcements", await PerCourseAsync(courses, "fullName", c => moodle.GetCourseAnnouncements(Json.Int(c["id"]) ?? 0, AnnouncementsPerCourse, ct))));
        return null;
    }

    /// <summary>Recent and coming assignments, each with what moodle_get_assignment_status says in "submission".</summary>
    private async Task<JsonNode> ReadAssignmentsAsync(CancellationToken ct)
    {
        var all = await Parse(moodle.ListAssignments(onlyUpcoming: false, ct: ct));
        if (ErrorOf(all) is not null)
        {
            return all;
        }

        var result = new JsonArray();
        foreach (var assignment in Json.Items(all).Where(IsRecent))
        {
            var copy = assignment.DeepClone();
            copy["submission"] = await Parse(moodle.GetAssignmentStatus(Json.Int(assignment["assignmentId"]) ?? 0, ct));
            result.Add(copy);
        }

        return result;
    }

    private async Task<string?> ReadGradesPlusAsync(List<ExportSection> sections, CancellationToken ct)
    {
        var courses = await Parse(gr.ListCourses(ct: ct));
        if (ErrorOf(courses) is { } error)
        {
            return error;
        }

        sections.Add(new("grp_list_courses", courses));
        sections.Add(new("grp_get_homeworks", await Parse(gr.GetHomeworks(includePast: true, ct: ct))));
        sections.Add(new("grp_get_exams", await Parse(gr.GetExams(ct: ct))));
        sections.Add(new("grp_get_announcements", await PerCourseAsync(courses, "name", c => gr.GetAnnouncements(Json.Str(c["courseId"]) ?? string.Empty, limit: AnnouncementsPerCourse, ct: ct))));
        return null;
    }
}