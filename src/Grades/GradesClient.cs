using Microsoft.Extensions.Options;

namespace TechnionMcp.Grades;

/// <summary>
/// Signs in to the Technion grades site (an ASP.NET WebForms page) with the configured account and fetches its pages.
/// The session lives in cookies that the shared <see cref="GradesSession"/> keeps. The password is never logged or put in an error.
/// </summary>
public sealed class GradesClient(HttpClient http, IOptions<GradesOptions> options, GradesSession session)
{
    /// <summary>After a rejected login, wait this long before trying again so a wrong password can't lock the account.</summary>
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(5);

    public bool IsConfigured => options.Value.IsConfigured;

    /// <summary>Fetches a logged-in page, e.g. "index.aspx". Logs in first, and once more if the session expired.</summary>
    public Task<string> GetPageAsync(string path, CancellationToken ct = default) =>
        WithSessionAsync(() => FetchPageAsync(path, ct), GradesParser.IsLoginPage, ct);

    /// <summary>Fetches a logged-in file such as a chart image, with the same login handling as <see cref="GetPageAsync"/>.</summary>
    public Task<GradesFile> GetFileAsync(string path, CancellationToken ct = default) =>
        WithSessionAsync(() => FetchFileAsync(path, ct), file => file.ContentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase), ct);

    private async Task<T> WithSessionAsync<T>(Func<Task<T>> fetch, Func<T, bool> isLoginPage, CancellationToken ct)
    {
        if (!IsConfigured)
        {
            throw new GradesException("The Technion grades site isn't configured on the server. Set Grades__Username and Grades__Password.");
        }

        try
        {
            var generation = await EnsureSessionAsync(stale: null, ct);
            var result = await fetch();
            if (!isLoginPage(result))
            {
                return result;
            }

            // The session expired. Others may already have renewed it; only log in again if nobody did.
            await EnsureSessionAsync(stale: generation, ct);
            result = await fetch();
            return isLoginPage(result) ? throw new GradesException("The Technion grades site kept asking to sign in again.") : result;
        }
        catch (HttpRequestException)
        {
            throw new GradesException("Couldn't reach the Technion grades site.");
        }
    }

    private async Task<string> FetchPageAsync(string path, CancellationToken ct)
    {
        using var response = await GetAsync(path, ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    private async Task<GradesFile> FetchFileAsync(string path, CancellationToken ct)
    {
        using var response = await GetAsync(path, ct);
        return new GradesFile(await response.Content.ReadAsByteArrayAsync(ct), response.Content.Headers.ContentType?.MediaType ?? string.Empty);
    }

    private async Task<HttpResponseMessage> GetAsync(string path, CancellationToken ct)
    {
        var response = await http.GetAsync(path.TrimStart('/'), ct);
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        var status = (int)response.StatusCode;
        response.Dispose();
        throw new GradesException($"The Technion grades site answered HTTP {status}.");
    }

    private async Task<int> EnsureSessionAsync(int? stale, CancellationToken ct)
    {
        await session.Gate.WaitAsync(ct);
        try
        {
            if (session.LastFailure is { } failure && DateTimeOffset.UtcNow - session.LastFailureAt < RetryAfterFailure)
            {
                throw new GradesException(failure);
            }

            if (session.Generation > 0 && session.Generation != stale)
            {
                return session.Generation;
            }

            try
            {
                await LoginAsync(ct);
                session.LastFailure = null;
                return ++session.Generation;
            }
            catch (GradesException ex) when (ex.CredentialsRejected)
            {
                // Only a rejected password starts the lockout; a transient error (HTTP 5xx, odd page) is retried on the next call.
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

    private async Task LoginAsync(CancellationToken ct)
    {
        using var page = await http.GetAsync("login.aspx", ct);
        var loginHtml = page.IsSuccessStatusCode
            ? await page.Content.ReadAsStringAsync(ct)
            : throw new GradesException($"The Technion grades site answered HTTP {(int)page.StatusCode} to the sign-in page.");

        var fields = new Dictionary<string, string>(GradesParser.ParseLoginFields(loginHtml), StringComparer.Ordinal);
        if (fields.Count == 0)
        {
            throw new GradesException("The Technion grades sign-in page had no form. The site may have changed.");
        }

        fields["Usertxt"] = options.Value.Username;
        fields["Passwordtxt"] = options.Value.Password;
        fields["__EVENTTARGET"] = "btnSubmit";
        fields["__EVENTARGUMENT"] = string.Empty;

        using var response = await http.PostAsync("login.aspx", new FormUrlEncodedContent(fields), ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new GradesException($"The Technion grades site answered HTTP {(int)response.StatusCode} to the sign-in.");
        }

        if (GradesParser.IsLoginPage(await response.Content.ReadAsStringAsync(ct)))
        {
            throw new GradesException("The Technion grades site rejected the sign-in: check Grades__Username and Grades__Password (username or password is wrong). Not retrying for 5 minutes.", credentialsRejected: true);
        }
    }
}