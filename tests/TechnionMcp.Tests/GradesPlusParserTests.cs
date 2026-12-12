using TechnionMcp.GradesPlus;

namespace TechnionMcp.Tests;

public sealed class GradesPlusParserTests
{
    [Test]
    public void Homeworks_AreParsedWithCourseDueDateTitleFilesAndDoneCount()
    {
        var hw = GradesPlusParser.ParseHomeworks(Fixture("homeworks.html"));

        Assert.That(hw, Has.Count.EqualTo(3));
        var first = hw[0];
        Assert.That(first.CourseId, Is.EqualTo("01234569"));
        Assert.That(first.CourseName, Is.EqualTo("קורס לדוגמה ז"));
        Assert.That(first.Due, Is.EqualTo(new DateTime(2026, 11, 24, 23, 59, 0)));
        Assert.That(first.Title, Is.EqualTo("HW1"));
        Assert.That(first.Files, Is.EqualTo(new[] { "logic-hw1.pdf" }));
        Assert.That(first.StudentsDone, Is.EqualTo(14));
    }

    [Test]
    public void Homeworks_WithoutDueDateOrFilesOrAnyoneDone_GetNullsAndZero()
    {
        var hw = GradesPlusParser.ParseHomeworks(Fixture("homeworks.html"));

        Assert.That(hw[1].Files, Is.Empty);
        Assert.That(hw[1].StudentsDone, Is.EqualTo(0));
        Assert.That(hw[2].Due, Is.Null);
        Assert.That(hw[2].Files, Is.EqualTo(new[] { "winter_26_Dry_1.pdf", "solution.pdf" }));
    }

    [Test]
    public void Homeworks_FileLinksNeverLeakTheSessionToken()
    {
        var hw = GradesPlusParser.ParseHomeworks(Fixture("homeworks.html"));

        Assert.That(hw.Any(h => h.Files.Any(f => f.Contains("COOKIE", StringComparison.Ordinal))), Is.False);
    }

    [Test]
    public void Exams_AreParsedByHeaderAndIgnoreTheNotesTable()
    {
        var exams = GradesPlusParser.ParseExams(Fixture("homeworks.html"));

        Assert.That(exams, Has.Count.EqualTo(2));
        Assert.That(exams[0].CourseId, Is.EqualTo("01234568"));
        Assert.That(exams[0].CourseName, Is.EqualTo("קורס לדוגמה ו"));
        Assert.That(exams[0].Moed, Is.EqualTo("מועד א'"));
        Assert.That(exams[0].Date, Is.EqualTo(new DateTime(2027, 2, 7)));
        Assert.That(exams[0].GradesDueBy, Is.EqualTo(new DateTime(2027, 2, 17)));
        Assert.That(exams[0].GradesPublished, Is.Null);
        Assert.That(exams[1].GradesPublished, Is.EqualTo(new DateTime(2027, 3, 30)));
    }

    [TestCase("")]
    [TestCase("<html><body><p>nothing here</p></body></html>")]
    public void EveryParser_OnPagesWithoutDataReturnsEmpty_NotAnError(string html)
    {
        Assert.That(GradesPlusParser.ParseHomeworks(html), Is.Empty);
        Assert.That(GradesPlusParser.ParseExams(html), Is.Empty);
        Assert.That(GradesPlusParser.ParseGrades(html), Is.Empty);
        Assert.That(GradesPlusParser.ParseAnnouncements(html), Is.Empty);
        Assert.That(GradesPlusParser.ParseCourses(html), Is.Empty);
    }

    [Test]
    public void Courses_ComeFromTheQuickMenu_AndSkipOtherEntries()
    {
        var courses = GradesPlusParser.ParseCourses(Fixture("homeworks.html"));

        Assert.That(courses, Has.Count.EqualTo(2));
        Assert.That(courses[0], Is.EqualTo(new CourseRef("01234568", "קורס לדוגמה ו", "202601")));
        Assert.That(courses[1].Id, Is.EqualTo("01234569"));
    }

    [Test]
    public void Grades_PairYourGradeAndTheCourseAverageByColumn_BlankMeansNull()
    {
        var all = GradesPlusParser.ParseGrades(Fixture("grades.html"));
        Assert.That(all, Has.Count.EqualTo(1));
        var grades = all[0];

        Assert.That(grades.CourseId, Is.EqualTo("01234567"));
        Assert.That(grades.CourseName, Is.EqualTo("קורס לדוגמה א"));
        Assert.That(grades.Components, Has.Count.EqualTo(5));
        Assert.That(grades.Components[0], Is.EqualTo(new GradeComponent("HW1", "100", "0.9")));
        Assert.That(grades.Components[1], Is.EqualTo(new GradeComponent("HW2", null, "1.0")));
        Assert.That(grades.Components[4].Grade, Is.EqualTo("85"));
    }

    [Test]
    public void Grades_WhenNothingIsPublished_ReturnsEmpty() =>
        Assert.That(GradesPlusParser.ParseGrades(Fixture("grades-empty.html")), Is.Empty);

    [Test]
    public void Announcements_AreParsedNewestFirstAsGiven_WithPostedOrUpdatedDate()
    {
        var news = GradesPlusParser.ParseAnnouncements(Fixture("course.html"));

        Assert.That(news, Has.Count.EqualTo(3));
        Assert.That(news[0].Title, Is.EqualTo("שעת הקבלה של רון"));
        Assert.That(news[0].Body, Does.Contain("משרד 214"));
        Assert.That(news[0].Body, Does.Not.Contain("פורסם ב"));
        Assert.That(news[0].Posted, Is.EqualTo(new DateTime(2026, 12, 7, 19, 22, 53)));
        Assert.That(news[0].Updated, Is.Null);
        Assert.That(news[1].Updated, Is.EqualTo(new DateTime(2026, 12, 4, 0, 1, 37)));
    }

    [Test]
    public void LoginPageIsRecognised_AndRegularPagesAreNot()
    {
        Assert.That(GradesPlusParser.IsLoginPage(Fixture("login.html")), Is.True);
        Assert.That(GradesPlusParser.IsLoginPage(Fixture("homeworks.html")), Is.False);
    }

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}