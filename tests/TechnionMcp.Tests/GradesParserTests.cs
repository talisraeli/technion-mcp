using TechnionMcp.Grades;

namespace TechnionMcp.Tests;

public sealed class GradesParserTests
{
    [Test]
    public void Courses_AreListedNewestSemesterFirst_WithSemesterCodeGroupNumberAndName()
    {
        var courses = GradesParser.ParseCourses(Fixture("technion-index.html"));

        Assert.That(courses, Has.Count.EqualTo(6));
        Assert.That(courses[1], Is.EqualTo(new GradesCourse("202503", "01", "01234567", "קורס לדוגמה א", "11002")));
        Assert.That(courses[2].Semester, Is.EqualTo("202502"));
        Assert.That(courses[5], Is.EqualTo(new GradesCourse("202501", "11", "00000101", "קורס לדוגמה ה", "11006")));
    }

    [Test]
    public void CourseNumbers_ArePaddedToEightDigits_BecauseTheSiteDropsTheLeadingZero()
    {
        var courses = GradesParser.ParseCourses(Fixture("technion-index.html"));

        Assert.That(courses[0].CourseId, Is.EqualTo("00000401"));
        Assert.That(courses.All(c => c.CourseId.Length == 8), Is.True);
    }

    [Test]
    public void Courses_IgnoreLinksThatAreNotCourses()
    {
        var courses = GradesParser.ParseCourses(Fixture("technion-index.html"));

        Assert.That(courses.Any(c => c.Name.Contains("הצעות", StringComparison.Ordinal)), Is.False);
    }

    [TestCase("")]
    [TestCase("<html><body><p>nothing here</p></body></html>")]
    public void EveryParser_OnPagesWithoutDataReturnsEmpty_NotAnError(string html)
    {
        Assert.That(GradesParser.ParseCourses(html), Is.Empty);
        Assert.That(GradesParser.ParseCourseGrades(html), Is.Empty);
        Assert.That(GradesParser.ParseLoginFields(html), Is.Empty);
    }

    [Test]
    public void CourseGrades_AreReadByHeaderText_WithGradeDatesScanAndCalculatedFlag()
    {
        var items = GradesParser.ParseCourseGrades(Fixture("technion-course.html"));

        Assert.That(items, Has.Count.EqualTo(4));
        Assert.That(items[0], Is.EqualTo(new GradeEntry("ציון סופי במערכת האקדמית במחשב המרכזי", "Finals", "88", null, null, false, null, true, "21001")));
        Assert.That(items[1].Task, Is.EqualTo("Final A"));
        Assert.That(items[1].Grade, Is.EqualTo("88"));
        Assert.That(items[1].Published, Is.EqualTo(new DateTime(2026, 10, 15)));
        Assert.That(items[1].HasScan, Is.True);
        Assert.That(items[1].ScanDate, Is.EqualTo(new DateTime(2026, 10, 20)));
        Assert.That(items[1].Calculated, Is.False);
    }

    [Test]
    public void CourseGrades_BlankGradeIsNull_AndExamDateIsParsed()
    {
        var items = GradesParser.ParseCourseGrades(Fixture("technion-course.html"));

        Assert.That(items[2].Grade, Is.Null);
        Assert.That(items[2].HasScan, Is.False);
        Assert.That(items[3].ExamDate, Is.EqualTo(new DateTime(2026, 2, 2)));
    }

    [Test]
    public void CourseGrades_CarryTheHistogramIdOfEachItem()
    {
        var items = GradesParser.ParseCourseGrades(Fixture("technion-course.html"));

        Assert.That(items.Select(i => i.HistogramId), Is.EqualTo(new[] { "21001", "21002", "21003", "21004" }));
    }

    [Test]
    public void Histogram_StatisticsAreReadByHeaderText()
    {
        var histogram = GradesParser.ParseHistogram(Fixture("technion-chart.html"))!;

        Assert.That(histogram.Statistics, Is.EqualTo(new GradeStatistics(120, 90, 30, 75, 40, 12, 100, 68.5, 70, 18.25, 28, 56, 84)));
    }

    [Test]
    public void Histogram_ImagePathIsTheSitesChartImage()
    {
        var histogram = GradesParser.ParseHistogram(Fixture("technion-chart.html"))!;

        Assert.That(histogram.ImagePath, Is.EqualTo("ChartImg.axd?i=chart_0.png&g=3f2a9c"));
    }

    [Test]
    public void Histogram_AnImageOnAnotherHostIsIgnored_SoTheServerNeverFetchesArbitraryUrls()
    {
        Assert.That(GradesParser.ParseHistogram(Fixture("technion-chart-empty.html")), Is.Null);
        var withStats = Fixture("technion-chart.html").Replace("ChartImg.axd?i=chart_0.png&amp;g=3f2a9c", "http://evil.test/steal.png", StringComparison.Ordinal);

        Assert.That(GradesParser.ParseHistogram(withStats)!.ImagePath, Is.Null);
    }

    [TestCase("")]
    [TestCase("<html><body><p>nothing here</p></body></html>")]
    public void Histogram_PageWithoutStatistics_ReturnsNull(string html) =>
        Assert.That(GradesParser.ParseHistogram(html), Is.Null);

    [Test]
    public void CourseGrades_PageWithoutTheGradesTable_ReturnsEmpty() =>
        Assert.That(GradesParser.ParseCourseGrades(Fixture("technion-course-empty.html")), Is.Empty);

    [Test]
    public void LoginPageIsRecognised_AndRegularPagesAreNot()
    {
        Assert.That(GradesParser.IsLoginPage(Fixture("technion-login.html")), Is.True);
        Assert.That(GradesParser.IsLoginPage(Fixture("technion-index.html")), Is.False);
        Assert.That(GradesParser.IsLoginPage(Fixture("technion-course.html")), Is.False);
    }

    [Test]
    public void LoginFields_AreTheHiddenWebFormsStateOnly()
    {
        var fields = GradesParser.ParseLoginFields(Fixture("technion-login.html"));

        Assert.That(fields["__VIEWSTATE"], Is.EqualTo("vs-token-1"));
        Assert.That(fields["__EVENTVALIDATION"], Is.EqualTo("ev-token-1"));
        Assert.That(fields.ContainsKey("Usertxt"), Is.False);
    }

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}