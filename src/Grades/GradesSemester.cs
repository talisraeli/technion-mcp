using System.Text.RegularExpressions;

namespace TechnionMcp.Grades;

/// <summary>Semester codes, the same as GR++: start year of the academic year plus 01 winter, 02 spring, 03 summer.
/// The grades site labels them "03/2025", which is code 202503.</summary>
public static partial class GradesSemester
{
    public static string FromSite(string label)
    {
        var parts = label.Trim().Split('/');
        return parts.Length == 2 ? parts[1] + parts[0] : label.Trim();
    }

    /// <summary>Validates a user-supplied code, or returns null for "no filter".</summary>
    public static string? Normalize(string? semester)
    {
        if (string.IsNullOrWhiteSpace(semester))
        {
            return null;
        }

        var code = semester.Trim();
        return CodeRegex().IsMatch(code)
            ? code
            : throw new GradesException($"'{semester}' isn't a semester code. Use year plus 01, 02 or 03, e.g. 202503 for summer 2025/26.");
    }

    [GeneratedRegex(@"^\d{4}0[123]$")]
    private static partial Regex CodeRegex();
}