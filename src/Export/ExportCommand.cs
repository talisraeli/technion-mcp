using System.Reflection;
using System.Text;

using TechnionMcp.Tools;

namespace TechnionMcp.Export;

/// <summary>
/// The export command: reads Moodle and GR++ from this computer and saves the result to a private Notion page.
/// It is for a computer in Israel, since the Technion sites don't answer from abroad.
/// </summary>
public static class ExportCommand
{
    /// <summary>Everything was read and saved.</summary>
    public const int Complete = 0;

    /// <summary>Saved, but part of a site is missing.</summary>
    public const int Incomplete = 1;

    /// <summary>Nothing was saved.</summary>
    public const int NotSaved = 2;

    private const string Usage = "Usage: export [--print]   Saves to the Notion page. With --print, writes to the console and sends nothing.";

    private const int ReadAttempts = 3;

    /// <summary>A computer that has just woken up may need a moment to get back online.</summary>
    private static readonly TimeSpan ReadRetryDelay = TimeSpan.FromSeconds(30);

    public static async Task<int> RunAsync(string[] args)
    {
        // Settings come from user secrets in every environment, so a scheduled task needs no flags.
        // The base directory is used because Task Scheduler starts programs in System32.
        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddUserSecrets(Assembly.GetExecutingAssembly(), optional: true)
            .AddEnvironmentVariables()
            .Build();

        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            await using var services = BuildServices(config);
            return await RunAsync(args, services, Console.Out, Console.Error);
        }
        catch (InvalidOperationException ex)
        {
            await Console.Error.WriteLineAsync(ex.Message);
            return NotSaved;
        }
    }

    /// <summary>No logging provider is added, so no request URL (GR++ keeps its session in it) can reach a log.</summary>
    internal static ServiceProvider BuildServices(IConfiguration config, Action<IServiceCollection>? customize = null)
    {
        var services = new ServiceCollection();
        services.AddTechnionSites(config);
        services.Configure<NotionOptions>(config.GetSection("Notion"));
        services.AddHttpClient<NotionPageClient>(http =>
        {
            http.BaseAddress = new Uri(NotionPageClient.BaseUrl);
            http.Timeout = TimeSpan.FromSeconds(100);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("technion-mcp/1.0");
        });
        services.AddSingleton<ExportDelay>(Task.Delay);
        services.AddTransient<MoodleTools>();
        services.AddTransient<GradesPlusTools>();
        services.AddTransient<SiteExporter>();
        customize?.Invoke(services);
        return services.BuildServiceProvider();
    }

    internal static async Task<int> RunAsync(string[] args, IServiceProvider services, TextWriter output, TextWriter error, CancellationToken ct = default)
    {
        var print = args is ["--print"];
        if (!print && args.Length > 0)
        {
            await error.WriteLineAsync(Usage);
            return NotSaved;
        }

        // Check before reading, so a missing setting shows at once.
        var notion = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<NotionOptions>>().Value;
        if (!print && !notion.IsConfigured)
        {
            await error.WriteLineAsync("Set Notion__Token and Notion__PageId, or use export --print to only show the result.");
            return NotSaved;
        }

        var snapshot = await ReadAsync(services, ct);
        foreach (var source in snapshot.Sources)
        {
            // To stderr, so `export --print > file` holds only the document.
            await error.WriteLineAsync($"{source.Name}: {ExportDocument.Name(source.Status)}{(source.Error is null ? string.Empty : ". " + source.Error)}");
        }

        if (!snapshot.HasData)
        {
            await error.WriteLineAsync("Nothing was read, so the last export was left as it is.");
            return NotSaved;
        }

        var document = ExportDocument.Write(snapshot);
        if (print)
        {
            await output.WriteLineAsync(document);
        }
        else
        {
            try
            {
                await services.GetRequiredService<NotionPageClient>().ReplaceAsync(document, ct);
            }
            catch (NotionException ex)
            {
                await error.WriteLineAsync(ex.Message);
                return NotSaved;
            }

            await error.WriteLineAsync($"Saved to Notion, exported at {snapshot.ExportedAt}.");
        }

        return snapshot.IsComplete ? Complete : Incomplete;
    }

    private static async Task<Snapshot> ReadAsync(IServiceProvider services, CancellationToken ct)
    {
        var exporter = services.GetRequiredService<SiteExporter>();
        var delay = services.GetRequiredService<ExportDelay>();
        for (var attempt = 1; ; attempt++)
        {
            var snapshot = await exporter.ReadAsync(ct);
            if (snapshot.HasData || attempt == ReadAttempts || snapshot.Sources.All(s => s.Status is SourceStatus.NotConfigured))
            {
                return snapshot;
            }

            await delay(ReadRetryDelay, ct);
        }
    }
}