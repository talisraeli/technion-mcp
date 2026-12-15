using System.Net;

using Microsoft.Extensions.Options;

using TechnionMcp.Grades;

namespace TechnionMcp.Tests;

public sealed class GradesClientTests
{
    private const string Password = "s3cret-pw";
    private static readonly string LoginHtml = Fixture("technion-login.html");
    private static readonly string IndexHtml = Fixture("technion-index.html");
    private static readonly string ChartHtml = Fixture("technion-chart.html");
    private static readonly string CourseHtml = Fixture("technion-course.html");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    [Test]
    public async Task GetPage_LogsInWithTheWebFormsFields_ThenFetchesThePage()
    {
        var site = new FakeSite();

        var html = await Make(site).GetPageAsync("index.aspx");

        Assert.That(html, Is.EqualTo(IndexHtml));
        Assert.That(site.Requests[0], Is.EqualTo(new Seen(HttpMethod.Get, "/login.aspx", string.Empty)));
        var login = site.Requests[1];
        Assert.That(login.Method, Is.EqualTo(HttpMethod.Post));
        Assert.That(login.Path, Is.EqualTo("/login.aspx"));
        Assert.That(login.Body, Does.Contain("Usertxt=student"));
        Assert.That(login.Body, Does.Contain("Passwordtxt=" + Password));
        Assert.That(login.Body, Does.Contain("__VIEWSTATE=vs-token-1"));
        Assert.That(login.Body, Does.Contain("__EVENTVALIDATION=ev-token-1"));
        Assert.That(login.Body, Does.Contain("__EVENTTARGET=btnSubmit"));
        Assert.That(site.Requests[2].Path, Is.EqualTo("/index.aspx"));
    }

    [Test]
    public async Task GetPage_ReusesTheSessionAcrossCalls()
    {
        var site = new FakeSite();
        var client = Make(site);

        await client.GetPageAsync("index.aspx");
        await client.GetPageAsync("content.aspx?cID=11002");

        Assert.That(site.Logins, Is.EqualTo(1));
        Assert.That(site.Requests[^1].Path, Is.EqualTo("/content.aspx"));
    }

    [Test]
    public async Task GetPage_ExpiredSession_LogsInAgainOnceAndRetries()
    {
        var site = new FakeSite();
        var client = Make(site);
        await client.GetPageAsync("index.aspx");
        site.Expire();

        var html = await client.GetPageAsync("content.aspx?cID=11002");

        Assert.That(html, Is.EqualTo(CourseHtml));
        Assert.That(site.Logins, Is.EqualTo(2));
    }

    [Test]
    public async Task GetPage_WrongPassword_FailsClearly_WithoutLeakingTheSecret()
    {
        var site = new FakeSite { RejectLogin = true };

        var ex = (await Assert.ThrowsAsync<GradesException>(() => Make(site).GetPageAsync("index.aspx")))!;

        Assert.That(ex.Message, Does.Contain("username or password").IgnoreCase);
        Assert.That(ex.Message, Does.Not.Contain(Password));
    }

    [Test]
    public async Task GetPage_WrongPassword_IsNotRetriedOnTheNextCall_SoTheAccountIsNotLockedOut()
    {
        var site = new FakeSite { RejectLogin = true };
        var client = Make(site);

        await Assert.ThrowsAsync<GradesException>(() => client.GetPageAsync("index.aspx"));
        await Assert.ThrowsAsync<GradesException>(() => client.GetPageAsync("index.aspx"));

        Assert.That(site.Logins, Is.EqualTo(1));
    }

    [Test]
    public async Task GetPage_ServerErrorOnSignIn_IsNotRemembered_SoTheNextCallLogsInAgain()
    {
        var site = new FakeSite { FailLoginWith = HttpStatusCode.ServiceUnavailable };
        var client = Make(site);

        var ex = (await Assert.ThrowsAsync<GradesException>(() => client.GetPageAsync("index.aspx")))!;
        Assert.That(ex.Message, Does.Contain("503"));

        site.FailLoginWith = null;
        await client.GetPageAsync("index.aspx");

        Assert.That(site.Logins, Is.EqualTo(2));
    }

    [Test]
    public async Task GetPage_WithoutCredentials_ExplainsWhatToConfigure_AndMakesNoRequest()
    {
        var site = new FakeSite();

        var ex = (await Assert.ThrowsAsync<GradesException>(() => Make(site, user: string.Empty, pass: string.Empty).GetPageAsync("index.aspx")))!;

        Assert.That(ex.Message, Does.Contain("Grades__Username"));
        Assert.That(site.Requests, Is.Empty);
    }

