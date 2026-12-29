using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace TechnionMcp.Tools;

/// <summary>Small helpers for reading Moodle's loosely typed JSON and writing compact answers.</summary>
internal static class Json
{
    private static readonly JsonSerializerOptions Options = new()
    {
        TypeInfoResolver = ToolJson.Default,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,

        // Keep Hebrew course names readable instead of \u05xx escapes.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Write(object value) => JsonSerializer.Serialize(value, Options.GetTypeInfo(value.GetType()));

    public static string? Str(JsonNode? node) => node switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v => v.ToJsonString(),
        _ => node.ToJsonString(),
    };

    public static long? Long(JsonNode? node)
    {
        if (node is not JsonValue v)
        {
            return null;
        }

        if (v.TryGetValue<long>(out var l))
        {
            return l;
        }

        if (v.TryGetValue<double>(out var d))
        {
            return (long)d;
        }

        if (v.TryGetValue<bool>(out var b))
        {
            return b ? 1 : 0;
        }

        return v.TryGetValue<string>(out var s) && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : null;
    }

    public static int? Int(JsonNode? node) => Long(node) is long l ? (int)l : null;

    public static bool Bool(JsonNode? node) => Long(node) is long l && l != 0;

    public static IEnumerable<JsonNode> Items(JsonNode? node) =>
        node is JsonArray a ? a.Where(n => n is not null).Select(n => n!) : [];
}