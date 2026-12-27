using System.Text.Json;

using TechnionMcp.GradesPlus;
using TechnionMcp.Moodle;
using TechnionMcp.Tools;

namespace TechnionMcp.Tests;

public sealed class ToolRunnerTests
{
    [Test]
    public async Task Run_SerialisesTheResult_AndKeepsHebrewReadable()
    {
        var json = await ToolRunner.Run(() => Task.FromResult(new MoodleTools.ForumNote("מבני נתונים")));

        Assert.That(json, Is.EqualTo("""{"message":"מבני נתונים"}"""));
    }

    [Test]
    public async Task Run_TurnsKnownFailuresIntoAnErrorField()
    {
        foreach (Exception ex in new Exception[] { new GradesPlusException("gr down"), new MoodleException("moodle down"), new HttpRequestException("net") })
        {
            var json = await ToolRunner.Run<object>(() => throw ex);
            Assert.That(JsonDocument.Parse(json).RootElement.TryGetProperty("error", out _), Is.True);
        }
    }
}