    [Test]
    public async Task GetPage_ParallelCalls_LogInExactlyOnce()
    {
        var site = new FakeSite();
        var client = Make(site);

        await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => client.GetPageAsync("index.aspx")));

        Assert.That(site.Logins, Is.EqualTo(1));
    }

    [Test]
    public async Task GetPage_ServerError_MessageHasNoPassword()
    {
        var site = new FakeSite();
        var client = Make(site);
        await client.GetPageAsync("index.aspx");
        site.FailPagesWith = HttpStatusCode.InternalServerError;

        var ex = (await Assert.ThrowsAsync<GradesException>(() => client.GetPageAsync("content.aspx?cID=11002")))!;

        Assert.That(ex.Message, Does.Contain("500"));
        Assert.That(ex.Message, Does.Not.Contain(Password));
    }

    [Test]
    public async Task GetFile_ReturnsTheBytesAndContentType_AfterLoggingIn()
    {
        var site = new FakeSite();

        var file = await Make(site).GetFileAsync("ChartImg.axd?i=chart_0.png&g=3f2a9c");

        Assert.That(file.Content, Is.EqualTo(Png));
        Assert.That(file.ContentType, Is.EqualTo("image/png"));
        Assert.That(site.Logins, Is.EqualTo(1));
    }

    [Test]
    public async Task GetFile_ExpiredSession_LogsInAgainOnceAndRetries()
    {
        var site = new FakeSite();
        var client = Make(site);
        await client.GetPageAsync("index.aspx");
        site.Expire();

        var file = await client.GetFileAsync("ChartImg.axd?i=chart_0.png&g=3f2a9c");

        Assert.That(file.Content, Is.EqualTo(Png));
        Assert.That(site.Logins, Is.EqualTo(2));
    }

    [Test]
    public async Task GetFile_ServerError_SaysWhichStatus()
    {
        var site = new FakeSite();
        var client = Make(site);
        await client.GetPageAsync("index.aspx");
        site.FailPagesWith = HttpStatusCode.InternalServerError;

        var ex = (await Assert.ThrowsAsync<GradesException>(() => client.GetFileAsync("ChartImg.axd?i=x")))!;

        Assert.That(ex.Message, Does.Contain("500"));
    }

    internal static GradesClient Make(FakeSite site, string user = "student", string pass = Password) =>
        new(
            new HttpClient(site) { BaseAddress = new Uri("https://grades.test/") },
            Options.Create(new GradesOptions { Username = user, Password = pass }),
            new GradesSession());

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    internal sealed record Seen(HttpMethod Method, string Path, string Body);

    /// <summary>A stand-in for the grades site: a WebForms login, then pages that need the login.</summary>
    internal sealed class FakeSite : HttpMessageHandler
    {
        private readonly object gate = new();
        private int logins;
        private bool signedIn;

        public List<Seen> Requests { get; } = [];

        public int Logins => this.logins;

        public bool RejectLogin { get; set; }

        public bool FailImage { get; set; }

        public HttpStatusCode? FailPagesWith { get; set; }

        public HttpStatusCode? FailLoginWith { get; set; }

        public void Expire()
        {
            lock (this.gate)
            {
                this.signedIn = false;
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var path = request.RequestUri!.AbsolutePath;
            lock (this.gate)
            {
                this.Requests.Add(new Seen(request.Method, path, body));
            }

            if (path == "/login.aspx" && request.Method == HttpMethod.Get)
            {
                return Html(LoginHtml);
            }

            if (path == "/login.aspx")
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
                    this.signedIn = true;
                }

                return Html(IndexHtml);
            }

            if (this.FailPagesWith is { } status)
            {
                return new HttpResponseMessage(status);
            }

            bool ok;
            lock (this.gate)
            {
                ok = this.signedIn;
            }

            if (!ok)
            {
                return Html(LoginHtml);
            }

            return path switch
            {
                "/index.aspx" => Html(IndexHtml),
                "/chart.aspx" => Html(ChartHtml),
                "/ChartImg.axd" => this.FailImage ? new HttpResponseMessage(HttpStatusCode.NotFound) : Image(),
                _ => Html(CourseHtml),
            };
        }

        private static HttpResponseMessage Html(string html) => new(HttpStatusCode.OK) { Content = new StringContent(html) };

        private static HttpResponseMessage Image()
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png) };
            response.Content.Headers.ContentType = new("image/png");
            return response;
        }
    }
}