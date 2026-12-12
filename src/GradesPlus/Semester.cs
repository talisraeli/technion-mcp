using System.Text.RegularExpressions;

namespace TechnionMcp.GradesPlus;

/// <summary>GR++ semester codes: start year of the academic year plus 01 winter, 02 spring, 03 summer.</summary>
public static partial class Semester
{
    /// <summary>The semester running on <paramref name="today"/>: winter Oct to Feb, spring Mar to Jun, summer Jul to Sep.</summary>
    public static string Current(DateTime today) => today.Month switch
    {
        >= 10 => $"{today.Year}01",
        <= 2 => $"{today.Year - 1}01",
        <= 6 => $"{today.Year - 1}02",
        _ => $"{today.Year - 1}03",
    };

    /// <summary>Validates a user-supplied code (it ends up in a URL path), or falls back to the current semester.</summary>
    public static string Normalize(string? semester, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(semester))
        {
            return Current(today);
        }

        var code = semester.Trim();
        return CodeRegex().IsMatch(code)
            ? code
            : throw new GradesPlusException($"'{semester}' isn't a GR++ semester code. Use year plus 01, 02 or 03, e.g. 202601 for winter 2026-27.");
    }

    [GeneratedRegex(@"^\d{4}0[123]$")]
    private static partial Regex CodeRegex();
}