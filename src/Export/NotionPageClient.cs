using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Microsoft.Extensions.Options;

namespace TechnionMcp.Export;

/// <summary>Replaces the content of one Notion page. The token goes only in the Authorization header.</summary>
public sealed partial class NotionPageClient(HttpClient http, IOptions<NotionOptions> options, ExportDelay delay)
{
    public const string BaseUrl = "https://api.notion.com/";

    /// <summary>The first version whose Markdown endpoints default to Notion-flavored Markdown (v2).</summary>
    private const string ApiVersion = "2026-12-01";

    private const int Attempts = 3;

    /// <summary>Takes a page id with or without dashes, or a page link, and returns the bare 32-digit id. Null when there is none.</summary>
    public static string? ParsePageId(string? pageIdOrLink)
    {
        var path = (pageIdOrLink ?? string.Empty).Trim().Split('?', '#')[0].TrimEnd('/');
        var match = PageIdRegex().Match(path[(path.LastIndexOf('/') + 1)..].Replace("-", string.Empty, StringComparison.Ordinal));
        return match.Success ? match.Value.ToLowerInvariant() : null;
    }

    /// <summary>Replaces everything on the page. Notion refuses if that would delete a child page or database.</summary>
    public async Task ReplaceAsync(string markdown, CancellationToken ct = default)
    {
        var pageId = ParsePageId(options.Value.PageId) ?? throw new NotionException("Notion__PageId isn't a Notion page id or page link.");
        var body = new JsonObject
        {
            ["type"] = "replace_content",
            ["replace_content"] = new JsonObject { ["new_str"] = markdown, ["allow_deleting_content"] = false },
        }.ToJsonString();

        for (var attempt = 1; ; attempt++)
        {
            var (error, retryAfter) = await TryReplaceAsync(pageId, body, ct);
            if (error is null)
            {
                return;
            }

            if (retryAfter is not { } wait || attempt == Attempts)
            {
                throw new NotionException(error);
            }

            await delay(wait, ct);
        }
    }

    [GeneratedRegex("[0-9a-fA-F]{32}$")]
    private static partial Regex PageIdRegex();

    private static async Task<string> ExplainAsync(HttpResponseMessage response, CancellationToken ct) => response.StatusCode switch
    {
        HttpStatusCode.Unauthorized => "Notion rejected the token. Check Notion__Token.",
        HttpStatusCode.Forbidden => "The Notion connection may not edit this page. Give it the update content capability.",
        HttpStatusCode.NotFound => "Notion can't find the page. Check Notion__PageId and that the page is shared with the connection.",
        var status => $"Notion answered HTTP {(int)status}{await DetailAsync(response, ct)}",
    };

    private static async Task<string> DetailAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var message = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))?["message"]?.GetValue<string>();
            return message is null ? "." : ": " + (message.Length <= 300 ? message : message[..300] + "…");
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
        {
            return ".";
        }
    }

    /// <summary>One try. RetryAfter is set only when trying again can help. Replacing twice gives the same page, so a retry is safe.</summary>
    private async Task<(string? Error, TimeSpan? RetryAfter)> TryReplaceAsync(string pageId, string body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"v1/pages/{pageId}/markdown");
        request.Headers.Authorization = new("Bearer", options.Value.Token.Trim());
        request.Headers.Add("Notion-Version", ApiVersion);
        request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                return (null, null);
            }

            var canRetry = response.StatusCode is HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
            var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5);
            return (await ExplainAsync(response, ct), canRetry ? TimeSpan.FromSeconds(Math.Clamp(wait.TotalSeconds, 1, 60)) : null);
        }
        catch (HttpRequestException)
        {
            return ("Couldn't reach Notion.", TimeSpan.FromSeconds(5));
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return ("Notion took too long to answer.", TimeSpan.FromSeconds(5));
        }
    }
}