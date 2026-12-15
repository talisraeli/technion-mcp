using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Options;

using TechnionMcp.Moodle;
using TechnionMcp.Tools;

namespace TechnionMcp.Tests;

public sealed class MoodleToolsTests
{
    [Test]
    public async Task UpcomingDeadlines_PagesPastMoodlesFiftyEventLimit()
    {
        var site = new FakeMoodle(totalEvents: 60);

        using var doc = JsonDocument.Parse(await Tools(site).GetUpcomingDeadlines(30));

        Assert.That(doc.RootElement.ValueKind, Is.EqualTo(JsonValueKind.Array));
        Assert.That(doc.RootElement.GetArrayLength(), Is.EqualTo(60));
        Assert.That(site.Bodies, Has.Count.EqualTo(2));
        Assert.That(site.Bodies[0], Does.Not.Contain("aftereventid"));
        Assert.That(site.Bodies[1], Does.Contain("aftereventid=50"));
    }

    [Test]
    public async Task UpcomingDeadlines_FewEvents_MakesOneCall()
    {
        var site = new FakeMoodle(totalEvents: 3);

        using var doc = JsonDocument.Parse(await Tools(site).GetUpcomingDeadlines(14));

        Assert.That(doc.RootElement.GetArrayLength(), Is.EqualTo(3));
        Assert.That(site.Bodies, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task UpcomingDeadlines_MoreThanTheCap_SaysTheListIsTruncated()
    {
        var site = new FakeMoodle(totalEvents: 500);

        using var doc = JsonDocument.Parse(await Tools(site).GetUpcomingDeadlines(120));

        Assert.That(doc.RootElement.GetProperty("truncated").GetBoolean(), Is.True);
        Assert.That(doc.RootElement.GetProperty("events").GetArrayLength(), Is.EqualTo(200));
        Assert.That(site.Bodies, Has.Count.EqualTo(4));
    }

    private static MoodleTools Tools(FakeMoodle site)
    {
        var options = Options.Create(new MoodleOptions { BaseUrl = "https://moodle.test", Token = "tok" });
        return new MoodleTools(
            new MoodleClient(new HttpClient(site) { BaseAddress = new Uri("https://moodle.test/") }, options, new MoodleSession()),
            new CalendarFeedClient(new HttpClient(site), options),
            new TimeFormat(options));
    }

    /// <summary>Answers core_calendar_get_action_events_by_timesort like Moodle: at most limitnum events after aftereventid.</summary>
    private sealed class FakeMoodle(int totalEvents) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            this.Bodies.Add(body);
            var form = System.Web.HttpUtility.ParseQueryString(body);
            var limit = int.Parse(form["limitnum"]!, CultureInfo.InvariantCulture);
            var after = int.TryParse(form["aftereventid"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : 0;

            var events = new JsonArray();
            for (var id = after + 1; id <= Math.Min(totalEvents, after + limit); id++)
            {
                events.Add(new JsonObject { ["id"] = id, ["name"] = $"Event {id}", ["timesort"] = 1_800_000_000 + id });
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(new JsonObject { ["events"] = events }.ToJsonString()),
            };
        }
    }
}