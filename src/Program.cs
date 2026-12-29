using TechnionMcp;
using TechnionMcp.Export;
using TechnionMcp.Tools;

// Helper commands: `dotnet run -- decode-token "<link>"`, `dotnet run -- new-key` and `dotnet run -- export`.
if (args.Length > 0 && args[0] == "decode-token")
{
    return args.Length > 1 ? TokenTools.Decode(args[1]) : TokenTools.Decode(Console.ReadLine() ?? string.Empty);
}

if (args.Length > 0 && args[0] == "new-key")
{
    return TokenTools.NewKey();
}

if (args.Length > 0 && args[0] == "export")
{
    return await ExportCommand.RunAsync(args[1..]);
}

var builder = WebApplication.CreateBuilder(args);

var accessKey = builder.Configuration["Mcp:AccessKey"];

builder.Services.AddTechnionSites(builder.Configuration);

// Without a strong key the server would be open.
if (string.IsNullOrWhiteSpace(accessKey) || accessKey.Length < 24)
{
    throw new InvalidOperationException("Set Mcp__AccessKey to a long random value (run: dotnet run -- new-key).");
}

builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new() { Name = "technion-mcp", Version = "1.0.0" };
        options.ServerInstructions =
            "Read-only access to the user's own Technion Moodle (moodle_list_courses, moodle_get_upcoming_deadlines, ...) GR++ CS grades site (grp_ tools) and the Technion grades site (grades_ tools). " +
            "Start with moodle_list_courses (Moodle) grp_list_courses (GR++) or grades_list_courses (Technion grades site) to get course ids. " +
            "Dates are in the site's local time with an offset. Nothing here can submit, post or change anything.";
    })
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools<MoodleTools>()
    .WithTools<GradesPlusTools>()
    .WithTools<GradesTools>();

// /health answers with a string, and Native AOT needs its JSON code registered too.
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, ToolJson.Default));

var app = builder.Build();

// The key check runs before routing so the /k/{key}/mcp form can be rewritten to /mcp.
app.UseMiddleware<AccessKeyMiddleware>();
app.UseRouting();
app.MapGet("/health", () => Results.Ok("ok"));
app.MapMcp("/mcp");

app.Run();
return 0;