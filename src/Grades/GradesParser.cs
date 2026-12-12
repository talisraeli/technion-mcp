using System.Globalization;
using System.Text.RegularExpressions;

using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace TechnionMcp.Grades;

/// <summary>Pure HTML to records conversion for the Technion grades site. The grade table is read by header text,
/// not column position. Pages without data give empty lists, never errors.</summary>
public static partial class GradesParser
{
    public static bool IsLoginPage(string html)
    {
        var doc = Parse(html);
        return doc.QuerySelector("input[name=Usertxt]") is not null && doc.QuerySelector("input[name=Passwordtxt]") is not null;
    }

    /// <summary>The hidden ASP.NET WebForms state (__VIEWSTATE and friends) that every login post must echo back.</summary>
    public static IReadOnlyDictionary<string, string> ParseLoginFields(string html)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var input in Parse(html).QuerySelectorAll("input[type=hidden]"))
        {
            if (input.GetAttribute("name") is { Length: > 0 } name)
            {
                fields[name] = input.GetAttribute("value") ?? string.Empty;
            }
        }

        return fields;
    }

    /// <summary>The course menu, in the site's order (newest semester first).</summary>
    public static IReadOnlyList<GradesCourse> ParseCourses(string html)
    {
        var courses = new List<GradesCourse>();
        foreach (var semester in Parse(html).QuerySelectorAll("li.sem"))
        {
            var code = GradesSemester.FromSite(semester.GetAttribute("data-sem") ?? string.Empty);
            foreach (var link in semester.QuerySelectorAll("a.ga-course"))
            {
                var text = CourseTextRegex().Match(Clean(link.TextContent));
                var id = CourseIdRegex().Match(link.GetAttribute("href") ?? string.Empty);
                if (text.Success && id.Success)
                {
                    courses.Add(new GradesCourse(code, text.Groups[1].Value, text.Groups[2].Value.PadLeft(8, '0'), text.Groups[3].Value, id.Groups[1].Value));
                }
            }
        }

        return courses;
    }

    public static IReadOnlyList<GradeEntry> ParseCourseGrades(string html)
    {
        var result = new List<GradeEntry>();
        if (Parse(html).QuerySelector("table#cBody_GV_StudentGrade") is not IHtmlTableElement table || table.Rows.FirstOrDefault() is not { } head)
        {
            return result;
        }

        var header = head.Cells.Select(c => Squash(c.TextContent)).ToList();
        var task = header.IndexOf("משימה");
        var grade = header.IndexOf("ציון");
        if (task < 0 || grade < 0)
        {
            return result;
        }

        var category = header.IndexOf("קטגוריה");
        var exam = header.IndexOf("תאריךהבחינה");
        var published = header.IndexOf("תאריךפרסוםציון");
        var scan = header.IndexOf("Scan");
        var scanDate = header.IndexOf("ScanDate");
        var calculated = header.IndexOf("משימהמחושבת");
        var histogram = header.IndexOf("הִיסְטוֹגְרָמָה");

        foreach (var row in table.QuerySelectorAll("tbody > tr"))
        {
            var cells = row.Children;
            var name = Text(cells, task);
            if (name.Length == 0)
            {
                continue;
            }

            result.Add(new GradeEntry(
                name,
                Text(cells, category),
                NullIfEmpty(Text(cells, grade)),
                ParseDate(Text(cells, exam)),
                ParseDate(Text(cells, published)),
                Has(cells, scan, "a"),
                ParseDate(Text(cells, scanDate)),
                Has(cells, calculated, "img"),
                HistogramIdOf(cells, histogram)));
        }

        return result;
    }

    /// <summary>The statistics table and chart image of a chart page, or null when the page has no statistics.</summary>
    public static GradeHistogram? ParseHistogram(string html)
    {
        var doc = Parse(html);
        if (doc.QuerySelector("table#gvChart") is not IHtmlTableElement table
            || table.Rows.FirstOrDefault() is not { } head
            || table.QuerySelector("tbody > tr") is not { } row)
        {
            return null;
        }

        var header = head.Cells.Select(c => Squash(c.TextContent)).ToList();
        var cells = row.Children;
        string Cell(string name) => Text(cells, header.IndexOf(name));

        var (passed, failed) = PassFailRegex().Match(Cell("Pass/Fail")) is { Success: true } pf
            ? (int.Parse(pf.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(pf.Groups[2].Value, CultureInfo.InvariantCulture))
            : ((int?)null, (int?)null);
        var (iqr, q3, q1) = IqrRegex().Match(Cell("IQR=Q3-Q1")) is { Success: true } iq
            ? (Number(iq.Groups[1].Value), Number(iq.Groups[2].Value), Number(iq.Groups[3].Value))
            : (null, null, null);

        var statistics = new GradeStatistics(
            Whole(Cell("Students")),
            passed,
            failed,
            Number(Cell("Pass(%)")),
            Number(Cell("Yourlocation")),
            Number(Cell("Min")),
            Number(Cell("Max")),
            Number(Cell("Average")),
            Number(Cell("Median")),
            Number(Cell("STD")),
            iqr,
            q1,
            q3);

        var src = doc.QuerySelector("img[src*=ChartImg]")?.GetAttribute("src")?.Trim() ?? string.Empty;
        return new GradeHistogram(statistics, ChartImageRegex().IsMatch(src) ? src.TrimStart('/') : null);
    }

    private static IHtmlDocument Parse(string html) => new HtmlParser().ParseDocument(html ?? string.Empty);

    private static string Clean(string text) => WhitespaceRegex().Replace(text, " ").Trim();

    private static string Squash(string text) => WhitespaceRegex().Replace(text, string.Empty);

    private static string Text(IHtmlCollection<IElement> cells, int index) => index >= 0 && index < cells.Length ? Clean(cells[index].TextContent) : string.Empty;

    private static bool Has(IHtmlCollection<IElement> cells, int index, string selector) => index >= 0 && index < cells.Length && cells[index].QuerySelector(selector) is not null;

    private static string? HistogramIdOf(IHtmlCollection<IElement> cells, int index) =>
        index >= 0 && index < cells.Length && ChartIdRegex().Match(cells[index].QuerySelector("a")?.GetAttribute("href") ?? string.Empty) is { Success: true } m
            ? m.Groups[1].Value
            : null;

    private static double? Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static int? Whole(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;

    private static DateTime? ParseDate(string text) =>
        DateTime.TryParseExact(text, "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"^(\d+)\s+(\d+)\s+(.+)$")]
    private static partial Regex CourseTextRegex();

    [GeneratedRegex(@"^(\d+)/(\d+)$")]
    private static partial Regex PassFailRegex();

    [GeneratedRegex(@"^([\d.]+)=([\d.]+)-([\d.]+)$")]
    private static partial Regex IqrRegex();

    [GeneratedRegex(@"tID=(\d+)")]
    private static partial Regex ChartIdRegex();

    [GeneratedRegex(@"^/?ChartImg\.axd(\?[A-Za-z0-9_.=&%\-]*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex ChartImageRegex();

    [GeneratedRegex(@"cID=(\d+)")]
    private static partial Regex CourseIdRegex();
}