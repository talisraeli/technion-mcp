using System.Text.RegularExpressions;

using Microsoft.Extensions.Options;

namespace TechnionMcp.Moodle;

/// <summary>Turns Moodle's unix timestamps and HTML into text a model reads well.</summary>
public sealed partial class TimeFormat(IOptions<MoodleOptions> options)
{
    private readonly TimeZoneInfo zone = FindZone(options.Value.TimeZone);

    public DateTimeOffset Now => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);

    /// <summary>Strips tags and collapses whitespace; cuts long text so tool answers stay small.</summary>
    public static string? PlainText(string? html, int maxLength = 600)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var text = System.Net.WebUtility.HtmlDecode(TagRegex().Replace(html, " "));
        text = SpaceRegex().Replace(text, " ").Trim();
        return text.Length == 0 ? null : text.Length <= maxLength ? text : text[..maxLength] + "…";
    }

    /// <summary>ISO 8601 with the local offset, e.g. 2026-12-14T23:59:00+02:00. Null for 0 (Moodle's "not set").</summary>
    public string? FromUnix(long? seconds)
    {
        if (seconds is null or <= 0)
        {
            return null;
        }

        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(seconds.Value), zone);
        return local.ToString("yyyy-MM-dd'T'HH:mm:sszzz");
    }

    /// <summary>ISO 8601 for a wall-clock time shown on a site in the configured zone (GR++ prints local times). Null stays null.</summary>
    public string? FromLocal(DateTime? local) =>
        local is null ? null : new DateTimeOffset(local.Value, zone.GetUtcOffset(local.Value)).ToString("yyyy-MM-dd'T'HH:mm:sszzz");

    public string? FromUtc(DateTimeOffset? value) =>
        value is null ? null : TimeZoneInfo.ConvertTime(value.Value, zone).ToString("yyyy-MM-dd'T'HH:mm:sszzz");

    /// <summary>Finds the configured zone. An unknown id is an error rather than a silent UTC, which would shift every date by hours.</summary>
    internal static TimeZoneInfo FindZone(string? id) =>
        !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            ? zone
            : throw new InvalidOperationException($"Moodle__TimeZone '{id}' isn't a known time zone. Use an IANA id such as Asia/Jerusalem.");

    [GeneratedRegex("<[^>]+>")] private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")] private static partial Regex SpaceRegex();
}