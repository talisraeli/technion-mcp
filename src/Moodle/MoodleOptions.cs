namespace TechnionMcp.Moodle;

/// <summary>Settings for the Moodle site. Bound from the "Moodle" config section
/// (env vars: Moodle__BaseUrl, Moodle__Token, Moodle__CalendarExportUrl, Moodle__TimeZone).</summary>
public sealed class MoodleOptions
{
    /// <summary>Gets or sets root URL of the Moodle site, e.g. https://moodle25.technion.ac.il.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets personal web service token (moodle_mobile_app service). Never commit it.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>Gets or sets optional: the calendar export (iCal) URL from Moodle's Calendar > Export page.
    /// Works even if web service tokens are not available.</summary>
    public string CalendarExportUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets iANA time zone used when formatting dates for the model.</summary>
    public string TimeZone { get; set; } = "Asia/Jerusalem";
}