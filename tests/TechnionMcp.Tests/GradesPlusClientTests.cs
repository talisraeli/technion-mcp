using System.Net;

using Microsoft.Extensions.Options;

using TechnionMcp.GradesPlus;

namespace TechnionMcp.Tests;

public sealed class GradesPlusClientTests
{
    private const string Password = "s3cret-pw";
    private static readonly string LoginHtml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "login.html"));

    [Test]
    public async Task GetPage_LogsInWithTheFormFields_ThenFetchesWithTheSessionToken()
    {
        var site = new FakeSite();
        var html = await Make(site).GetPageAsync("homeworks/202601/");

        Assert.That(html, Is.EqualTo("<p>homeworks</p>"));
        var login = site.Requests[0];
        Assert.That(login.Method, Is.EqualTo(HttpMethod.Post));
        Assert.That(login.Path, Is.EqualTo("/"));
        Assert.That(login.Body, Does.Contain("Username=student"));
        Assert.That(login.Body, Does.Contain("Password=" + Password));
        Assert.That(login.Body, Does.Contain("Login=1"));
        Assert.That(site.Requests[1].Path, Is.EqualTo("/homeworks/202601/"));
        Assert.That(site.Requests[1].Query, Is.EqualTo("?COOKIE=tok1"));
    }

    [Test]
    public async Task GetPage_ReusesTheSessionAcrossCalls()
    {
        var site = new FakeSite();
        var client = Make(site);

        await client.GetPageAsync("homeworks/202601/");
        await client.GetPageAsync("grades/202601/");

        Assert.That(site.Logins, Is.EqualTo(1));
    }

    [Test]
    public async Task GetPage_ExpiredSession_LogsInAgainOnceAndRetries()
    {
        var site = new FakeSite();
        var client = Make(site);
        await client.GetPageAsync("homeworks/202601/");
        site.ExpireSessions = true;

        var html = await client.GetPageAsync("grades/202601/");

        Assert.That(html, Is.EqualTo("<p>grades</p>"));
        Assert.That(site.Logins, Is.EqualTo(2));
        Assert.That(site.Requests[^1].Query, Is.EqualTo("?COOKIE=tok2"));
    }

    [Test]
    public async Task GetPage_WrongPassword_FailsClearly_WithoutLeakingTheSecret()
    {
        var site = new FakeSite { RejectLogin = true };

        var ex = (await Assert.ThrowsAsync<GradesPlusException>(() => Make(site).GetPageAsync("homeworks/202601/")))!;

        Assert.That(ex.Message, Does.Contain("username or password").IgnoreCase);
        Assert.That(ex.Message, Does.Not.Contain(Password));
    }

    [Test]
    public async Task GetPage_WrongPassword_IsNotRetriedOnTheNextCall_SoTheAccountIsNotLockedOut()
    {
        var site = new FakeSite { RejectLogin = true };
        var client = Make(site);

        await Assert.ThrowsAsync<GradesPlusException>(() => client.GetPageAsync("homeworks/202601/"));
        await Assert.ThrowsAsync<GradesPlusException>(() => client.GetPageAsync("grades/202601/"));

        Assert.That(site.Logins, Is.EqualTo(1));
    }

    [Test]
    public async Task GetPage_ServerErrorOnSignIn_IsNotRemembered_SoTheNextCallLogsInAgain()
    {
        var site = new FakeSite { FailLoginWith = HttpStatusCode.ServiceUnavailable };
        var client = Make(site);

        var ex = (await Assert.ThrowsAsync<GradesPlusException>(() => client.GetPageAsync("homeworks/202601/")))!;
        Assert.That(ex.Message, Does.Contain("503"));

        site.FailLoginWith = null;
        var html = await client.GetPageAsync("homeworks/202601/");

        Assert.That(html, Is.EqualTo("<p>homeworks</p>"));
        Assert.That(site.Logins, Is.EqualTo(2));
    }

    [Test]
    public async Task GetPage_WithoutCredentials_ExplainsWhatToConfigure_AndMakesNoRequest()
    {
        var site = new FakeSite();

        var ex = (await Assert.ThrowsAsync<GradesPlusException>(() => Make(site, user: string.Empty, pass: string.Empty).GetPageAsync("homeworks/202601/")))!;

        Assert.That(ex.Message, Does.Contain("GradesPlus__Username"));
        Assert.That(site.Requests, Is.Empty);
    }

    [Test]
    public async Task GetPage_ParallelCalls_LogInExactlyOnce()
    {
        var site = new FakeSite();
        var client = Make(site);

        await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => client.GetPageAsync("homeworks/202601/")));

        Assert.That(site.Logins, Is.EqualTo(1));
    }

    [Test]
    public async Task GetPage_ServerError_MessageHasNeitherTokenNorPassword()
    {
        var site = new FakeSite();
        var client = Make(site);
        await client.GetPageAsync("homeworks/202601/");
        site.FailPagesWith = HttpStatusCode.InternalServerError;

        var ex = (await Assert.ThrowsAsync<GradesPlusException>(() => client.GetPageAsync("grades/202601/")))!;

        Assert.That(ex.Message, Does.Contain("500"));
        Assert.That(ex.Message, Does.Not.Contain("tok1"));
        Assert.That(ex.Message, Does.Not.Contain(Password));
    }

    private static GradesPlusClient Make(FakeSite site, string user = "student", string pass = Password) =>
        new(
            new HttpClient(site) { BaseAddress = new Uri("https://grades.test/") },
            Options.Create(new GradesPlusOptions { Username = user, Password = pass }),
            new GradesPlusSession());

    private sealed record Seen(HttpMethod Method, string Path, string Query, string Body);

    private sealed class FakeSite : HttpMessageHandler
    {
        private readonly object gate = new();
        private int logins;
        private string? validToken;

        public List<Seen> Requests { get; } = [];

        public int Logins => this.logins;

        public bool RejectLogin { get; set; }

        public bool ExpireSessions { get; set; }

        public HttpStatusCode? FailPagesWith { get; set; }

        public HttpStatusCode? FailLoginWith { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var uri = request.RequestUri!;
            lock (this.gate)
            {
                this.Requests.Add(new Seen(request.Method, uri.AbsolutePath, uri.Query, body));
            }

            if (request.Method == HttpMethod.Post)
            {
                await Task.Delay(30, cancellationToken); // widen the race window for the parallel test
                Interlocked.Increment(ref this.logins);
                if (this.FailLoginWith is { } loginStatus)
                {
                    return new HttpResponseMessage(loginStatus);
                }

                if (this.RejectLogin)
                {
                    return Html(LoginHtml);
                }

                lock (this.gate)
                {
                    this.validToken = "tok" + this.logins;
                    this.ExpireSessions = false;
                }

                // Real GR++ answers the login by redirecting to a page carrying the session token.
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<p>landing</p>"),
                    RequestMessage = new HttpRequestMessage(HttpMethod.Get, new Uri(uri, "/01234568/202601/?COOKIE=" + this.validToken)),
                };
            }

            if (this.FailPagesWith is { } status)
            {
                return new HttpResponseMessage(status);
            }

            var token = System.Web.HttpUtility.ParseQueryString(uri.Query)["COOKIE"];
            string? current;
            bool expired;
            lock (this.gate)
            {
                current = this.validToken;
                expired = this.ExpireSessions;
            }

            if (expired || token is null || token != current)
            {
                return Html(LoginHtml);
            }

            return Html("<p>" + uri.AbsolutePath.Trim('/').Split('/')[0] + "</p>");
        }

        private static HttpResponseMessage Html(string html) => new(HttpStatusCode.OK) { Content = new StringContent(html) };
    }
}