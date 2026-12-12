using TechnionMcp.GradesPlus;

namespace TechnionMcp.Tests;

public sealed class SemesterTests
{
    [TestCase(2026, 12, 12, "202601")]
    [TestCase(2026, 10, 20, "202601")]
    [TestCase(2027, 1, 15, "202601")]
    [TestCase(2027, 2, 10, "202601")]
    [TestCase(2027, 4, 1, "202602")]
    [TestCase(2027, 7, 20, "202603")]
    [TestCase(2026, 9, 30, "202503")]
    public void Current_FollowsTheAcademicCalendar(int y, int m, int d, string expected) =>
        Assert.That(Semester.Current(new DateTime(y, m, d)), Is.EqualTo(expected));

    [Test]
    public void Normalize_NullOrBlankUsesCurrent() =>
        Assert.That(Semester.Normalize(null, new DateTime(2026, 12, 12)), Is.EqualTo("202601"));

    [Test]
    public void Normalize_AcceptsAValidCode() =>
        Assert.That(Semester.Normalize(" 202502 ", new DateTime(2026, 12, 12)), Is.EqualTo("202502"));

    [TestCase("2026")]
    [TestCase("202604")]
    [TestCase("../grades")]
    [TestCase("202601/?x=1")]
    public void Normalize_RejectsAnythingElse(string bad) =>
        Assert.Throws<GradesPlusException>(() => Semester.Normalize(bad, new DateTime(2026, 12, 12)));
}