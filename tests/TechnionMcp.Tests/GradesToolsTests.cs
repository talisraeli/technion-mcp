using System.Text.Json;

using Microsoft.Extensions.Options;

using ModelContextProtocol.Protocol;

using TechnionMcp.Grades;
using TechnionMcp.Moodle;
using TechnionMcp.Tools;

namespace TechnionMcp.Tests;

public sealed class GradesToolsTests
{
    [Test]
    public async Task ListCourses_DefaultsToAllSemesters_NewestFirst()
    {
        var root = Parse(await Tools(new GradesClientTests.FakeSite()).ListCourses());

        Assert.That(root.GetArrayLength(), Is.EqualTo(6));
        Assert.That(root[0].GetProperty("courseId").GetString(), Is.EqualTo("00000401"));
        Assert.That(root[0].GetProperty("semester").GetString(), Is.EqualTo("202503"));
    }

    [Test]
    public async Task ListCourses_FiltersBySemester()
    {
        var root = Parse(await Tools(new GradesClientTests.FakeSite()).ListCourses("202502"));

        Assert.That(root.GetArrayLength(), Is.EqualTo(3));
    }

    [Test]
    public async Task ListCourses_InvalidSemester_ReturnsAnErrorField()
    {
        var root = Parse(await Tools(new GradesClientTests.FakeSite()).ListCourses("nope"));

        Assert.That(root.TryGetProperty("error", out _), Is.True);
    }

    [Test]
    public async Task GetCourseGrades_UsesTheNewestSemesterWithThatCourse_AndReturnsEveryItem()
    {
        var site = new GradesClientTests.FakeSite();

        var root = Parse(await Tools(site).GetCourseGrades("01234567"));

        Assert.That(root.GetProperty("semester").GetString(), Is.EqualTo("202503"));
        Assert.That(site.Requests.Any(r => r.Path == "/content.aspx"), Is.True);
        var items = root.GetProperty("items");
        Assert.That(items.GetArrayLength(), Is.EqualTo(4));
        Assert.That(items[1].GetProperty("task").GetString(), Is.EqualTo("Final A"));
        Assert.That(items[1].GetProperty("grade").GetString(), Is.EqualTo("88"));
        Assert.That(items[1].GetProperty("gradePublished").GetString(), Is.EqualTo("2026-10-15"));
    }

    [Test]
    public async Task GetCourseGrades_AnOlderSemesterCanBeChosen()
    {
        var root = Parse(await Tools(new GradesClientTests.FakeSite()).GetCourseGrades("01234567", "202502"));

        Assert.That(root.GetProperty("semester").GetString(), Is.EqualTo("202502"));
    }

    [Test]
    public async Task GetCourseGrades_UnknownCourse_SaysSoInsteadOfGuessing()
    {
        var root = Parse(await Tools(new GradesClientTests.FakeSite()).GetCourseGrades("01234999"));

        Assert.That(root.GetProperty("error").GetString(), Does.Contain("01234999"));
    }

    [TestCase("")]
    [TestCase("1234567")]
    [TestCase("../etc")]
    public async Task GetCourseGrades_BadCourseId_IsRejectedWithoutAnyRequest(string id)
    {
        var site = new GradesClientTests.FakeSite();

        var root = Parse(await Tools(site).GetCourseGrades(id));

        Assert.That(root.TryGetProperty("error", out _), Is.True);
        Assert.That(site.Requests, Is.Empty);
    }

    [Test]
    public async Task GetSemesterGrades_ReturnsTheFinalGradeOfEveryCourseInTheSemester()
    {
        var root = Parse(await Tools(new GradesClientTests.FakeSite()).GetSemesterGrades("202502"));

        Assert.That(root.GetArrayLength(), Is.EqualTo(3));
        Assert.That(root[0].GetProperty("finalGrade").GetString(), Is.EqualTo("88"));
        Assert.That(root[0].GetProperty("courseId").GetString(), Is.EqualTo("00000102"));
    }

