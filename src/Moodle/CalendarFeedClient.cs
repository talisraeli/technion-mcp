using System.Globalization;

using Microsoft.Extensions.Options;

namespace TechnionMcp.Moodle;

/// <summary>
/// Reads Moodle's calendar export (Calendar > Export calendar > Get calendar URL).
/// This route needs no web service token, so it still works if the site doesn't hand tokens to students.
/// </summary>
public sealed class CalendarFeedClient(HttpClient http, IOptions<MoodleOptions> options)
{
    private readonly string url = options.Value.CalendarExportUrl;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(url);

    /// <summary>Minimal RFC 5545 reader: unfolds lines and reads the VEVENT fields Moodle writes.</summary>
    public static IReadOnlyList<CalendarFeedEvent> Parse(string ics)
    {
        // Unfold: a line that starts with a space or tab continues the previous one.
        var lines = new List<string>();
        foreach (var raw in ics.Replace("\r\n", "\n").Split('\n'))
        {
            if ((raw.StartsWith(' ') || raw.StartsWith('\t')) && lines.Count > 0)
            {
                lines[^1] += raw[1..];
            }
            else
            {
                lines.Add(raw);
            }
        }

        var events = new List<CalendarFeedEvent>();
        Dictionary<string, (string Params, string Value)>? current = null;
        foreach (var line in lines)
        {
            if (line == "BEGIN:VEVENT")
            {
                current = [with(StringComparer.OrdinalIgnoreCase)];
                continue;
            }

            if (line == "END:VEVENT" && current is not null)
            {
                events.Add(new CalendarFeedEvent(
                    Uid: Get(current, "UID") ?? string.Empty,
                    Summary: Unescape(Get(current, "SUMMARY")) ?? "(no title)",
                    Course: Unescape(Get(current, "CATEGORIES")),
                    Start: ParseDate(current, "DTSTART"),
                    End: ParseDate(current, "DTEND"),
                    Description: TimeFormat.PlainText(Unescape(Get(current, "DESCRIPTION")), 400)));
                current = null;
                continue;
            }

            if (current is null)
            {
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var head = line[..colon];
            var semi = head.IndexOf(';');
            var name = semi < 0 ? head : head[..semi];
            var parameters = semi < 0 ? string.Empty : head[(semi + 1)..];
            current[name] = (parameters, line[(colon + 1)..]);
        }

        return events;
    }

    public async Task<IReadOnlyList<CalendarFeedEvent>> GetEventsAsync(CancellationToken ct = default)
    {
        if (!IsConfigured)
        {
            throw new MoodleException("No calendar export URL is configured on the server (Moodle__CalendarExportUrl).");
        }

        using var response = await http.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new MoodleException($"The calendar export answered HTTP {(int)response.StatusCode}. The export link may have expired; make a new one in Moodle.");
        }

        var text = await response.Content.ReadAsStringAsync(ct);
        return !text.Contains("BEGIN:VCALENDAR", StringComparison.Ordinal)
            ? throw new MoodleException("The calendar export URL didn't return an iCal file. Check the link.")
            : Parse(text);
    }

    private static string? Get(Dictionary<string, (string Params, string Value)> e, string key) =>
        e.TryGetValue(key, out var v) ? v.Value : null;

    private static string? Unescape(string? value) =>
        value?.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");

    private static DateTimeOffset? ParseDate(Dictionary<string, (string Params, string Value)> e, string key)
    {
        if (!e.TryGetValue(key, out var v))
        {
            return null;
        }

        var value = v.Value.Trim();

        // Moodle writes UTC times (…Z). Date-only values (VALUE=DATE) are all-day events.
        if (DateTimeOffset.TryParseExact(
            value,
            "yyyyMMdd'T'HHmmss'Z'",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var utc))
        {
            return utc;
        }

        if (DateTimeOffset.TryParseExact(
            value,
            "yyyyMMdd'T'HHmmss",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,
            out var floating))
        {
            return floating;
        }

        return DateTimeOffset.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : null;
    }
}