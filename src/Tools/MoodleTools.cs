using System.ComponentModel;
using System.Text.Json.Nodes;

using ModelContextProtocol.Server;

using TechnionMcp.Moodle;

using static TechnionMcp.Moodle.MoodleClient;

namespace TechnionMcp.Tools;

/// <summary>Read-only tools over the student's own Moodle data. None of them change anything on the site.</summary>
[McpServerToolType]
public sealed class MoodleTools(MoodleClient moodle, CalendarFeedClient feed, TimeFormat time)
{
    private const long Day = 86_400;

    /// <summary>Moodle's limit for core_calendar_get_action_events_by_timesort: limitnum must be 1 to 50.</summary>
    private const int EventsPerPage = 50;

    private const int MaxEventPages = 4;

    [McpServerTool(Name = "moodle_get_profile", ReadOnly = true, OpenWorld = false)]
    [Description("Who the Moodle token belongs to and which Moodle site it is. Use it to check the connection works.")]
    public Task<string> GetProfile(CancellationToken ct) => Run(async () =>
    {
        var info = await moodle.CallAsync("core_webservice_get_site_info", ct: ct);
        return new Profile(
            Site: Json.Str(info?["sitename"]),
            SiteUrl: Json.Str(info?["siteurl"]),
            MoodleVersion: Json.Str(info?["release"]),
            UserId: Json.Int(info?["userid"]),
            FullName: Json.Str(info?["fullname"]),
            Username: Json.Str(info?["username"]),
            Language: Json.Str(info?["lang"]));
    });

