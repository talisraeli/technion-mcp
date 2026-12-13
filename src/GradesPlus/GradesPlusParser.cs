using System.Globalization;
using System.Text.RegularExpressions;

using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace TechnionMcp.GradesPlus;

/// <summary>Pure HTML to records conversion for GR++ pages. Keys off table header text, not CSS classes,
/// so cosmetic changes to the site don't break it. Pages without data give empty lists, never errors.</summary>
public static partial class GradesPlusParser
{
    private static readonly string[] DateFormats = ["d/M/yyyy H:mm:ss", "d/M/yyyy H:mm", "d/M/yyyy"];

    public static bool IsLoginPage(string html)
    {
        var doc = Parse(html);
        return doc.QuerySelector("input[name=Username]") is not null && doc.QuerySelector("input[name=Password]") is not null;
    }

    public static IReadOnlyList<CourseRef> ParseCourses(string html)
    {
        var courses = new List<CourseRef>();
        foreach (var option in Parse(html).QuerySelectorAll("select[name=quick_menu] option"))
        {
            var match = MenuValueRegex().Match(option.GetAttribute("value") ?? string.Empty);
            if (!match.Success)
            {
                continue;
            }

            var id = match.Groups[1].Value;
            var text = Clean(option.TextContent);
            courses.Add(new CourseRef(id, text.StartsWith(id, StringComparison.Ordinal) ? text[id.Length..].Trim() : text, match.Groups[2].Value));
        }

        return courses;
    }

    public static IReadOnlyList<Homework> ParseHomeworks(string html)
    {
        var result = new List<Homework>();
        foreach (var table in Tables(Parse(html)))
        {
            var header = HeaderOf(table);
            var due = header.IndexOf("מועד הגשה");
            var title = header.IndexOf("תרגיל");

            // GR++ calls the column "מספר המקצוע"; "קורס" is still accepted in case a page uses the shorter name.
            var course = header.FindIndex(h => h is "מספר המקצוע" or "קורס");
            if (due < 0 || title < 0 || course < 0)
            {
                continue;
            }

            foreach (var row in table.Rows.Skip(1))
            {
                var cells = row.Cells;
                var (id, name) = SplitCourse(CellText(cells, course));
                if (id.Length == 0)
                {
                    continue;
                }

                var info = header.IndexOf("מידע נוסף");
                var files = info >= 0 && info < cells.Length
                    ? cells[info].QuerySelectorAll("a").Select(a => Clean(a.TextContent)).Where(t => t.Length > 0).ToList()
                    : [];
                result.Add(new Homework(id, name, ParseDate(CellText(cells, due)), CellText(cells, title), files, StudentsDone(CellText(cells, cells.Length - 1))));
            }
        }

        return result;
    }

    public static IReadOnlyList<Exam> ParseExams(string html)
    {
        var result = new List<Exam>();
        foreach (var table in Tables(Parse(html)))
        {
            var header = HeaderOf(table);
            var date = header.IndexOf("תאריך מבחן");
            var id = header.IndexOf("מקצוע");
            if (date < 0 || id < 0)
            {
                continue;
            }

            var name = header.IndexOf("שם המקצוע");
            var moed = header.IndexOf("מועד");
            var due = header.FindIndex(h => h.StartsWith("תאריך נדרש", StringComparison.Ordinal));
            var published = header.FindIndex(h => h.StartsWith("תאריך פרסום", StringComparison.Ordinal));
            foreach (var row in table.Rows.Skip(1))
            {
                var cells = row.Cells;
                var courseId = CellText(cells, id);
                if (courseId.Length == 0)
                {
                    continue;
                }

                result.Add(new Exam(courseId, CellText(cells, name), CellText(cells, moed), ParseDate(CellText(cells, date)), ParseDate(CellText(cells, due)), ParseDate(CellText(cells, published))));
            }
        }

        return result;
    }

    public static IReadOnlyList<CourseGrades> ParseGrades(string html)
    {
        var result = new List<CourseGrades>();
        foreach (var table in Tables(Parse(html)))
        {
            var rows = table.Rows.ToList();
            var mine = rows.FirstOrDefault(r => CellText(r.Cells, 0).StartsWith("הציון שלך", StringComparison.Ordinal));
            if (mine is null)
            {
                continue;
            }

            var average = rows.FirstOrDefault(r => CellText(r.Cells, 0).StartsWith("ממוצע", StringComparison.Ordinal));
            var header = HeaderOf(table);

            // Value rows carry a leading label cell; the header row may or may not.
            var mineOffset = Math.Max(0, mine.Cells.Length - header.Count);
            var averageOffset = average is null ? 0 : Math.Max(0, average.Cells.Length - header.Count);
            var components = new List<GradeComponent>();
            for (var i = 0; i < header.Count; i++)
            {
                var grade = Blank(CellText(mine.Cells, i + mineOffset));
                var avg = average is null ? null : Blank(CellText(average.Cells, i + averageOffset));
                if (header[i].Length > 0 && (grade is not null || avg is not null))
                {
                    components.Add(new GradeComponent(header[i], grade, avg));
                }
            }

            var (id, name) = PrecedingCourse(table);
            result.Add(new CourseGrades(id, name, components));
        }

        return result;
    }

