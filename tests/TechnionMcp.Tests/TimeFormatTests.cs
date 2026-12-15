using Microsoft.Extensions.Options;

using TechnionMcp.Moodle;

namespace TechnionMcp.Tests;

public sealed class TimeFormatTests
{
    [TestCase(2026, 12, 15, 23, 59, "2026-12-15T23:59:00+02:00")]
    [TestCase(2027, 7, 1, 8, 30, "2027-07-01T08:30:00+03:00")]
    public void FromLocal_AttachesTheIsraelOffsetForThatDate(int y, int m, int d, int h, int min, string expected)
    {
        var time = new TimeFormat(Options.Create(new MoodleOptions()));

        Assert.That(time.FromLocal(new DateTime(y, m, d, h, min, 0)), Is.EqualTo(expected));
    }

    [Test]
    public void FromLocal_NullStaysNull() =>
        Assert.That(new TimeFormat(Options.Create(new MoodleOptions())).FromLocal(null), Is.Null);

    [TestCase("Asia/Jeruslem")]
    [TestCase("")]
    public void UnknownTimeZone_FailsInsteadOfFallingBackToUtc(string zone)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => _ = new TimeFormat(Options.Create(new MoodleOptions { TimeZone = zone })));

        Assert.That(ex!.Message, Does.Contain("Moodle__TimeZone"));
    }
}