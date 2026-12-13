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

    [Theory]
    [InlineData("/FareMatrix", "Traditional Jeepney", "traditional")]
    [InlineData("/FareMatrix/Traditional", "Traditional Jeepney", "traditional")]
    [InlineData("/FareMatrix/EJeep", "Modern Jeepney", "modern")]
    public async Task PublicMatricesLinkBothVehiclesWithoutAdminControls(string path, string vehicle, string artwork)
    {
        var html = await _client.GetStringAsync(path);
        Assert.Contains($"<summary>{vehicle}</summary>", html);
        Assert.Contains($"/images/fare-matrix/{artwork}.png", html);
        Assert.Contains($"/images/fare-matrix/{artwork}-mobile.png", html);
        Assert.Contains("href=\"/FareMatrix/Traditional\"", html);
        Assert.Contains("href=\"/FareMatrix/EJeep\"", html);
        Assert.Matches(@"<a\b(?=[^>]*aria-current=""page"")(?=[^>]*aria-label=""LTFRB matrix"")[^>]*>", html);
        Assert.DoesNotContain("Edit matrices", html);
        Assert.DoesNotContain("class=\"account-name\"", html);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Calculator")]
    [InlineData("/Admin/Account/Login")]
    [InlineData("/Admin/Account/Request")]
    public async Task MainPagesLinkToPublicMatrix(string path)
    {
        var html = await _client.GetStringAsync(path);
        var link = Regex.Match(html, @"href=""(/FareMatrix(?:/Traditional)?)""");
        Assert.True(link.Success, $"Missing fare matrix link on {path}");
        var matrix = await _client.GetStringAsync(link.Groups[1].Value);
        Assert.Contains("<summary>Traditional Jeepney</summary>", matrix);
    }

    [Fact]
    public async Task AdminMatricesRequireSignInAndDevelopment()
    {
        const string path = "/Admin/FareMatrix";
        Assert.Equal(HttpStatusCode.Redirect, (await _client.GetAsync(path)).StatusCode);
        using var login = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(path)).StatusCode);
        Assert.DoesNotContain("href=\"/Admin/FareMatrix", await _client.GetStringAsync("/Admin"));
    }

    [Fact]
    public async Task DevelopmentAdminCanNavigateBetweenBothMatricesWithAccountName()
    {
        _app.Environment.EnvironmentName = "Development";
        using var login = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        var account = await _client.GetStringAsync("/Admin");
        var link = Regex.Match(account, @"href=""(/Admin/FareMatrix(?:/Traditional)?)""");
        Assert.True(link.Success, "Missing admin fare matrix link");
        Assert.Contains("<summary>Traditional Jeepney</summary>", await _client.GetStringAsync(link.Groups[1].Value));
        foreach (var route in new[] { "Traditional", "EJeep" })
        {
            var html = await _client.GetStringAsync($"/Admin/FareMatrix/{route}");
            Assert.Contains("<bdi>approved</bdi>", html);
            Assert.Contains("href=\"/Admin/FareMatrix/Traditional\"", html);
            Assert.Contains("href=\"/Admin/FareMatrix/EJeep\"", html);
            Assert.Contains("Edit matrices", html);
            Assert.DoesNotContain("preview", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Email, html);
        }
    }

    [Fact]
    public async Task AnonymousUsersCanNavigateBetweenFareMatrices()
    {
        var home = await _client.GetStringAsync("/");
        Assert.Contains("href=\"/FareMatrix/EJeep\">Modern</a>", home);

        var calculator = await _client.GetStringAsync("/Calculator");
        var matrixLink = Regex.Match(calculator, "href=\"(/FareMatrix(?:/Traditional)?)\">Fare Matrix</a>");
        Assert.True(matrixLink.Success);

        var traditional = await _client.GetStringAsync(matrixLink.Groups[1].Value);
        Assert.Contains("href=\"/FareMatrix/EJeep\">Modern Jeepney</a>", traditional);

        var modern = await _client.GetStringAsync("/FareMatrix/EJeep");
        Assert.Contains("aria-label=\"Modern Jeepney fare table\"", modern);
        Assert.Contains("href=\"/FareMatrix/Traditional\">Traditional Jeepney</a>", modern);
        Assert.Contains("href=\"/Calculator\">Calculate fare</a>", modern);
    }

    [Theory]
    [InlineData("Traditional", "Traditional Jeepney", "Traditional-PUJ")]
    [InlineData("EJeep", "Modern Jeepney", "Modernized-Non-Aircon")]
    public async Task FareMatrixShowsGuideLabelsAndVehicleSpecificPdf(string route, string vehicle, string guide)
    {
        var html = await _client.GetStringAsync($"/FareMatrix/{route}");
        Assert.Contains($"<caption>FareLang · {vehicle} fare matrix</caption>", html);
        Assert.Contains("Official fare rates for public utility jeepneys (PUJs) based on LTFRB guidelines.", html);
        Assert.Contains("PUJ GENERAL FARE GUIDE", html);
        Assert.Contains("Matrix ID: PUJ-001", html);
        Assert.Contains("Distance (kilometers)", html);
        Assert.Contains("Regular Fare (₱)", html);
        Assert.Contains("Student / Senior / PWD (₱)", html);
        Assert.DoesNotContain("preview", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("window.print()", html);
        Assert.Contains($"Fare-Guide_{guide}-Provisional-Fare-Increase_08Oct2023.pdf", html);
        Assert.Contains("View LTFRB Fare Matrix PDF", html);
    }

    [Theory]
    [InlineData("Traditional", "Traditional Jeepney", "14", "2")]
    [InlineData("EJeep", "Modern Jeepney", "17", "2.5")]
    public async Task AdministratorCanReviewSelectedMatrixChanges(string category, string vehicle, string minimum, string extra)
    {
        _app.Environment.EnvironmentName = "Development";
        using var login = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));

        var matrix = await _client.GetStringAsync($"/Admin/FareMatrix/{category}");
        var editUrl = $"/Admin/FareMatrix/Edit?category={category}";
        Assert.Contains($"href=\"{editUrl}\"", matrix);
        Assert.Contains("<bdi>approved</bdi>", matrix);

        using var edit = await _client.GetAsync(editUrl);
        var form = await edit.Content.ReadAsStringAsync();
        Assert.Matches($"<option(?=[^>]*value=\"{category}\")[^>]*selected[^>]*>{vehicle}</option>", form);
        Assert.Matches(@"<a\b(?=[^>]*aria-current=""page"")(?=[^>]*aria-label=""LTFRB matrix"")[^>]*>", form);
        Assert.Contains("<bdi>approved</bdi>", form);

        using var response = await _client.PostAsync("/Admin/FareMatrix/Edit", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await Token(edit),
                ["Category"] = category,
                ["EffectiveDate"] = "2026-09-28",
                ["MinimumFare"] = minimum,
                ["BaseDistance"] = "4",
                ["ExtraPerKilometer"] = extra,
                ["Reference"] = "Sample issuance"
            }));
        response.EnsureSuccessStatusCode();
        var confirmation = await response.Content.ReadAsStringAsync();
        Assert.Contains("Changes Saved", confirmation);
        Assert.Contains(vehicle, confirmation);
        Assert.Contains("Sample issuance", confirmation);
        Assert.DoesNotContain("preview", confirmation, StringComparison.OrdinalIgnoreCase);
        Assert.Matches($"href=\"/Admin/FareMatrix/{category}\">View Fare Matrix</a>", confirmation);
    }

    [Fact]
    public async Task AnonymousUsersCanOpenCalculator()
    {
        using var response = await _client.GetAsync("/Calculator");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("id=\"locationInput\"", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/FareMatrix/Traditional")]
    [InlineData("/FareMatrix/EJeep")]
    [InlineData("/Admin/Account/Login")]
    [InlineData("/Admin/Account/Request")]
    [InlineData("/Calculator")]
    [InlineData("/FareQuote")]
    [InlineData("/Home/Privacy")]
    [InlineData("/Report/Create")]
    public async Task PublicPagesIncludeMobileHomeNavigation(string path)
    {
        var html = await _client.GetStringAsync(path);
        Assert.Contains("mobile-tabs.css", html);
        Assert.Contains("aria-label=\"Home\" href=\"/\"", html);
    }

    [Theory]
    [InlineData("/FareQuote")]
    [InlineData("/Calculator")]
    public async Task AnonymousFareSubmissionRequiresAntiforgeryButNoLogin(string formPage)
    {
        var token = await GetFormToken(formPage);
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
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Login(Email, _password, "/Account/Login")).StatusCode);
    }

    [Fact]
    public async Task LoginLinksToRequestAccount()
    {
        var login = await _client.GetStringAsync("/Admin/Account/Login");
        Assert.Contains("href=\"/Admin/Account/Request\">Request account</a>", login);
    }

    [Theory]
    [InlineData("/Account/Request")]
    [InlineData("/Admin/Account/Request")]
    public async Task RequestFormValidatesLocallyAndOmitsPersonalDataFromTheUrl(string path)
    {
        var html = await _client.GetStringAsync(path);
        Assert.Contains("action=\"/Admin/Account/RequestSubmitted\"", html);
        Assert.Contains("id=\"FullName\"", html);
        Assert.Contains("type=\"email\"", html);
        Assert.Contains("type=\"password\"", html);
        Assert.Contains("minlength=\"8\"", html);
        Assert.Contains("At least 8 characters", html);
        Assert.Matches(@"<input\b[^>]*type=""password""[^>]*pattern=""\.\{8,\}""", html);
        Assert.Equal(3, Regex.Matches(html, @"<input\b[^>]*\brequired\b").Count);
        Assert.DoesNotMatch(@"<input\b[^>]*\bname\s*=", html);
    }

    [Theory]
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
