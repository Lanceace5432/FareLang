using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using FareLang.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FareLang.Tests;

public sealed class AdminAccessTests : IAsyncLifetime
{
    private readonly string _password = Guid.NewGuid().ToString();
    private const string Email = "approved@example.test";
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
        var matrix = new FareMatrixVersion(
            1, new DateOnly(2020, 1, 1), FareMatrixStatus.Published, "HTTP test", "Test rates",
            new Dictionary<JeepneyType, FareRule> { [JeepneyType.Modern] = new(17m, 2.40m) });
        builder.Host.ConfigureContainer<IServiceCollection>((_, services) =>
            services.Replace(ServiceDescriptor.Singleton<IFareMatrixRepository>(
                new InMemoryFareMatrixRepository([matrix]))));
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

    [Fact]
    public async Task AnonymousFareSubmissionRequiresAntiforgeryButNoLogin()
    {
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
        Assert.Contains("₱" + 19.25m.ToString("0.00"), html);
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