    [McpServerTool(Name = "moodle_list_courses", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the courses the student is enrolled in, with ids to pass to the other tools. By default only current courses.")]
    public Task<string> ListCourses(
        [Description("Include courses whose end date has passed.")] bool includePast = false,
        CancellationToken ct = default) => Run(async () =>
    {
        var userId = await moodle.GetUserIdAsync(ct);
        var courses = await moodle.CallAsync("core_enrol_get_users_courses", [Arg("userid", userId)], ct);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        return Json.Items(courses)
            .Where(c => !Json.Bool(c["hidden"]))
            .Where(c => includePast || EndsAfter(Json.Long(c["enddate"]), now))
            .OrderByDescending(c => Json.Long(c["lastaccess"]) ?? 0)
            .Select(c => new EnrolledCourse(
                Id: Json.Int(c["id"]),
                ShortName: Json.Str(c["shortname"]),
                FullName: Json.Str(c["fullname"]),
                Starts: time.FromUnix(Json.Long(c["startdate"])),
                Ends: time.FromUnix(Json.Long(c["enddate"])),
                ProgressPercent: Json.Long(c["progress"]),
                LastAccess: time.FromUnix(Json.Long(c["lastaccess"]))))
            .ToList();
    });

    [McpServerTool(Name = "moodle_get_upcoming_deadlines", ReadOnly = true, OpenWorld = false)]
    [Description("Upcoming things the student has to do (assignment due dates, quizzes closing, etc.), soonest first, across all courses. Same as Moodle's Timeline block.")]
    public Task<string> GetUpcomingDeadlines(
        [Description("How many days ahead to look. Default 14, max 120.")] int days = 14,
        CancellationToken ct = default) => Run<object>(async () =>
    {
        days = Math.Clamp(days, 1, 120);
        var from = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var to = from + (days * Day);

        if (!moodle.HasToken && feed.IsConfigured)
        {
            return await FeedWindow(from, to, ct);
        }

        var (events, truncated) = await ActionEvents(from, to, ct);
        var list = events.Select(e => new Deadline(
            Name: Json.Str(e["activityname"]) ?? Json.Str(e["name"]),
            What: Json.Str(e["name"]),
            Course: Json.Str(e["course"]?["fullname"]),
            CourseId: Json.Int(e["course"]?["id"]),
            Type: Json.Str(e["modulename"]),
            Due: time.FromUnix(Json.Long(e["timesort"])),
            Overdue: Json.Bool(e["overdue"]) ? true : (bool?)null,
            ActionNeeded: Json.Str(e["action"]?["name"]),
            Url: Json.Str(e["url"]))).ToList();

        return truncated
            ? new DeadlineList(Events: list, Truncated: true, Note: $"Only the first {list.Count} items are listed. Ask for fewer days to see the rest.")
            : (object)list;
    });

    [McpServerTool(Name = "moodle_get_calendar_events", ReadOnly = true, OpenWorld = false)]
    [Description("Calendar events (course, group, site and personal events) in a time window. Uses the iCal export if no token is configured.")]
    public Task<string> GetCalendarEvents(
        [Description("Days ahead to include. Default 14, max 180.")] int daysAhead = 14,
        [Description("Days back to include. Default 0, max 180.")] int daysBack = 0,
        CancellationToken ct = default) => Run<object>(async () =>
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var from = now - (Math.Clamp(daysBack, 0, 180) * Day);
        var to = now + (Math.Clamp(daysAhead, 0, 180) * Day);

        if (!moodle.HasToken && feed.IsConfigured)
        {
            return await FeedWindow(from, to, ct);
        }

        var result = await moodle.CallAsync(
            "core_calendar_get_calendar_events",
            [
                Arg("options[userevents]", 1),
                Arg("options[siteevents]", 1),
                Arg("options[timestart]", from),
                Arg("options[timeend]", to),
            ],
            ct);

        return Json.Items(result?["events"])
            .OrderBy(e => Json.Long(e["timestart"]))
            .Select(e => new CalendarEvent(
                Name: Json.Str(e["name"]),
                CourseId: Json.Int(e["courseid"]) is int c && c > 1 ? c : (int?)null,
                Type: Json.Str(e["eventtype"]),
                Activity: Json.Str(e["modulename"]),
                Starts: time.FromUnix(Json.Long(e["timestart"])),
                DurationMinutes: Json.Long(e["timeduration"]) is long d && d > 0 ? d / 60 : (long?)null,
                Description: TimeFormat.PlainText(Json.Str(e["description"]), 300))).ToList();
    });

    [McpServerTool(Name = "moodle_list_assignments", ReadOnly = true, OpenWorld = false)]
    [Description("Assignments with due dates and instructions, for one course or all courses. Use moodle_get_assignment_status for whether one is submitted and graded.")]
    public Task<string> ListAssignments(
        [Description("Course id from moodle_list_courses. Leave empty for all courses.")] int? courseId = null,
        [Description("Only assignments that are still due (or have no due date). Default true.")] bool onlyUpcoming = true,
        CancellationToken ct = default) => Run(async () =>
    {
        var args = courseId is int id ? ArrayArg("courseids", [id]) : [];
        var result = await moodle.CallAsync("mod_assign_get_assignments", args, ct);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        return Json.Items(result?["courses"])
            .SelectMany(course => Json.Items(course["assignments"]).Select(a => (course, a)))
            .Where(x => !onlyUpcoming || EndsAfter(Json.Long(x.a["duedate"]), now))
            .OrderBy(x => Json.Long(x.a["duedate"]) is long d && d > 0 ? d : long.MaxValue)
            .Select(x => new Assignment(
                AssignmentId: Json.Int(x.a["id"]),
                Name: Json.Str(x.a["name"]),
                Course: Json.Str(x.course["fullname"]),
                CourseId: Json.Int(x.course["id"]),
                Opens: time.FromUnix(Json.Long(x.a["allowsubmissionsfromdate"])),
                Due: time.FromUnix(Json.Long(x.a["duedate"])),
                Cutoff: time.FromUnix(Json.Long(x.a["cutoffdate"])),
                Instructions: TimeFormat.PlainText(Json.Str(x.a["intro"]), 500),
                AttachedFiles: Json.Items(x.a["introattachments"]).Select(f => Json.Str(f["filename"])).ToList() is { Count: > 0 } files ? files : null)).ToList();
    });

    [McpServerTool(Name = "moodle_get_assignment_status", ReadOnly = true, OpenWorld = false)]
    [Description("Whether the student submitted an assignment, its grading status, and the grade and feedback if released.")]
    public Task<string> GetAssignmentStatus(
        [Description("assignmentId from moodle_list_assignments (not the course module id).")] int assignmentId,
        CancellationToken ct = default) => Run(async () =>
    {
        var s = await moodle.CallAsync("mod_assign_get_submission_status", [Arg("assignid", assignmentId)], ct);
        var attempt = s?["lastattempt"];
        var submission = attempt?["submission"] ?? attempt?["teamsubmission"];
        var feedback = s?["feedback"];

        return new AssignmentStatus(
            SubmissionStatus: Json.Str(submission?["status"]),   // new, draft, submitted, reopened
            LastChanged: time.FromUnix(Json.Long(submission?["timemodified"])),
            GradingStatus: Json.Str(attempt?["gradingstatus"]),  // notgraded, graded, released...
            CanEdit: attempt is null ? (bool?)null : Json.Bool(attempt["canedit"]),
            Grade: TimeFormat.PlainText(Json.Str(feedback?["gradefordisplay"]), 100),
            GradedOn: time.FromUnix(Json.Long(feedback?["gradeddate"])),
            FeedbackComments: Json.Items(feedback?["plugins"])
                .Where(p => Json.Str(p["type"]) == "comments")
                .SelectMany(p => Json.Items(p["editorfields"]))
                .Select(f => TimeFormat.PlainText(Json.Str(f["text"]), 1500))
                .FirstOrDefault(t => t is not null));
    });

    [McpServerTool(Name = "moodle_get_course_contents", ReadOnly = true, OpenWorld = false)]
    [Description("A course's sections and activities: lectures, tutorials, files, links, assignments and quizzes, with file names and dates.")]
    public Task<string> GetCourseContents(
        [Description("Course id from moodle_list_courses.")] int courseId,
        CancellationToken ct = default) => Run(async () =>
    {
        var sections = await moodle.CallAsync("core_course_get_contents", [Arg("courseid", courseId)], ct);
        return Json.Items(sections)
            .Where(s => Json.Long(s["visible"]) is null or 1)
            .Select(s => new CourseSection(
                Section: Json.Str(s["name"]),
                Summary: TimeFormat.PlainText(Json.Str(s["summary"]), 200),
                Items: Json.Items(s["modules"])
                    .Where(m => Json.Long(m["uservisible"]) is null or 1)
                    .Select(m => new CourseActivity(
                        Id: Json.Int(m["id"]),
                        Name: Json.Str(m["name"]),
                        Type: Json.Str(m["modname"]),
                        Url: Json.Str(m["url"]),
                        Files: Json.Items(m["contents"]).Where(f => Json.Str(f["type"]) == "file").Select(f => new CourseFile(Name: Json.Str(f["filename"]), SizeKb: Json.Long(f["filesize"]) is long b ? (b + 1023) / 1024 : (long?)null, Modified: time.FromUnix(Json.Long(f["timemodified"])))).ToList() is { Count: > 0 } files ? files : null)).ToList())).ToList();
    });

    [McpServerTool(Name = "moodle_get_grades", ReadOnly = true, OpenWorld = false)]
    [Description("Grades. Without a course id: the course total for every course. With a course id: each graded item in that course with grade, range and feedback.")]
    public Task<string> GetGrades(
        [Description("Course id from moodle_list_courses. Leave empty for course totals across all courses.")] int? courseId = null,
        CancellationToken ct = default) => Run<object>(async () =>
    {
        var userId = await moodle.GetUserIdAsync(ct);

        if (courseId is not int id)
        {
            var overview = await moodle.CallAsync("gradereport_overview_get_course_grades", [Arg("userid", userId)], ct);
            var courses = await moodle.CallAsync("core_enrol_get_users_courses", [Arg("userid", userId)], ct);
            var names = Json.Items(courses).ToDictionary(c => Json.Int(c["id"]) ?? 0, c => Json.Str(c["fullname"]));
            return Json.Items(overview?["grades"]).Select(g => new CourseTotal(
                CourseId: Json.Int(g["courseid"]),
                Course: names.GetValueOrDefault(Json.Int(g["courseid"]) ?? 0),
                Grade: Json.Str(g["grade"]),
                Rank: Json.Str(g["rank"]))).ToList();
        }

        var report = await moodle.CallAsync("gradereport_user_get_grade_items", [Arg("courseid", id), Arg("userid", userId)], ct);
        var user = Json.Items(report?["usergrades"]).FirstOrDefault();
        return Json.Items(user?["gradeitems"]).Select(i => new GradedItem(
            Item: Json.Str(i["itemname"]) ?? (Json.Str(i["itemtype"]) == "course" ? "Course total" : null),
            Type: Json.Str(i["itemmodule"]) ?? Json.Str(i["itemtype"]),
            Grade: Json.Str(i["gradeformatted"]),
            Percentage: Json.Str(i["percentageformatted"]),
            Range: Json.Str(i["rangeformatted"]),
            Weight: Json.Str(i["weightformatted"]),
            GradedOn: time.FromUnix(Json.Long(i["gradedategraded"])),
            Feedback: TimeFormat.PlainText(Json.Str(i["feedback"]), 800))).ToList();
    });

    [McpServerTool(Name = "moodle_get_course_announcements", ReadOnly = true, OpenWorld = false)]
    [Description("Latest posts in a course's Announcements forum (staff news such as room changes, deadline extensions and exam info).")]
    public Task<string> GetCourseAnnouncements(
        [Description("Course id from moodle_list_courses.")] int courseId,
        [Description("How many posts. Default 5, max 25.")] int count = 5,
        CancellationToken ct = default) => Run<object>(async () =>
    {
        var forums = await moodle.CallAsync("mod_forum_get_forums_by_courses", ArrayArg("courseids", [courseId]), ct);
        var news = Json.Items(forums).FirstOrDefault(f => Json.Str(f["type"]) == "news");
        if (news is null)
        {
            return new ForumNote("This course has no Announcements forum.");
        }

        var discussions = await moodle.CallAsync(
            "mod_forum_get_forum_discussions",
            [
                Arg("forumid", Json.Int(news["id"]) ?? 0),
                Arg("page", 0),
                Arg("perpage", Math.Clamp(count, 1, 25)),
            ],
            ct);

        return Json.Items(discussions?["discussions"]).Select(d => new ForumPost(
            Subject: Json.Str(d["subject"]) ?? Json.Str(d["name"]),
            Author: Json.Str(d["userfullname"]),
            Posted: time.FromUnix(Json.Long(d["created"])),
            Pinned: Json.Bool(d["pinned"]) ? true : (bool?)null,
            Message: TimeFormat.PlainText(Json.Str(d["message"]), 1200))).ToList();
    });

    /// <summary>True when a Moodle timestamp is "not set" (0) or not yet past.</summary>
    private static bool EndsAfter(long? timestamp, long now) => (timestamp ?? 0) is 0 || timestamp >= now;

    private static Task<string> Run<T>(Func<Task<T>> body) => ToolRunner.Run(body);

    /// <summary>
    /// Moodle returns at most <see cref="EventsPerPage"/> action events per call, so this pages with aftereventid,
    /// up to <see cref="MaxEventPages"/> pages. Truncated is true when the last page was full and more may follow.
    /// </summary>
    private async Task<(List<JsonNode> Events, bool Truncated)> ActionEvents(long from, long to, CancellationToken ct)
    {
        var events = new List<JsonNode>();
        int? after = null;
        for (var page = 0; page < MaxEventPages; page++)
        {
            List<KeyValuePair<string, string>> args =
            [
                Arg("timesortfrom", from),
                Arg("timesortto", to),
                Arg("limitnum", EventsPerPage),
            ];
            if (after is int id)
            {
                args.Add(Arg("aftereventid", id));
            }

            var result = await moodle.CallAsync("core_calendar_get_action_events_by_timesort", args, ct);
            var batch = Json.Items(result?["events"]).ToList();
            events.AddRange(batch);
            after = batch.Count < EventsPerPage ? null : Json.Int(batch[^1]["id"]);
            if (after is null)
            {
                return (events, false);
            }
        }

        return (events, true);
    }

    private async Task<object> FeedWindow(long from, long to, CancellationToken ct)
    {
        var events = await feed.GetEventsAsync(ct);
        var start = DateTimeOffset.FromUnixTimeSeconds(from);
        var end = DateTimeOffset.FromUnixTimeSeconds(to);
        return events
            .Where(e => e.Start is { } s && s >= start && s <= end)
            .OrderBy(e => e.Start)
            .Select(e => new FeedEvent(
                Name: e.Summary,
                Course: e.Course,
                Starts: time.FromUtc(e.Start),
                Ends: e.End == e.Start ? null : time.FromUtc(e.End),
                Description: e.Description,
                Source: "calendar export")).ToList();
    }

    internal sealed record Profile(
        string? Site,
        string? SiteUrl,
        string? MoodleVersion,
        int? UserId,
        string? FullName,
        string? Username,
        string? Language);

    internal sealed record EnrolledCourse(
        int? Id,
        string? ShortName,
        string? FullName,
        string? Starts,
        string? Ends,
        long? ProgressPercent,
        string? LastAccess);

    internal sealed record Deadline(
        string? Name,
        string? What,
        string? Course,
        int? CourseId,
        string? Type,
        string? Due,
        bool? Overdue,
        string? ActionNeeded,
        string? Url);

    internal sealed record DeadlineList(List<Deadline> Events, bool Truncated, string Note);

    internal sealed record CalendarEvent(
        string? Name,
        int? CourseId,
        string? Type,
        string? Activity,
        string? Starts,
        long? DurationMinutes,
        string? Description);

    internal sealed record Assignment(
        int? AssignmentId,
        string? Name,
        string? Course,
        int? CourseId,
        string? Opens,
        string? Due,
        string? Cutoff,
        string? Instructions,
        List<string?>? AttachedFiles);

    internal sealed record AssignmentStatus(
        string? SubmissionStatus,
        string? LastChanged,
        string? GradingStatus,
        bool? CanEdit,
        string? Grade,
        string? GradedOn,
        string? FeedbackComments);

    internal sealed record CourseSection(string? Section, string? Summary, List<CourseActivity> Items);

    internal sealed record CourseActivity(int? Id, string? Name, string? Type, string? Url, List<CourseFile>? Files);

    internal sealed record CourseFile(string? Name, long? SizeKb, string? Modified);

    internal sealed record CourseTotal(int? CourseId, string? Course, string? Grade, string? Rank);

    internal sealed record GradedItem(
        string? Item,
        string? Type,
        string? Grade,
        string? Percentage,
        string? Range,
        string? Weight,
        string? GradedOn,
        string? Feedback);

    internal sealed record ForumNote(string Message);

    internal sealed record ForumPost(string? Subject, string? Author, string? Posted, bool? Pinned, string? Message);

    internal sealed record FeedEvent(string Name, string? Course, string? Starts, string? Ends, string? Description, string Source);
}