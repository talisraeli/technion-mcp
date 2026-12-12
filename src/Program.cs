using TechnionMcp;
using TechnionMcp.GradesPlus;
using TechnionMcp.Moodle;
using TechnionMcp.Tools;

// Helper commands: `dotnet run -- decode-token "<link>"` and `dotnet run -- new-key`.
if (args.Length > 0 && args[0] == "decode-token")
{
    return args.Length > 1 ? TokenTools.Decode(args[1]) : TokenTools.Decode(Console.ReadLine() ?? string.Empty);
}

if (args.Length > 0 && args[0] == "new-key")
{
    return TokenTools.NewKey();
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<MoodleOptions>(builder.Configuration.GetSection("Moodle"));
builder.Services.Configure<GradesPlusOptions>(builder.Configuration.GetSection("GradesPlus"));
var moodleOptions = builder.Configuration.GetSection("Moodle").Get<MoodleOptions>() ?? new();
var gradesPlusOptions = builder.Configuration.GetSection("GradesPlus").Get<GradesPlusOptions>() ?? new();
var accessKey = builder.Configuration["Mcp:AccessKey"];

// Fail fast on settings that would leave the server useless or open.
if (string.IsNullOrWhiteSpace(moodleOptions.BaseUrl))
{
    throw new InvalidOperationException("Set Moodle__BaseUrl, e.g. https://moodle25.technion.ac.il");
}

if (string.IsNullOrWhiteSpace(moodleOptions.Token) && string.IsNullOrWhiteSpace(moodleOptions.CalendarExportUrl) && !gradesPlusOptions.IsConfigured)
{
    throw new InvalidOperationException("Set Moodle__Token (or Moodle__CalendarExportUrl), or GradesPlus__Username and GradesPlus__Password.");
}

if (string.IsNullOrWhiteSpace(accessKey) || accessKey.Length < 24)
{
    throw new InvalidOperationException("Set Mcp__AccessKey to a long random value (run: dotnet run -- new-key).");
}

builder.Services.AddHttpClient<MoodleClient>(http =>
{
    http.BaseAddress = new Uri(moodleOptions.BaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(30);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("technion-mcp/1.0");
});
builder.Services.AddHttpClient<CalendarFeedClient>(http => http.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddSingleton<GradesPlusSession>();
builder.Services.AddHttpClient<GradesPlusClient>(http =>
{
    http.BaseAddress = new Uri(gradesPlusOptions.BaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(30);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("technion-mcp/1.0");
});
builder.Services.AddSingleton<TimeFormat>();

builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new() { Name = "technion-mcp", Version = "1.0.0" };
        options.ServerInstructions =
            "Read-only access to the user's own Technion Moodle (list_courses, get_upcoming_deadlines, ...) and GR++ CS grades site (grp_ tools). " +
            "Start with list_courses (Moodle) or grp_list_courses (GR++) to get course ids. " +
            "Dates are in the site's local time with an offset. Nothing here can submit, post or change anything.";
    })
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools<MoodleTools>()
    .WithTools<GradesPlusTools>();

var app = builder.Build();

// The key check runs before routing so the /k/{key}/mcp form can be rewritten to /mcp.
app.UseMiddleware<AccessKeyMiddleware>();
app.UseRouting();
app.MapGet("/health", () => Results.Ok("ok"));
app.MapMcp("/mcp");

app.Run();
return 0;