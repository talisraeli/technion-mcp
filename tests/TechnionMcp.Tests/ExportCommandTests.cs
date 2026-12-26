using System.Net;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using TechnionMcp.Export;

namespace TechnionMcp.Tests;

public sealed class ExportCommandTests
{
    private const string PageId = "0123456789abcdef0123456789abcdef";
    private const string MoodleToken = "moodle-secret-token";
    private const string Password = "s3cret-pw";
    private const string NotionToken = "notion-secret-token";
    private const string GrSession = "grsession1";

    private static readonly string[] Secrets = [MoodleToken, Password, NotionToken, GrSession, "COOKIE"];

    [Test]
    public async Task Export_SavesBothSitesToTheNotionPage_UnderTheToolNames()
    {
        var web = new FakeWeb();

        var run = await RunAsync(web);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.Complete), run.Error);
        var request = web.NotionRequests.Single();
        Assert.That(request.Path, Is.EqualTo($"/v1/pages/{PageId}/markdown"));
        Assert.That(request.Authorization, Is.EqualTo("Bearer " + NotionToken));
        Assert.That(request.Version, Is.EqualTo("2026-12-01"));
        Assert.That(request.Body["type"]!.GetValue<string>(), Is.EqualTo("replace_content"));
        Assert.That(request.Body["replace_content"]!["allow_deleting_content"]!.GetValue<bool>(), Is.False);

        var blocks = Blocks(request.Markdown);
        Assert.That(blocks.Keys, Is.EqualTo(new[]
        {
            "export_status",
            "moodle_get_upcoming_deadlines", "moodle_list_courses", "moodle_list_assignments", "moodle_get_course_announcements",
            "grp_list_courses", "grp_get_homeworks", "grp_get_exams", "grp_get_announcements"
        }));
        Assert.That(blocks["export_status"]["Moodle"]!["status"]!.GetValue<string>(), Is.EqualTo("ok"));
        Assert.That(blocks["export_status"]["GR++"]!["status"]!.GetValue<string>(), Is.EqualTo("ok"));
        Assert.That(DateTimeOffset.Parse(blocks["export_status"]["exportedAt"]!.GetValue<string>()), Is.EqualTo(DateTimeOffset.UtcNow).Within(TimeSpan.FromMinutes(1)));
        Assert.That(blocks["grp_get_homeworks"].AsArray(), Has.Count.EqualTo(7));
        Assert.That(blocks["grp_get_exams"].AsArray(), Has.Count.EqualTo(4));
        Assert.That(blocks["grp_get_announcements"][0]!["courseId"]!.GetValue<string>(), Is.EqualTo("02340218"));
        Assert.That(blocks["grp_get_announcements"][0]!["announcements"]!.AsArray(), Has.Count.EqualTo(3));
        Assert.That(blocks["moodle_get_course_announcements"][0]!["course"]!.GetValue<string>(), Is.EqualTo("קורס לדוגמה"));
    }

    [Test]
    public async Task Export_AddsTheSubmissionStatus_AndDropsAssignmentsDueLongAgo()
    {
        var web = new FakeWeb();

        await RunAsync(web);

        var assignments = Blocks(web.NotionRequests.Single().Markdown)["moodle_list_assignments"].AsArray();
        Assert.That(assignments.Select(a => a!["name"]!.GetValue<string>()), Is.EqualTo(new[] { "Last week", "Next week", "No date" }));
        Assert.That(assignments[0]!["submission"]!["submissionStatus"]!.GetValue<string>(), Is.EqualTo("submitted"));
        Assert.That(assignments[1]!["submission"]!["submissionStatus"]!.GetValue<string>(), Is.EqualTo("new"));
    }

    [Test]
    public async Task Export_FoldsADailyEventIntoItsFirstDay_AndKeepsOtherEvents()
    {
        var web = new FakeWeb();

        await RunAsync(web);

        var deadlines = Blocks(web.NotionRequests.Single().Markdown)["moodle_get_upcoming_deadlines"].AsArray();
        Assert.That(deadlines.Select(d => d!["what"]!.GetValue<string>()), Is.EqualTo(new[] { "Zoom", "Quiz closes", "Other quiz" }));
        var first = DateTimeOffset.Parse(deadlines[0]!["due"]!.GetValue<string>());
        Assert.That(DateTimeOffset.Parse(deadlines[0]!["repeatsUntil"]!.GetValue<string>()), Is.EqualTo(first.AddDays(3)));
        Assert.That(deadlines[1]!["repeatsUntil"], Is.Null);
    }

    [Test]
    public async Task Export_NeverWritesATokenPasswordOrSession()
    {
        var web = new FakeWeb();

        var saved = await RunAsync(web);
        var printed = await RunAsync(web, args: ["--print"]);

        foreach (var secret in Secrets)
        {
            Assert.That(web.NotionRequests.Single().Markdown, Does.Not.Contain(secret));
            Assert.That(saved.Output + saved.Error + printed.Output + printed.Error, Does.Not.Contain(secret));
        }
    }

    [Test]
    public async Task Export_OneSiteDown_SavesTheOther_AndSaysWhichFailed()
    {
        var web = new FakeWeb { GradesPlusDown = true };

        var run = await RunAsync(web);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.Incomplete));
        var blocks = Blocks(web.NotionRequests.Single().Markdown);
        Assert.That(blocks["export_status"]["GR++"]!["status"]!.GetValue<string>(), Is.EqualTo("failed"));
        Assert.That(blocks["export_status"]["GR++"]!["error"]!.GetValue<string>(), Does.Contain("Couldn't reach GR++"));
        Assert.That(blocks.Keys.Any(k => k.StartsWith("grp_", StringComparison.Ordinal)), Is.False);
        Assert.That(blocks, Does.ContainKey("moodle_list_assignments"));
        Assert.That(run.Error, Does.Contain("GR++: failed"));
    }

    [Test]
    public async Task Export_OneCallFails_IsPartial_AndKeepsTheRest()
    {
        var web = new FakeWeb { FailMoodleFunction = "mod_forum_get_forum_discussions" };

        var run = await RunAsync(web);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.Incomplete));
        var blocks = Blocks(web.NotionRequests.Single().Markdown);
        Assert.That(blocks["export_status"]["Moodle"]!["status"]!.GetValue<string>(), Is.EqualTo("partial"));
        Assert.That(blocks["moodle_get_course_announcements"][0]!["announcements"]!["error"], Is.Not.Null);
        Assert.That(blocks["moodle_list_assignments"].AsArray(), Has.Count.EqualTo(3));
    }

    [Test]
    public async Task Export_BothSitesDown_TriesAgain_ThenLeavesTheLastExportAlone()
    {
        var web = new FakeWeb { MoodleDown = true, GradesPlusDown = true };

        var run = await RunAsync(web);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.NotSaved));
        Assert.That(web.NotionRequests, Is.Empty);
        Assert.That(run.Waits, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Export_WrongPassword_SignsInOnlyOnce_SoTheAccountIsNotLockedOut()
    {
        var web = new FakeWeb { MoodleDown = true, RejectLogin = true };

        await RunAsync(web);

        Assert.That(web.Logins, Is.EqualTo(1));
    }

    [Test]
    public async Task Export_UnexpectedFailure_NamesOnlyItsType()
    {
        var web = new FakeWeb { GradesPlusThrows = new IOException("GET /homeworks/?COOKIE=" + GrSession) };

        var run = await RunAsync(web);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.Incomplete));
        Assert.That(run.Error, Does.Contain("IOException"));
        Assert.That(run.Error + web.NotionRequests.Single().Markdown, Does.Not.Contain(GrSession));
    }

    [Test]
    public async Task Print_WritesTheDocument_AndSendsNothing_EvenWithoutNotionSettings()
    {
        var web = new FakeWeb();

        var run = await RunAsync(web, args: ["--print"], notion: false);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.Complete), run.Error);
        Assert.That(Blocks(run.Output), Does.ContainKey("moodle_list_assignments"));
        Assert.That(web.NotionRequests, Is.Empty);
    }

    [Test]
    public async Task Export_WithoutNotionSettings_SaysSo_BeforeReadingAnything()
    {
        var web = new FakeWeb();

        var run = await RunAsync(web, notion: false);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.NotSaved));
        Assert.That(run.Error, Does.Contain("Notion__PageId"));
        Assert.That(web.Requests, Is.Zero);
    }

    [Test]
    public async Task UnknownFlag_ShowsTheUsage()
    {
        var web = new FakeWeb();

        var run = await RunAsync(web, args: ["--prnt"]);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.NotSaved));
        Assert.That(run.Error, Does.Contain("Usage"));
        Assert.That(web.Requests, Is.Zero);
    }

    [Test]
    public async Task Notion_Busy_IsTriedAgainAfterTheTimeItAsksFor()
    {
        var web = new FakeWeb();
        web.NotionAnswers.Enqueue(HttpStatusCode.TooManyRequests);

        var run = await RunAsync(web);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.Complete), run.Error);
        Assert.That(web.NotionRequests, Has.Count.EqualTo(2));
        Assert.That(run.Waits, Is.EqualTo(new[] { TimeSpan.FromSeconds(7) }));
    }

    [TestCase(HttpStatusCode.Unauthorized, "Notion__Token")]
    [TestCase(HttpStatusCode.Forbidden, "update content")]
    [TestCase(HttpStatusCode.NotFound, "shared")]
    [TestCase(HttpStatusCode.BadRequest, "bad page")]
    public async Task Notion_Refusal_IsExplained_AndNotRetried(HttpStatusCode status, string expected)
    {
        var web = new FakeWeb();
        web.NotionAnswers.Enqueue(status);

        var run = await RunAsync(web);

        Assert.That(run.ExitCode, Is.EqualTo(ExportCommand.NotSaved));
        Assert.That(run.Error, Does.Contain(expected));
        Assert.That(web.NotionRequests, Has.Count.EqualTo(1));
    }

    [TestCase(PageId)]
    [TestCase("01234567-89ab-cdef-0123-456789abcdef")]
    [TestCase("https://www.notion.so/me/Technion-export-0123456789abcdef0123456789abcdef?source=copy_link")]
    [TestCase("https://app.notion.com/p/Technion-export-0123456789ABCDEF0123456789ABCDEF/")]
    public void PageId_IsReadFromAnIdOrALink(string value) =>
        Assert.That(NotionPageClient.ParsePageId(value), Is.EqualTo(PageId));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("https://www.notion.so/Technion-export")]
    public void PageId_IsNullWhenThereIsNone(string? value) =>
        Assert.That(NotionPageClient.ParsePageId(value), Is.Null);

    [Test]
    public void Document_KeepsAPostWithACodeFenceInsideItsBlock()
    {
        var post = new JsonArray { new JsonObject { ["message"] = "before\n```\n# not a heading\n```" } };
        var snapshot = new Snapshot("2026-12-26T06:05:00+02:00", [new SourceExport("Moodle", SourceStatus.Ok, null, [new ExportSection("posts", post)])]);

        var blocks = Blocks(ExportDocument.Write(snapshot));

        Assert.That(blocks.Keys, Is.EqualTo(new[] { "export_status", "posts" }));
        Assert.That(blocks["posts"][0]!["message"]!.GetValue<string>(), Does.Contain("# not a heading"));
    }

    private static async Task<Run> RunAsync(FakeWeb web, string[]? args = null, bool notion = true)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Moodle:BaseUrl"] = "https://moodle.test",
            ["Moodle:Token"] = MoodleToken,
            ["GradesPlus:BaseUrl"] = "https://grades.test",
            ["GradesPlus:Username"] = "student",
            ["GradesPlus:Password"] = Password,
        };
        if (notion)
        {
            settings["Notion:Token"] = NotionToken;
            settings["Notion:PageId"] = PageId;
        }

        var waits = new List<TimeSpan>();
        await using var services = ExportCommand.BuildServices(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            s => s
                .AddSingleton<ExportDelay>((time, _) =>
                {
                    waits.Add(time);
                    return Task.CompletedTask;
                })
                .ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => new Forward(web))));

        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = await ExportCommand.RunAsync(args ?? [], services, output, error);
        return new Run(exitCode, output.ToString(), error.ToString(), waits);
    }

    /// <summary>Reads the document back the way a Markdown reader does: a heading, then a fenced block that ends at a line of ```.</summary>
    private static Dictionary<string, JsonNode> Blocks(string markdown)
    {
        var blocks = new Dictionary<string, JsonNode>();
        string? title = null;
        List<string>? code = null;
        foreach (var line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            if (code is not null)
            {
                if (line == "```")
                {
                    blocks.Add(title!, JsonNode.Parse(string.Join('\n', code))!);
                    code = null;
                }
                else
                {
                    code.Add(line);
                }
            }
            else if (line == "```json")
            {
                code = [];
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                title = line[3..];
            }
        }

        return blocks;
    }

    private sealed record Run(int ExitCode, string Output, string Error, List<TimeSpan> Waits);

    private sealed record NotionRequest(string Path, string? Authorization, string Version, JsonNode Body)
    {
        public string Markdown => this.Body["replace_content"]!["new_str"]!.GetValue<string>();
    }

    /// <summary>The HTTP client factory disposes its handlers, so each client gets its own that passes requests on.</summary>
    private sealed class Forward(FakeWeb web) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => web.AnswerAsync(request, cancellationToken);
    }

    /// <summary>Moodle, GR++ and Notion in one place, told apart by host.</summary>
    private sealed class FakeWeb
    {
        private int logins;
        private int requests;

        public List<NotionRequest> NotionRequests { get; } = [];

        public Queue<HttpStatusCode> NotionAnswers { get; } = new();

        public int Logins => this.logins;

        public int Requests => this.requests;

        public bool MoodleDown { get; init; }

        public bool GradesPlusDown { get; init; }

        public bool RejectLogin { get; init; }

        public string? FailMoodleFunction { get; init; }

        public Exception? GradesPlusThrows { get; init; }

        public async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref this.requests);
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct);
            return request.RequestUri!.Host switch
            {
                "moodle.test" => this.MoodleDown ? throw new HttpRequestException("no route") : this.Moodle(body),
                "grades.test" => this.GradesPlusDown ? throw new HttpRequestException("no route") : this.GradesPlus(request),
                "api.notion.com" => this.Notion(request, body),
                var host => throw new InvalidOperationException("Unexpected host " + host),
            };
        }

        private static JsonObject Assignment(int id, string name, long due) => new() { ["id"] = id, ["name"] = name, ["duedate"] = due };

        private static JsonObject Event(int id, string name, string url, DateTimeOffset due) =>
            new() { ["id"] = id, ["name"] = name, ["url"] = url, ["timesort"] = due.ToUnixTimeSeconds() };

        private static HttpResponseMessage Text(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };

        private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

        private HttpResponseMessage Moodle(string body)
        {
            var form = System.Web.HttpUtility.ParseQueryString(body);
            Assert.That(form["wstoken"], Is.EqualTo(MoodleToken));
            var function = form["wsfunction"];
            if (function == this.FailMoodleFunction)
            {
                return Text("""{"exception":"x","errorcode":"nopermission","message":"No"}""");
            }

            var now = DateTimeOffset.UtcNow;
            JsonNode answer = function switch
            {
                "core_webservice_get_site_info" => new JsonObject { ["userid"] = 7 },
                "core_enrol_get_users_courses" => new JsonArray { new JsonObject { ["id"] = 11, ["fullname"] = "קורס לדוגמה" } },
                "core_calendar_get_action_events_by_timesort" => new JsonObject
                {
                    ["events"] = new JsonArray
                    {
                        Event(1, "Zoom", "https://moodle.test/zoom", now.AddDays(1)),
                        Event(2, "Zoom", "https://moodle.test/zoom", now.AddDays(2)),
                        Event(3, "Quiz closes", "https://moodle.test/quiz/1", now.AddDays(2)),
                        Event(4, "Other quiz", "https://moodle.test/quiz/2", now.AddDays(3)),
                        Event(5, "Zoom", "https://moodle.test/zoom", now.AddDays(4)),
                    },
                },
                "mod_assign_get_assignments" => new JsonObject
                {
                    ["courses"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["id"] = 11,
                            ["fullname"] = "קורס לדוגמה",
                            ["assignments"] = new JsonArray
                            {
                                Assignment(1, "Long ago", now.AddDays(-40).ToUnixTimeSeconds()),
                                Assignment(2, "Last week", now.AddDays(-6).ToUnixTimeSeconds()),
                                Assignment(3, "Next week", now.AddDays(6).ToUnixTimeSeconds()),
                                Assignment(4, "No date", 0),
                            },
                        },
                    },
                },
                "mod_assign_get_submission_status" => new JsonObject
                {
                    ["lastattempt"] = new JsonObject { ["submission"] = new JsonObject { ["status"] = form["assignid"] == "2" ? "submitted" : "new" } },
                },
                "mod_forum_get_forums_by_courses" => new JsonArray { new JsonObject { ["id"] = 5, ["type"] = "news" } },
                "mod_forum_get_forum_discussions" => new JsonObject { ["discussions"] = new JsonArray { new JsonObject { ["subject"] = "Room change" } } },
                _ => throw new InvalidOperationException("Unexpected function " + function),
            };
            return Text(answer.ToJsonString());
        }

        private HttpResponseMessage GradesPlus(HttpRequestMessage request)
        {
            if (request.Method == HttpMethod.Post)
            {
                Interlocked.Increment(ref this.logins);
                var landing = Text(this.RejectLogin ? Fixture("login.html") : "<p>landing</p>");
                landing.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://grades.test/?COOKIE=" + GrSession);
                return landing;
            }

            if (this.GradesPlusThrows is { } failure)
            {
                throw failure;
            }

            return Text(Fixture(request.RequestUri!.AbsolutePath.StartsWith("/homeworks/", StringComparison.Ordinal) ? "homeworks.html" : "course.html"));
        }

        private HttpResponseMessage Notion(HttpRequestMessage request, string body)
        {
            this.NotionRequests.Add(new NotionRequest(
                request.RequestUri!.AbsolutePath,
                request.Headers.Authorization?.ToString(),
                request.Headers.GetValues("Notion-Version").Single(),
                JsonNode.Parse(body)!));
            var response = new HttpResponseMessage(this.NotionAnswers.TryDequeue(out var status) ? status : HttpStatusCode.OK)
            {
                Content = new StringContent("""{"message":"bad page"}"""),
            };
            if (status == HttpStatusCode.TooManyRequests)
            {
                response.Headers.RetryAfter = new(TimeSpan.FromSeconds(7));
            }

            return response;
        }
    }
}