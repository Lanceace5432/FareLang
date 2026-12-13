using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using FareLang.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FareLang.Tests;

public sealed class AdminAccessTests : IAsyncLifetime
{
    private readonly string _password = Guid.NewGuid().ToString();
    private const string Email = "approved@example.test";
    private const string Editor = "/Admin/FareMatrix";
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseTestServer();
        // Quotes and draft edits use the same isolated database across HTTP requests.
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(_connection).Options;
        await using var db = new FareLangDbContext(options);
        await db.Database.EnsureCreatedAsync();
        await FareMatrixSeeder.SeedAsync(db);
        (await db.FareMatrixVersions.SingleAsync()).EffectiveDate = new DateOnly(2020, 1, 1);
        await db.SaveChangesAsync();
        builder.Host.ConfigureContainer<IServiceCollection>((_, services) =>
            services.Replace(ServiceDescriptor.Singleton(options)));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:FareLangDb"] = "Host=localhost;Database=unused",
            ["Admin:Email"] = Email,
            ["Admin:PasswordHash"] = new PasswordHasher<string>().HashPassword(Email, _password)
        });
        _app = Program.CreateApp(builder);
        // Issue a real session cookie without the Administrator role in this test host only.
        _app.MapPost("/test/commuter", (HttpContext context) =>
            context.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "commuter")], "Cookies"))));
        await _app.StartAsync();
        _client = _app.GetTestClient();
        _client.BaseAddress = new Uri("https://localhost");
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static string Cookie(HttpResponseMessage response, string prefix) =>
        response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(prefix)).Split(';')[0];

    private static async Task<string> Token(HttpResponseMessage page)
    {
        var html = await page.Content.ReadAsStringAsync();
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success);
        return match.Groups[1].Value;
    }

    private async Task<string> GetFormToken(string path)
    {
        _client.DefaultRequestHeaders.Remove("Cookie");
        using var page = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(page, ".AspNetCore.Antiforgery"));
        return await Token(page);
    }

    private async Task<HttpResponseMessage> Login(string email, string password, string path = "/Admin/Account/Login")
    {
        return await _client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["__RequestVerificationToken"] = await GetFormToken(path)
        }));
    }

    [Theory]
    [InlineData("/Admin/Account/Login", "Email", "Enter your email address.")]
    [InlineData("/Account/Login", "Password", "Enter your password.")]
    public async Task QueryCannotSupplyMissingLoginField(string path, string missingField, string error)
    {
        var form = new Dictionary<string, string>
        {
            ["Email"] = Email,
            ["Password"] = _password,
            ["__RequestVerificationToken"] = await GetFormToken(path)
        };
        var queryValue = Uri.EscapeDataString(form[missingField]);
        form.Remove(missingField);
        using var response = await _client.PostAsync(
            $"{path}?{missingField}={queryValue}", new FormUrlEncodedContent(form));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(error, html);
        Assert.DoesNotContain(_password, html);
        Assert.DoesNotContain(response.Headers, header =>
            header.Key == "Set-Cookie" && header.Value.Any(value => value.StartsWith("FareLang.Admin=")));
    }

    [Fact]
    public async Task AnonymousUsersCanOpenCalculator()
    {
        using var response = await _client.GetAsync("/Calculator");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("id=\"locationInput\"", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnonymousFareSubmissionRequiresAntiforgeryAndUsesPublishedRates(bool hasDraft)
    {
        if (hasDraft)
        {
            var draft = await OpenDraftForm();
            using var saved = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(draft));
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

        var token = await GetFormToken("/FareQuote");
        var form = new Dictionary<string, string>
        {
            ["Type"] = "Modern",
            ["PassengerType"] = "Student",
            ["DistanceKm"] = "7"
        };
        const string path = "/FareQuote/Calculate";
        using var missingToken = await _client.PostAsync(path, new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);

        form["__RequestVerificationToken"] = token;
        using var result = await _client.PostAsync(path, new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var html = await result.Content.ReadAsStringAsync();
        Assert.Contains("Fare breakdown", html);
        Assert.Contains("Matrix version 1", html);
        Assert.Contains("₱" + 19.25m.ToString("0.00"), html);
    }

    private async Task<Dictionary<string, string>> OpenDraftForm()
    {
        using var login = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        using var editor = await _client.GetAsync(Editor);
        Assert.Equal(HttpStatusCode.OK, editor.StatusCode);
        return new()
        {
            ["__RequestVerificationToken"] = await Token(editor),
            ["TraditionalBaseFare"] = "16",
            ["TraditionalRatePerKm"] = "2",
            ["ModernBaseFare"] = "20",
            ["ModernRatePerKm"] = "3",
            ["EffectiveDate"] = "2021-01-01",
            ["Source"] = "Test fare guide",
            ["ChangeNote"] = "Proposed increase"
        };
    }

    [Fact]
    public async Task DraftRoutesRequireAdminAndEveryPostRequiresAntiforgery()
    {
        string[] actions = ["Preview", "Save", "Discard"];
        Assert.Equal(HttpStatusCode.Redirect, (await _client.GetAsync(Editor)).StatusCode);
        foreach (var action in actions)
            Assert.Equal(HttpStatusCode.Redirect, (await _client.PostAsync($"{Editor}/{action}", null)).StatusCode);

        using var session = await _client.PostAsync("/test/commuter", null);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(session, "FareLang.Admin="));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(Editor)).StatusCode);
        foreach (var action in actions)
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsync($"{Editor}/{action}", null)).StatusCode);

        var form = await OpenDraftForm();
        form.Remove("__RequestVerificationToken");
        form["Revision"] = Guid.NewGuid().ToString();
        foreach (var action in actions)
        {
            using var response = await _client.PostAsync($"{Editor}/{action}", new FormUrlEncodedContent(form));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Theory]
    [InlineData("Preview")]
    [InlineData("Save")]
    public async Task DraftRequiresNumericRatesFromTheForm(string action)
    {
        var form = await OpenDraftForm();
        foreach (var value in new string?[] { null, "twenty" })
        {
            if (value == null)
                form.Remove("ModernBaseFare");
            else
                form["ModernBaseFare"] = value;
            using var response = await _client.PostAsync(
                $"{Editor}/{action}?ModernBaseFare=20", new FormUrlEncodedContent(form));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("field-validation-error", await response.Content.ReadAsStringAsync());
        }
        Assert.DoesNotContain("Test fare guide", await _client.GetStringAsync(Editor));
    }

    [Fact]
    public async Task AdministratorCanPreviewSaveEditAndDiscardButCannotOverwriteANewerDraft()
    {
        var form = await OpenDraftForm();
        form["CreatedBy"] = "forged@example.test";
        form["Status"] = "Published";
        Task<HttpResponseMessage> Post(string action) =>
            _client.PostAsync($"{Editor}/{action}", new FormUrlEncodedContent(form));

        using var preview = await Post("Preview");
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var comparison = WebUtility.HtmlDecode(await preview.Content.ReadAsStringAsync());
        Assert.Contains("₱" + 19.25m.ToString("N2"), comparison);
        Assert.Contains("₱" + 23.25m.ToString("N2"), comparison);
        Assert.DoesNotContain("Test fare guide", await _client.GetStringAsync(Editor));

        using var saved = await Post("Save");
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        var editor = await _client.GetStringAsync(Editor);
        Assert.Contains(Email, editor);
        Assert.DoesNotContain("forged@example.test", editor);
        Assert.Contains("Test fare guide", editor);
        form["Revision"] = Revision(editor);
        form["ChangeNote"] = "Revised proposal";
        using var edited = await Post("Save");
        Assert.Equal(HttpStatusCode.Redirect, edited.StatusCode);
        form["ChangeNote"] = "Stale proposal";
        using var stale = await Post("Save");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var staleDiscard = await Post("Discard");
        Assert.Equal(HttpStatusCode.Conflict, staleDiscard.StatusCode);
        Assert.Contains("Reload the latest draft", await staleDiscard.Content.ReadAsStringAsync());
        editor = await _client.GetStringAsync(Editor);
        Assert.Contains("Revised proposal", editor);

        form["Revision"] = Revision(editor);
        using var discarded = await Post("Discard");
        Assert.Equal(HttpStatusCode.Redirect, discarded.StatusCode);
        Assert.DoesNotContain("Test fare guide", await _client.GetStringAsync(Editor));

        static string Revision(string html) =>
            Guid.Parse(Regex.Match(html, "name=\"Revision\"[^>]*value=\"([^\"]+)\"").Groups[1].Value).ToString();
    }

    [Fact]
    public async Task AnonymousUsersCanVisitHomeButAreChallengedForAdmin()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/")).StatusCode);
        var response = await _client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Admin/Account/Login", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task AnonymousReportLimitIsIndependentOfAdministratorLogin()
    {
        const string path = "/Report/Create";
        var token = await GetFormToken(path);
        for (var i = 0; i < 5; i++)
        {
            // A missing consent flag exercises validation without saving a ticket.
            using var response = await _client.PostAsync(path, new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Please give consent", await response.Content.ReadAsStringAsync());
        }

        using var limited = await _client.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("Report limit reached", await limited.Content.ReadAsStringAsync());
        using var login = await Login(Email, _password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
    }

    [Fact]
    public async Task LandingPageExposesNamedMobileLinksToPublicToolsAndAdminLogin()
    {
        var html = await _client.GetStringAsync("/");
        var nav = Regex.Match(html, @"<nav class=""mobile-tabs""[^>]*>(.*?)</nav>", RegexOptions.Singleline);
        Assert.True(nav.Success);
        var links = Regex.Matches(nav.Groups[1].Value, @"<a\s[^>]+>");
        Assert.Equal(4, links.Count);
        foreach (var (label, href) in new[] {
            ("Home", "#home"), ("Calculate fare", "/Calculator"),
            ("LTFRB matrix", "/FareMatrix"), ("Admin login", "/Admin/Account/Login")
        })
        {
            Assert.Contains(links, link => link.Value.Contains($@"aria-label=""{label}""")
                && link.Value.Contains($@"href=""{href}"""));
        }
    }

    [Fact]
    public async Task AuthenticatedCommuterIsForbidden()
    {
        var session = await _client.PostAsync("/test/commuter", null);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(session, "FareLang.Admin="));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/Admin")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsync("/Account/Logout", null)).StatusCode);
    }

    [Fact]
    public async Task AdministratorCanSignInAndLogoutRevokesTheSession()
    {
        var login = await Login(Email, _password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/Admin", login.Headers.Location!.OriginalString);
        var cookie = Cookie(login, "FareLang.Admin=");
        _client.DefaultRequestHeaders.Add("Cookie", cookie);
        var account = await _client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.OK, account.StatusCode);
        Assert.Contains(Email, await account.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsync("/Admin/Account/Logout", null)).StatusCode);
        var logout = await _client.PostAsync("/Admin/Account/Logout", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = await Token(account) }));
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        // TestServer keeps sending the original cookie even after the deletion response.
        Assert.Equal(HttpStatusCode.Redirect, (await _client.GetAsync("/Admin")).StatusCode);
    }

    [Fact]
    public async Task LoginRequiresAntiforgeryToken()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsync("/Account/Login", null)).StatusCode);
    }

    [Fact]
    public async Task InvalidCredentialsUseOneErrorAndBothLoginRoutesShareTheLimit()
    {
        for (var i = 0; i < 5; i++)
        {
            var response = i == 0 ? await Login("unknown@example.test", _password)
                : await Login(Email, "wrong-password");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Contains("The email or password is incorrect.", html);
            Assert.DoesNotContain(_password, html);
            Assert.DoesNotContain("wrong-password", html);
        }
        using var limited = await Login(Email, _password, "/Account/Login");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("Too many sign-in attempts", await limited.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/Admin/Account/Request")]
    [InlineData("/Account/RequestSubmitted")]
    [InlineData("/Admin/Account/RequestSubmitted")]
    public async Task RequestPagesExplainManualApproval(string path)
    {
        var html = await _client.GetStringAsync(path);
        Assert.Contains("Contact the FareLang project owner", html);
        Assert.DoesNotContain("submitted a request", html);
        Assert.DoesNotContain("type=\"password\"", html);
    }
}