    [Test]
    public async Task GetHistogram_ReturnsTheStatisticsAndTheChartImage()
    {
        var site = new GradesClientTests.FakeSite();

        var result = await Tools(site).GetHistogram("01234567", "Final A");

        Assert.That(result.IsError, Is.Not.True);
        var stats = JsonDocument.Parse(((TextContentBlock)result.Content[0]).Text).RootElement;
        Assert.That(stats.GetProperty("task").GetString(), Is.EqualTo("Final A"));
        Assert.That(stats.GetProperty("yourGrade").GetString(), Is.EqualTo("88"));
        var s = stats.GetProperty("statistics");
        Assert.That(s.GetProperty("students").GetInt32(), Is.EqualTo(120));
        Assert.That(s.GetProperty("passed").GetInt32(), Is.EqualTo(90));
        Assert.That(s.GetProperty("average").GetDouble(), Is.EqualTo(68.5));
        Assert.That(s.GetProperty("q1").GetDouble(), Is.EqualTo(56));
        var image = (ImageContentBlock)result.Content[1];
        Assert.That(image.MimeType, Is.EqualTo("image/png"));
        Assert.That(image.DecodedData.ToArray()[..4], Is.EqualTo(new byte[] { 0x89, 0x50, 0x4E, 0x47 }));
        Assert.That(site.Requests.Any(r => r.Path == "/chart.aspx"), Is.True);
    }

    [TestCase("final_a")]
    [TestCase("FINAL A")]
    [TestCase("Final_A")]
    public async Task GetHistogram_TaskMatchesNameOrCategory_IgnoringCaseSpacesAndUnderscores(string task)
    {
        var result = await Tools(new GradesClientTests.FakeSite()).GetHistogram("01234567", task);

        Assert.That(result.IsError, Is.Not.True);
        Assert.That(((TextContentBlock)result.Content[0]).Text, Does.Contain("Final A"));
    }

    [Test]
    public async Task GetHistogram_WithoutATask_UsesTheFirstItemThatHasOne()
    {
        var result = await Tools(new GradesClientTests.FakeSite()).GetHistogram("01234567");

        Assert.That(((TextContentBlock)result.Content[0]).Text, Does.Contain("Finals"));
    }

    [Test]
    public async Task GetHistogram_UnknownTask_ListsWhatIsAvailable()
    {
        var result = await Tools(new GradesClientTests.FakeSite()).GetHistogram("01234567", "Midterm");

        Assert.That(result.IsError, Is.True);
        var text = ((TextContentBlock)result.Content[0]).Text;
        Assert.That(text, Does.Contain("Midterm"));
        Assert.That(text, Does.Contain("Final A"));
    }

    [TestCase("")]
    [TestCase("1234567")]
    [TestCase("../etc")]
    public async Task GetHistogram_BadCourseId_IsRejectedWithoutAnyRequest(string id)
    {
        var site = new GradesClientTests.FakeSite();

        var result = await Tools(site).GetHistogram(id);

        Assert.That(result.IsError, Is.True);
        Assert.That(site.Requests, Is.Empty);
    }

    [Test]
    public async Task GetHistogram_WhenTheImageFails_StillReturnsTheStatistics()
    {
        var result = await Tools(new GradesClientTests.FakeSite { FailImage = true }).GetHistogram("01234567", "Final A");

        Assert.That(result.IsError, Is.Not.True);
        Assert.That(result.Content, Has.Count.EqualTo(1));
        Assert.That(((TextContentBlock)result.Content[0]).Text, Does.Contain("imageError"));
        Assert.That(((TextContentBlock)result.Content[0]).Text, Does.Contain("\"students\":120"));
    }

    [Test]
    public async Task Tools_WithoutCredentials_ReturnAnErrorField()
    {
        var site = new GradesClientTests.FakeSite();
        var tools = new GradesTools(GradesClientTests.Make(site, user: string.Empty, pass: string.Empty), new TimeFormat(Options.Create(new MoodleOptions())));

        Assert.That(Parse(await tools.ListCourses()).GetProperty("error").GetString(), Does.Contain("Grades__Username"));
    }

    private static GradesTools Tools(GradesClientTests.FakeSite site) =>
        new(GradesClientTests.Make(site), new TimeFormat(Options.Create(new MoodleOptions())));

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;
}