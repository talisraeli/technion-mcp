using System.Text;
using System.Text.Json.Nodes;

using TechnionMcp.Tools;

namespace TechnionMcp.Export;

/// <summary>
/// Writes a snapshot as Markdown for the Notion page. Text from the sites stays inside JSON code blocks, so nothing a
/// course post says can turn into Notion formatting, links or mentions.
/// </summary>
public static class ExportDocument
{
    public static string Write(Snapshot snapshot)
    {
        var status = new JsonObject { ["exportedAt"] = snapshot.ExportedAt };
        foreach (var source in snapshot.Sources)
        {
            var entry = new JsonObject { ["status"] = Name(source.Status) };
            if (source.Error is not null)
            {
                entry["error"] = source.Error;
            }

            status[source.Name] = entry;
        }

        var text = new StringBuilder();
        text.Append("Written by technion-mcp's export command. Each run replaces this whole page.\n\n");
        AppendBlock(text, "export_status", status);
        foreach (var section in snapshot.Sources.SelectMany(s => s.Sections))
        {
            AppendBlock(text, section.Tool, section.Data);
        }

        return text.ToString();
    }

    /// <summary>The name that the document and the console use for a status.</summary>
    public static string Name(SourceStatus status) => status switch
    {
        SourceStatus.Ok => "ok",
        SourceStatus.Partial => "partial",
        SourceStatus.Failed => "failed",
        _ => "not configured",
    };

    private static void AppendBlock(StringBuilder text, string title, JsonNode data) =>
        text.Append("## ").Append(title).Append("\n\n```json\n").Append(Lines(data)).Append("\n```\n\n");

    /// <summary>One line per array item. JSON escapes line breaks inside strings, so no line can start with the closing fence.</summary>
    private static string Lines(JsonNode data) =>
        data is JsonArray { Count: > 0 } items
            ? "[\n" + string.Join(",\n", items.Select(i => i is null ? "null" : Json.Write(i))) + "\n]"
            : Json.Write(data);
}