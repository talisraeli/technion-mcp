using TechnionMcp.Grades;
using TechnionMcp.GradesPlus;
using TechnionMcp.Moodle;

namespace TechnionMcp;

/// <summary>Registers the clients for the Technion sites. The MCP server and the export command both use it.</summary>
internal static class SiteServices
{
    public static IServiceCollection AddTechnionSites(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<MoodleOptions>(config.GetSection("Moodle"));
        services.Configure<GradesPlusOptions>(config.GetSection("GradesPlus"));
        services.Configure<GradesOptions>(config.GetSection("Grades"));
        var moodle = config.GetSection("Moodle").Get<MoodleOptions>() ?? new();
        var gradesPlus = config.GetSection("GradesPlus").Get<GradesPlusOptions>() ?? new();
        var grades = config.GetSection("Grades").Get<GradesOptions>() ?? new();

        // Fail fast on settings that would leave the program useless.
        if (string.IsNullOrWhiteSpace(moodle.BaseUrl))
        {
            throw new InvalidOperationException("Set Moodle__BaseUrl, e.g. https://moodle25.technion.ac.il");
        }

        if (string.IsNullOrWhiteSpace(moodle.Token) && string.IsNullOrWhiteSpace(moodle.CalendarExportUrl) && !gradesPlus.IsConfigured && !grades.IsConfigured)
        {
            throw new InvalidOperationException("Set Moodle__Token (or Moodle__CalendarExportUrl), GradesPlus__Username and GradesPlus__Password, or Grades__Username and Grades__Password.");
        }

        // Throws on an unknown zone, so a typo stops the program instead of shifting every date by hours.
        TimeFormat.FindZone(moodle.TimeZone);

        services.AddSingleton<MoodleSession>();
        services.AddHttpClient<MoodleClient>(http => Setup(http, moodle.BaseUrl));
        services.AddHttpClient<CalendarFeedClient>(http => http.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<GradesPlusSession>();
        services.AddHttpClient<GradesPlusClient>(http => Setup(http, gradesPlus.BaseUrl));
        services.AddSingleton<GradesSession>();
        services.AddHttpClient<GradesClient>(http => Setup(http, grades.BaseUrl))
            .ConfigurePrimaryHttpMessageHandler(sp => new HttpClientHandler { UseCookies = true, CookieContainer = sp.GetRequiredService<GradesSession>().Cookies });
        services.AddSingleton<TimeFormat>();
        return services;
    }

    private static void Setup(HttpClient http, string baseUrl)
    {
        http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
        http.Timeout = TimeSpan.FromSeconds(30);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("technion-mcp/1.0");
    }
}