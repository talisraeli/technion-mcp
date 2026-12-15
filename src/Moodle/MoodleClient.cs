using System.Globalization;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Options;

namespace TechnionMcp.Moodle;

/// <summary>
/// Thin client for Moodle's REST web service (webservice/rest/server.php).
/// Every call is a POST with the token in the form body, so it never appears in URLs or logs.
/// </summary>
public sealed class MoodleClient(HttpClient http, IOptions<MoodleOptions> options, MoodleSession session)
{
    private readonly MoodleOptions options = options.Value;

    public bool HasToken => !string.IsNullOrWhiteSpace(this.options.Token);

    /// <summary>Builds the flat array form Moodle expects: name[0]=a&name[1]=b.</summary>
    public static IEnumerable<KeyValuePair<string, string>> ArrayArg(string name, IEnumerable<int> values) =>
        values.Select((v, i) => new KeyValuePair<string, string>($"{name}[{i}]", v.ToString(CultureInfo.InvariantCulture)));

    public static KeyValuePair<string, string> Arg(string name, object value) =>
        new(name, Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);

    /// <summary>Calls a Moodle web service function and returns the parsed JSON.</summary>
    /// <param name="function">wsfunction name, e.g. core_webservice_get_site_info.</param>
    /// <param name="args">Arguments in Moodle's flat form, e.g. ("courseids[0]", "42").</param>
    public async Task<JsonNode?> CallAsync(string function, IEnumerable<KeyValuePair<string, string>>? args = null, CancellationToken ct = default)
    {
        if (!HasToken)
        {
            throw new MoodleException("No Moodle token is configured on the server (Moodle__Token). See the README for how to get one.");
        }

        var form = new List<KeyValuePair<string, string>>
        {
            new("wstoken", this.options.Token),
            new("wsfunction", function),
            new("moodlewsrestformat", "json"),
        };
        if (args is not null)
        {
            form.AddRange(args);
        }

        using var response = await http.PostAsync("webservice/rest/server.php", new FormUrlEncodedContent(form), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            throw new MoodleException($"Moodle answered HTTP {(int)response.StatusCode} for {function}.");
        }

        JsonNode? json;
        try
        {
            json = JsonNode.Parse(body);
        }
        catch (Exception)
        {
            throw new MoodleException($"Moodle returned something that isn't JSON for {function}. The site may be down or behind a login page.");
        }

        // Moodle reports errors as a 200 with an "exception" object.
        if (json is JsonObject obj && obj["exception"] is not null)
        {
            var code = obj["errorcode"]?.GetValue<string>();
            var message = obj["message"]?.GetValue<string>() ?? "Unknown Moodle error";
            var hint = code switch
            {
                "invalidtoken" => " The token is wrong or has expired; get a new one (README, step 1).",
                "accessexception" or "webservicesnotenabled" => " This function isn't allowed for your token's service on this site.",
                "servicenotavailable" => " The web service isn't enabled for this account.",
                _ => string.Empty
            };
            throw new MoodleException($"Moodle error in {function} ({code}): {message.TrimEnd('.')}.{hint}", code);
        }

        return json;
    }

    /// <summary>The Moodle user id of the token's owner, read once from core_webservice_get_site_info and kept for the server's lifetime.</summary>
    public async Task<int> GetUserIdAsync(CancellationToken ct = default)
    {
        if (session.UserId is int id)
        {
            return id;
        }

        var info = await CallAsync("core_webservice_get_site_info", ct: ct);
        var userId = info?["userid"]?.GetValue<int>() ?? throw new MoodleException("Moodle didn't return a user id.");
        session.UserId = userId;
        return userId;
    }
}