    public static IReadOnlyList<Announcement> ParseAnnouncements(string html)
    {
        var doc = Parse(html);
        foreach (var br in doc.QuerySelectorAll("br").ToList())
        {
            br.Replace(doc.CreateTextNode("\n"));
        }

        var result = new List<Announcement>();
        foreach (var heading in doc.QuerySelectorAll("h2, h3, h4, h5, h6"))
        {
            var announcement = ReadAnnouncement(heading);
            if (announcement is not null)
            {
                result.Add(announcement);
            }
        }

        return result;
    }

    private static Announcement? ReadAnnouncement(IElement heading)
    {
        // The post may sit next to the heading or, if the page wraps each post, next to an ancestor.
        var node = heading;
        for (var level = 0; level < 3 && node is not null; level++, node = node.ParentElement)
        {
            var pieces = new List<string>();
            DateTime? posted = null;
            DateTime? updated = null;
            for (var sibling = node.NextElementSibling; sibling is not null && !IsOrHasHeading(sibling); sibling = sibling.NextElementSibling)
            {
                var text = sibling.TextContent.Trim();
                var marker = MarkerRegex().Match(text);
                if (marker.Success && text.Length - marker.Length < 5)
                {
                    var when = ParseDate(marker.Groups[2].Value);
                    if (marker.Groups[1].Value == "פורסם")
                    {
                        posted = when;
                    }
                    else
                    {
                        updated = when;
                    }
                }
                else if (text.Length > 0)
                {
                    pieces.Add(NewlineRegex().Replace(text, "\n"));
                }
            }

            if (posted is not null || updated is not null)
            {
                return new Announcement(Clean(heading.TextContent), string.Join("\n", pieces), posted, updated);
            }
        }

        return null;
    }

    private static bool IsOrHasHeading(IElement element) =>
        element.LocalName is "h1" or "h2" or "h3" or "h4" or "h5" or "h6" || element.QuerySelector("h1, h2, h3, h4, h5, h6") is not null;

    private static IHtmlDocument Parse(string html) => new HtmlParser().ParseDocument(html ?? string.Empty);

    private static IEnumerable<IHtmlTableElement> Tables(IHtmlDocument doc) => doc.QuerySelectorAll("table").OfType<IHtmlTableElement>();

    private static List<string> HeaderOf(IHtmlTableElement table) =>
        table.Rows.FirstOrDefault()?.Cells.Select(c => Clean(c.TextContent)).ToList() ?? [];

    private static string CellText(IHtmlCollection<IHtmlTableCellElement> cells, int index) =>
        index >= 0 && index < cells.Length ? Clean(cells[index].TextContent) : string.Empty;

    private static string Clean(string text) => SpaceRegex().Replace(text, " ").Trim();

    private static string? Blank(string text) => text.Length == 0 ? null : text;

    private static (string Id, string Name) SplitCourse(string text)
    {
        var match = CourseRegex().Match(text);
        return match.Success ? (match.Groups[1].Value, match.Groups[2].Value.Trim()) : (string.Empty, string.Empty);
    }

    private static (string Id, string Name) PrecedingCourse(IElement table)
    {
        for (var node = (IElement?)table; node is not null; node = node.ParentElement)
        {
            for (var sibling = node.PreviousElementSibling; sibling is not null; sibling = sibling.PreviousElementSibling)
            {
                var text = Clean(sibling.TextContent);
                if (text.Length < 200 && SplitCourse(text) is { Id.Length: > 0 } course)
                {
                    return course;
                }
            }
        }

        return (string.Empty, string.Empty);
    }

    private static int? StudentsDone(string text)
    {
        if (text.Contains("אף אחד", StringComparison.Ordinal))
        {
            return 0;
        }

        var match = DoneRegex().Match(text);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Reads "24/11/2026 23:59" or "7/12/2026, 19:22:53". Text like "no due date" gives null.</summary>
    private static DateTime? ParseDate(string text)
    {
        var match = DateRegex().Match(text);
        return match.Success && DateTime.TryParseExact(match.Value.Replace(",", string.Empty, StringComparison.Ordinal), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    [GeneratedRegex(@"^/(\d{8})/(\d{6})/")]
    private static partial Regex MenuValueRegex();

    [GeneratedRegex(@"^(\d{8})\s*-\s*(.+)$")]
    private static partial Regex CourseRegex();

    [GeneratedRegex(@"(\d+)\s+כבר עשו")]
    private static partial Regex DoneRegex();

    [GeneratedRegex(@"\d{1,2}/\d{1,2}/\d{4}(?:,?\s+\d{1,2}:\d{2}(?::\d{2})?)?")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"(פורסם|עדכון אחרון) ב-\s*(\d{1,2}/\d{1,2}/\d{4}(?:,?\s+\d{1,2}:\d{2}(?::\d{2})?)?)")]
    private static partial Regex MarkerRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();

    [GeneratedRegex(@"[ \t]*\n[ \t]*")]
    private static partial Regex NewlineRegex();
}