using TechnionMcp.Grades;

namespace TechnionMcp.Tests;

public sealed class GradesSemesterTests
{
    [TestCase("03/2025", "202503")]
    [TestCase("01/2026", "202601")]
    public void FromSite_TurnsTheMenuLabelIntoACode(string label, string expected) =>
        Assert.That(GradesSemester.FromSite(label), Is.EqualTo(expected));

    [Test]
    public void Normalize_NullOrBlankMeansNoFilter()
    {
        Assert.That(GradesSemester.Normalize(null), Is.Null);
        Assert.That(GradesSemester.Normalize("  "), Is.Null);
    }

    [Test]
    public void Normalize_AcceptsAValidCode() =>
        Assert.That(GradesSemester.Normalize(" 202502 "), Is.EqualTo("202502"));

    [TestCase("2026")]
    [TestCase("202604")]
    [TestCase("02/2025")]
    [TestCase("../x")]
    public void Normalize_RejectsAnythingElse(string bad) =>
        Assert.Throws<GradesException>(() => GradesSemester.Normalize(bad));
}