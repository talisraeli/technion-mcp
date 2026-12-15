using System.Text.RegularExpressions;

using Microsoft.Extensions.Options;

namespace TechnionMcp.GradesPlus;

/// <summary>
/// Signs in to GR++ with the configured Technion account and fetches its pages. GR++ keeps the session in a
/// COOKIE=... URL parameter, so that token is treated like a password: it is never logged or put in an error.
/// </summary>
public sealed partial class GradesPlusClient(HttpClient http, IOptions<GradesPlusOptions> options, GradesPlusSession session)
{
    /// <summary>After a rejected login, wait this long before trying again so a wrong password can't lock the account.</summary>
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(5);

    public bool IsConfigured => options.Value.IsConfigured;

    /// <summary>Fetches a logged-in page, e.g. "homeworks/202601/". Logs in first, and once more if the session expired.</summary>
    public async Task<string> GetPageAsync(string path, CancellationToken ct = default)
    {
        if (!IsConfigured)
        {
            throw new GradesPlusException("GR++ isn't configured on the server. Set GradesPlus__Username and GradesPlus__Password.");
        }

        try
        {
            var token = await EnsureSessionAsync(stale: null, ct);
            var html = await FetchAsync(path, token, ct);
            if (!GradesPlusParser.IsLoginPage(html))
            {
                return html;
            }

            // The session expired. Others may already have renewed it; only re-login if the token is still the old one.
            token = await EnsureSessionAsync(stale: token, ct);
            html = await FetchAsync(path, token, ct);
            return GradesPlusParser.IsLoginPage(html) ? throw new GradesPlusException("GR++ kept asking to sign in again.") : html;
        }
        catch (HttpRequestException)
        {
            // Deliberately drops the original message: it could carry the request URL, which holds the session token.
            throw new GradesPlusException("Couldn't reach GR++.");
        }
    }

    [GeneratedRegex(@"COOKIE=([A-Za-z0-9]+)")]
    private static partial Regex TokenRegex();

    private async Task<string> FetchAsync(string path, string token, CancellationToken ct)
    {
        using var response = await http.GetAsync($"{path.TrimStart('/')}?COOKIE={Uri.EscapeDataString(token)}", ct);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadAsStringAsync(ct)
            : throw new GradesPlusException($"GR++ answered HTTP {(int)response.StatusCode}.");
    }

    private async Task<string> EnsureSessionAsync(string? stale, CancellationToken ct)
    {
        await session.Gate.WaitAsync(ct);
        try
        {
            if (session.LastFailure is { } failure && DateTimeOffset.UtcNow - session.LastFailureAt < RetryAfterFailure)
            {
                throw new GradesPlusException(failure);
            }

            if (session.Token is { } current && current != stale)
            {
                return current;
            }

            try
            {
                session.Token = await LoginAsync(ct);
                session.LastFailure = null;
                return session.Token;
            }
            catch (GradesPlusException ex) when (ex.CredentialsRejected)
            {
                // Only a rejected password starts the lockout; a transient error (HTTP 5xx, odd page) is retried on the next call.
                session.Token = null;
                session.LastFailure = ex.Message;
                session.LastFailureAt = DateTimeOffset.UtcNow;
                throw;
            }
        }
        finally
        {
            session.Gate.Release();
        }
    }

    private async Task<string> LoginAsync(CancellationToken ct)
    {
        var form = new FormUrlEncodedContent(
        [
            new("Login", "1"),
            new("Course", string.Empty),
            new("Page", string.Empty),
            new("SEM", string.Empty),
            new("Username", options.Value.Username),
            new("Password", options.Value.Password),
            new("submit", "proceed"),
        ]);

        using var response = await http.PostAsync("/", form, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new GradesPlusException($"GR++ answered HTTP {(int)response.StatusCode} to the sign-in.");
        }

        if (GradesPlusParser.IsLoginPage(body))
        {
            throw new GradesPlusException("GR++ rejected the sign-in: check GradesPlus__Username and GradesPlus__Password (username or password is wrong). Not retrying for 5 minutes.", credentialsRejected: true);
        }

        // After sign-in GR++ redirects to a page that carries the session token in its URL.
        var fromUrl = System.Web.HttpUtility.ParseQueryString(response.RequestMessage?.RequestUri?.Query ?? string.Empty)["COOKIE"];
        if (!string.IsNullOrEmpty(fromUrl))
        {
            return fromUrl;
        }

        var match = TokenRegex().Match(body);
        return match.Success ? match.Groups[1].Value : throw new GradesPlusException("GR++ signed in but didn't give a session. The site may have changed.");
    }
}