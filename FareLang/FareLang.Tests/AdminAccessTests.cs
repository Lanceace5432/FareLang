using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.RegularExpressions;
using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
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
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        await FareMatrixSeeder.SeedAsync(db);
        (await db.FareMatrixVersions.SingleAsync()).EffectiveDate = new DateOnly(2020, 1, 1);
        await db.SaveChangesAsync();
        builder.Host.ConfigureContainer<IServiceCollection>((_, services) =>
            services.Replace(ServiceDescriptor.Singleton(options)));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FARELANG_SECRETS_DIR"] = null,
            ["ConnectionStrings:FareLangSqlServer"] = "Server=localhost;Database=unused;Integrated Security=True",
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
        Assert.DoesNotContain("class=\"matrix-edit\"", html);
        Assert.DoesNotContain($"{Editor}/Manage", html);
        Assert.DoesNotContain("class=\"account-name\"", html);
    }

    [Fact]
    public async Task SignedInAdminCanOpenTheSharedFareEditorFromEachPublicMatrix()
    {
        using var login = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        foreach (var path in new[] { "/FareMatrix", "/FareMatrix/Traditional", "/FareMatrix/EJeep" })
        {
            var html = await _client.GetStringAsync(path);
            Assert.Contains($"href=\"{Editor}/Manage\">Edit fare matrix</a>", html);
            Assert.DoesNotContain($"{Editor}/Edit", html);
        }
        var editor = await _client.GetStringAsync($"{Editor}/Manage");
        Assert.Contains("name=\"TraditionalBaseFare\"", editor);
        Assert.Contains("name=\"ModernBaseFare\"", editor);
        Assert.Contains("href=\"/FareMatrix\" aria-current=\"page\" aria-label=\"LTFRB matrix\"", editor);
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

    [Theory]
    [InlineData("Traditional")]
    [InlineData("EJeep")]
    [InlineData("Edit")]
    [InlineData("Updated")]
    public async Task VehicleEditorPagesRequireSignInAndDevelopment(string route)
    {
        var path = $"{Editor}/{route}";
        Assert.Equal(HttpStatusCode.Redirect, (await _client.GetAsync(path)).StatusCode);
        using var login = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(path)).StatusCode);
        var account = await _client.GetStringAsync("/Admin");
        Assert.DoesNotContain($"href=\"{Editor}\"", account);
        Assert.DoesNotContain($"href=\"{Editor}/Traditional\"", account);
        Assert.Contains($"href=\"{Editor}/Manage\"", account);
        Assert.Equal($"{Editor}/Manage", (await _client.GetAsync(Editor)).Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task DevelopmentAdminCanNavigateBetweenBothMatricesWithAccountName()
    {
        _app.Environment.EnvironmentName = "Development";
        using var login = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        var account = await _client.GetStringAsync("/Admin");
        Assert.DoesNotContain($"href=\"{Editor}\"", account);
        Assert.DoesNotContain("draft", account, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"href=\"{Editor}/Traditional\"", account);
        Assert.Equal($"{Editor}/Manage", (await _client.GetAsync(Editor)).Headers.Location?.OriginalString);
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
    [InlineData("Traditional", "Traditional Jeepney", "20.00", "16.00")]
    [InlineData("EJeep", "Modern Jeepney", "24.25", "19.25")]
    public async Task FareMatrixUsesPublishedGuideAndDiscounts(string route, string vehicle, string regular, string discounted)
    {
        var html = await _client.GetStringAsync($"/FareMatrix/{route}");
        Assert.Contains($"<caption>FareLang · {vehicle} fare matrix</caption>", html);
        Assert.Contains("datetime=\"2020-01-01\"", html);
        Assert.Contains($"<th scope=\"row\">7</th><td>₱{regular}</td><td>₱{discounted}</td>", WebUtility.HtmlDecode(html));
        Assert.Contains("<th scope=\"row\">50</th>", html);
        Assert.Contains("PUJ GENERAL FARE GUIDE", html);
        Assert.Contains("Matrix version 1", html);
        Assert.Contains("Distance (kilometers)", html);
        Assert.Contains("Regular Fare (₱)", html);
        Assert.Contains("Student / Senior / PWD (₱)", html);
        Assert.DoesNotContain("preview", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("window.print()", html);
        Assert.Contains("Source · LTFRB PUJ Fare Guides", html);
        Assert.DoesNotContain("drive.google.com", html);
        Assert.DoesNotContain("View fare source", html);
    }

    [Theory]
    [InlineData("Traditional", JeepneyType.Traditional, 27.50, 22.00)]
    [InlineData("EJeep", JeepneyType.Modern, 30.25, 24.25)]
    public async Task PublicMatrixAndQuoteUseOnlyTheEffectivePublication(
        string route, JeepneyType type, double regular, double discounted)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        const string source = "https://example.test/guide";
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FareLangDbContext>();
        db.FareMatrixVersions.AddRange(
            new FareMatrixVersionEntity
            {
                VersionNumber = 2, EffectiveDate = today, Status = FareMatrixStatus.Published,
                Source = source, ChangeNote = "Internal note",
                Rules =
                [
                    new() { JeepneyType = JeepneyType.Traditional, BaseFare = 20m, RatePerKm = 2.50m },
                    new() { JeepneyType = JeepneyType.Modern, BaseFare = 23m, RatePerKm = 2.40m }
                ]
            },
            new FareMatrixVersionEntity
            {
                VersionNumber = 3, EffectiveDate = today.AddDays(1),
                Status = FareMatrixStatus.Published, Source = "Future guide"
            },
            new FareMatrixVersionEntity
            {
                VersionNumber = 4, EffectiveDate = today,
                Status = FareMatrixStatus.Draft, Source = "Draft guide"
            });
        await db.SaveChangesAsync();

        using var response = await _client.GetAsync($"/FareMatrix/{route}");
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Matrix version 2", html);
        Assert.Contains($"datetime=\"{today:yyyy-MM-dd}\"", html);
        Assert.Contains($"href=\"{source}\"", html);
        Assert.DoesNotContain("Future guide", html);
        Assert.DoesNotContain("Draft guide", html);
        Assert.DoesNotContain("Internal note", html);
        Assert.Equal(50, Regex.Matches(html, "<th scope=\"row\">").Count);
        Assert.Contains(FormattableString.Invariant(
            $"<th scope=\"row\">7</th><td>₱{regular:0.00}</td><td>₱{discounted:0.00}</td>"), html);

        using var quote = await _client.PostAsync("/FareQuote/Calculate", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await GetFormToken("/FareQuote"),
                ["Type"] = type.ToString(), ["PassengerType"] = "Student", ["DistanceKm"] = "7"
            }));
        quote.EnsureSuccessStatusCode();
        var breakdown = await quote.Content.ReadAsStringAsync();
        Assert.Contains("Matrix version 2", breakdown);
        Assert.Contains($"₱{regular:0.00}</td>", breakdown);
        Assert.Contains($"<strong>₱{discounted:0.00}</strong>", breakdown);
    }

    [Theory]
    [InlineData("/FareMatrix")]
    [InlineData("/FareMatrix/Traditional")]
    [InlineData("/FareMatrix/EJeep")]
    public async Task PublicMatrixRejectsWritesAndDoesNotInventMissingFares(string path)
    {
        using var post = await _client.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode);

        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FareLangDbContext>();
        (await db.FareMatrixVersions.SingleAsync()).Status = FareMatrixStatus.Draft;
        await db.SaveChangesAsync();

        using var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("fare matrix is temporarily unavailable", html);
        Assert.DoesNotContain("<table", html);
        Assert.DoesNotContain("Matrix version", html);
        Assert.DoesNotContain("LTFRB PUJ Fare Guides", html);
    }

    [Theory]
    [InlineData("Traditional", "Traditional Jeepney", "14", "2")]
    [InlineData("EJeep", "Modern Jeepney", "17", "2.4")]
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
        Assert.Contains("Fare preview", confirmation);
        Assert.Contains(vehicle, confirmation);
        Assert.Contains("Sample issuance", confirmation);
        Assert.Contains("Live fares and saved drafts are unchanged.", confirmation);
        Assert.Matches($"href=\"/Admin/FareMatrix/{category}\">View Fare Matrix</a>", confirmation);
    }

    [Fact]
    public async Task AnonymousUsersCanOpenCalculator()
    {
        using var response = await _client.GetAsync("/Calculator");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("id=\"locationInput\"", html);
        Assert.Contains("id=\"destinationInput\"", html);
        Assert.Contains("id=\"fareAmount\"", html);
        Assert.Contains("id=\"passengerDiscounted\"", html);
    }

    [Theory]
    [InlineData("/FareMatrix/Traditional")]
    [InlineData("/FareMatrix/EJeep")]
    [InlineData("/Admin/Account/Login")]
    [InlineData("/Admin/Account/Request")]
    [InlineData("/Calculator")]
    [InlineData("/FareQuote")]
    [InlineData("/Home/Privacy")]
    public async Task PublicPagesIncludeMobileHomeNavigation(string path)
    {
        var html = await _client.GetStringAsync(path);
        Assert.Contains("mobile-tabs.css", html);
        Assert.Contains("aria-label=\"Home\" href=\"/\"", html);
    }

    [Theory]
    [InlineData("/FareQuote", false)]
    [InlineData("/FareQuote", true)]
    [InlineData("/Calculator", false)]
    [InlineData("/Calculator", true)]
    public async Task AnonymousFareSubmissionRequiresAntiforgeryAndUsesPublishedRates(string formPage, bool hasDraft)
    {
        if (hasDraft)
        {
            var draft = await PrepareDraftSubmission();
            using var saved = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(draft));
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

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
        Assert.Contains("Matrix version 1", html);
        Assert.Contains("₱" + 19.25m.ToString("0.00"), html);
        AssertExternalReportLink(html);
    }

    private async Task<FareMatrixDraftModel> GetDraft()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Editor);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.IsType<FareMatrixDraftModel>(await response.Content.ReadFromJsonAsync<FareMatrixDraftModel>());
    }

    [Fact]
    public async Task MapRefreshUsesOnlyEffectivePublicationsForJourneysAndEstimates()
    {
        await using var rows = _connection.CreateCommand();
        rows.CommandText = """
            ATTACH DATABASE ':memory:' AS farelang;
            CREATE VIEW farelang.reviewed_route_stops AS
            SELECT 'M' route_id, 'trip' trip_id, 'Modern' vehicle, 1 stop_sequence, 'A' stop_id,
                   'Start' stop_name, 14.60 latitude, 121.04 longitude, 0 cumulative_km,
                   'Verified' confidence, 1 fare_eligible
            UNION ALL
            SELECT 'M', 'trip', 'Modern', 2, 'B', 'End', 14.61, 121.04, 7, 'Verified', 1;
            """;
        await rows.ExecuteNonQueryAsync();
        using var rider = _app.GetTestClient();
        rider.BaseAddress = _client.BaseAddress;
        var initial = await rider.GetFromJsonAsync<RouteSnapshot>("/api/routes");
        Assert.Equal(1, initial!.Version);
        Assert.Equal(new MapFareRates(1700, 240), initial.ModernMapRates);
        Assert.Equal(24.25m, Assert.Single(initial.Journeys).RegularFare);

        var form = await PrepareDraftSubmission();
        async Task SaveAndPublish(DateOnly effectiveDate, int currentVersion)
        {
            form["EffectiveDate"] = effectiveDate.ToString("yyyy-MM-dd");
            using var save = await _client.PostAsync($"{Editor}/Save", new FormUrlEncodedContent(form));
            Assert.Equal(HttpStatusCode.Redirect, save.StatusCode);
            using var unchanged = await rider.GetAsync($"/api/routes?currentFareVersion={currentVersion}");
            Assert.Equal(HttpStatusCode.NoContent, unchanged.StatusCode);
            Assert.True(unchanged.Headers.CacheControl?.NoStore);
            using var publish = await _client.PostAsync($"{Editor}/Publish", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = form["__RequestVerificationToken"],
                    ["revision"] = (await GetDraft()).Revision!.Value.ToString(),
                    ["confirmed"] = "true"
                }));
            Assert.Equal(HttpStatusCode.Redirect, publish.StatusCode);
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        await SaveAndPublish(today, initial.Version);
        var updated = await rider.GetFromJsonAsync<RouteSnapshot>("/api/routes?currentFareVersion=1");
        Assert.Equal(2, updated!.Version);
        Assert.Equal(new MapFareRates(2000, 300), updated.ModernMapRates);
        var trip = Assert.Single(updated.Journeys);
        Assert.Equal(29m, trip.RegularFare);
        Assert.Equal(23.25m, trip.DiscountedFare);
        Assert.Equal(trip.RegularFare, updated.EstimateFares["Modern"].Regular[69]);
        Assert.Equal(trip.DiscountedFare, updated.EstimateFares["Modern"].Discounted[69]);
        Assert.Equal(22m, updated.EstimateFares["Traditional"].Regular[69]);
        Assert.Equal(17.50m, updated.EstimateFares["Traditional"].Discounted[69]);
        var board = WebUtility.HtmlDecode(await rider.GetStringAsync("/FareMatrix/EJeep"));
        Assert.Contains("<th scope=\"row\">7</th><td>₱29.00</td><td>₱23.25</td>", board);

        form["ModernBaseFare"] = "25";
        await SaveAndPublish(today.AddDays(2), updated.Version);
        using var scheduled = await rider.GetAsync("/api/routes?currentFareVersion=2");
        Assert.Equal(HttpStatusCode.NoContent, scheduled.StatusCode);
    }

    [Fact]
    public async Task AdminPublishesOnlySavedRevisionAndRestoresWithoutChangingPublicRates()
    {
        var form = await PrepareDraftSubmission();
        Task<HttpResponseMessage> Post(string action) =>
            _client.PostAsync($"{Editor}/{action}", new FormUrlEncodedContent(form));
        Assert.Contains("Create a draft", await _client.GetStringAsync(Editor + "/Manage"));
        Assert.Equal(HttpStatusCode.Redirect, (await Post("Save")).StatusCode);
        Assert.Contains("Review saved draft", await _client.GetStringAsync(Editor + "/Review"));
        var revision = (await GetDraft()).Revision!.Value;
        form["revision"] = revision.ToString();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("Publish")).StatusCode);
        form["confirmed"] = "true";
        form["ModernBaseFare"] = "99";
        form["PublishedBy"] = "forged";
        Assert.Equal(HttpStatusCode.Redirect, (await Post("Publish")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post("Publish")).StatusCode);
        var history = await _client.GetStringAsync(Editor + "/History");
        Assert.Contains("Version 2 · Effective", history);
        Assert.Contains("Version 1 · Superseded", history);
        Assert.Contains(Email, history);
        Assert.DoesNotContain("forged", history);
        var live = await GetDraft();
        Assert.Null(live.Revision);
        Assert.Equal(20m, live.Current!.Rules[JeepneyType.Modern].BaseFare);
        form["versionNumber"] = "1";
        form["note"] = "Reconsider rates";
        form["EffectiveDate"] = "2030-01-01";
        Assert.Equal(HttpStatusCode.Redirect, (await Post("Restore")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post("Restore")).StatusCode);
        var restored = await GetDraft();
        Assert.NotNull(restored.Revision);
        Assert.Equal(17m, restored.ModernBaseFare);
        Assert.Equal(2, restored.Current!.VersionNumber);
        Assert.Contains("Restored from v1", restored.ChangeNote);
    }

    private async Task<Dictionary<string, string>> PrepareDraftSubmission()
    {
        using var login = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        using var account = await _client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.OK, account.StatusCode);
        return new()
        {
            ["__RequestVerificationToken"] = await Token(account),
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
    public async Task BrowserDraftCanBeCorrectedAndRefreshedWithoutAnotherSave()
    {
        var form = await PrepareDraftSubmission();
        form["ModernBaseFare"] = "1.234";
        form["Source"] = "Guide & schedule";
        using var request = new HttpRequestMessage(HttpMethod.Post, Editor + "/Save")
        {
            Content = new FormUrlEncodedContent(form)
        };
        request.Headers.Accept.ParseAdd("text/html");
        using var invalid = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        var html = await invalid.Content.ReadAsStringAsync();
        Assert.Contains("Modern base fare must be positive with at most two decimal places.", html);
        Assert.Contains("value=\"Guide &amp; schedule\"", html);
        Assert.Contains("value=\"1.234\"", html);
        Assert.Null((await GetDraft()).Revision);

        form["ModernBaseFare"] = "20";
        form["__RequestVerificationToken"] = await Token(invalid);
        using var saved = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Equal(Editor + "/Manage", saved.Headers.Location?.OriginalString);
        var revision = (await GetDraft()).Revision;
        Assert.NotNull(revision);
        for (int visit = 0; visit < 2; visit++)
        {
            var page = await _client.GetStringAsync(saved.Headers.Location);
            Assert.Contains("Edit shared draft", page);
            Assert.Equal(revision, (await GetDraft()).Revision);
        }
    }

    [Fact]
    public async Task DraftRoutesRequireAdminAndEveryPostRequiresAntiforgery()
    {
        string[] actions = ["Preview", "Save", "Discard", "Publish", "Restore"];
        Assert.Equal(HttpStatusCode.Redirect, (await _client.GetAsync(Editor)).StatusCode);
        foreach (var action in actions)
            Assert.Equal(HttpStatusCode.Redirect, (await _client.PostAsync($"{Editor}/{action}", null)).StatusCode);

        using var session = await _client.PostAsync("/test/commuter", null);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(session, "FareLang.Admin="));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(Editor)).StatusCode);
        foreach (var action in actions)
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsync($"{Editor}/{action}", null)).StatusCode);

        var form = await PrepareDraftSubmission();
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
        var form = await PrepareDraftSubmission();
        foreach (var value in new string?[] { null, "twenty" })
        {
            if (value == null)
                form.Remove("ModernBaseFare");
            else
                form["ModernBaseFare"] = value;
            using var response = await _client.PostAsync(
                $"{Editor}/{action}?ModernBaseFare=20", new FormUrlEncodedContent(form));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("ModernBaseFare", await response.Content.ReadAsStringAsync());
        }
        Assert.Null((await GetDraft()).Revision);
    }

    [Fact]
    public async Task AdministratorCanPreviewSaveEditAndDiscardButCannotOverwriteANewerDraft()
    {
        var form = await PrepareDraftSubmission();
        form["CreatedBy"] = "forged@example.test";
        form["Status"] = "Published";
        Task<HttpResponseMessage> Post(string action) =>
            _client.PostAsync($"{Editor}/{action}", new FormUrlEncodedContent(form));

        using var preview = await Post("Preview");
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var comparison = await preview.Content.ReadFromJsonAsync<FareMatrixDraftModel>();
        var row = Assert.Single(comparison!.Preview, r => r.Type == JeepneyType.Modern && r.DistanceKm == 7);
        Assert.Equal(19.25m, row.CurrentDiscounted);
        Assert.Equal(23.25m, row.ProposedDiscounted);
        Assert.Null((await GetDraft()).Revision);

        using var saved = await Post("Save");
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        var draft = await GetDraft();
        Assert.Equal(Email, draft.CreatedBy);
        Assert.Equal("Test fare guide", draft.Source);
        form["Revision"] = draft.Revision!.Value.ToString();
        form["ChangeNote"] = "Revised proposal";
        using var edited = await Post("Save");
        Assert.Equal(HttpStatusCode.Redirect, edited.StatusCode);
        form["ChangeNote"] = "Stale proposal";
        using var stale = await Post("Save");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var staleDiscard = await Post("Discard");
        Assert.Equal(HttpStatusCode.Conflict, staleDiscard.StatusCode);
        Assert.Contains("The draft changed", await staleDiscard.Content.ReadAsStringAsync());
        draft = await GetDraft();
        Assert.Equal("Revised proposal", draft.ChangeNote);

        form["Revision"] = draft.Revision!.Value.ToString();
        using var discarded = await Post("Discard");
        Assert.Equal(HttpStatusCode.Redirect, discarded.StatusCode);
        Assert.Null((await GetDraft()).Revision);
    }

    [Fact]
    public async Task AnonymousUsersCanVisitHomeButAreChallengedForAdmin()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/")).StatusCode);
        var response = await _client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Admin/Account/Login", response.Headers.Location!.OriginalString);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task LoginBehindTlsProxySetsSecureCookieEvenWhenBackendUsesHttp()
    {
        _client.BaseAddress = new Uri("http://internal-backend");
        using var response = await _client.GetAsync("/Admin/Account/Login");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(value =>
            value.StartsWith(".AspNetCore.Antiforgery"));
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/Calculator")]
    [InlineData("/Calculator/Offline")]
    [InlineData("/FareQuote")]
    public async Task ReportingRequiresNoFareSubmission(string path)
    {
        AssertExternalReportLink(await _client.GetStringAsync(path));
    }

    private static void AssertExternalReportLink(string html)
    {
        Assert.Contains("href=\"https://ltfrb.gov.ph/complaints/\" rel=\"noreferrer\"", html);
        Assert.Contains("aria-describedby=\"reportHint\"", html);
        Assert.Contains("The LTFRB site requires internet access.", html);
        Assert.Contains("FareLang does not send your trip details.", html);
        Assert.Contains("call LTFRB at <strong>1342</strong>", html);
        Assert.DoesNotContain("/Report/", html);
        Assert.DoesNotContain("TripDetails", html);
    }

    [Fact]
    public async Task LegacyReportLinkRedirectsWithoutForwardingTripDetails()
    {
        using var response = await _client.GetAsync("/Report/Create?tripDetails=private");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("https://ltfrb.gov.ph/complaints/", response.Headers.Location?.AbsoluteUri);
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    [Fact]
    public async Task PassengerReportSubmissionAndTrackingAreUnavailable()
    {
        using var create = await _client.PostAsync("/Report/Create", null);
        using var fromQuote = await _client.PostAsync("/Report/FromQuote", null);
        using var status = await _client.GetAsync("/Report/Status");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, create.StatusCode);
        Assert.Contains(fromQuote.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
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
        Assert.DoesNotContain("class=\"matrix-edit\"", await _client.GetStringAsync("/FareMatrix"));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"{Editor}/Manage")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/Admin")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsync("/Account/Logout", null)).StatusCode);
    }

    [Fact]
    public async Task AdministratorCanSignInAndLogoutRevokesTheSession()
    {
        var login = await Login(Email, _password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/Admin", login.Headers.Location!.OriginalString);
        Assert.True(login.Headers.CacheControl?.NoStore);
        var session = login.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("FareLang.Admin="));
        Assert.Contains("; secure", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=lax", session, StringComparison.OrdinalIgnoreCase);
        var cookie = Cookie(login, "FareLang.Admin=");
        _client.DefaultRequestHeaders.Add("Cookie", cookie);
        var account = await _client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.OK, account.StatusCode);
        Assert.True(account.Headers.CacheControl?.NoStore);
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
        using var response = await _client.PostAsync("/Account/Login", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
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

    [Fact]
    public async Task LoginLinksToRequestAccount()
    {
        var login = await _client.GetStringAsync("/Admin/Account/Login");
        Assert.Contains("href=\"/Admin/Account/Request\">Request account</a>", login);
    }

    [Theory]
    [InlineData("/Account/Request")]
    [InlineData("/Admin/Account/Request")]
    public async Task RequestsRequireValidFormFieldsAndAntiforgery(string path)
    {
        var html = await _client.GetStringAsync(path);
        Assert.Contains("action=\"/Admin/Account/Request\" method=\"post\"", html);
        Assert.DoesNotMatch(@"<input\b[^>]*type=""password""[^>]*(min|max)length=", html);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsync(path, null)).StatusCode);
        using var response = await Apply("new@example.test", "   ", path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("The Password field is required.", await response.Content.ReadAsStringAsync());
        using var scope = _app.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<FareLangDbContext>().AdminAccounts.AnyAsync());
    }

    private async Task<HttpResponseMessage> Apply(string email, string password, string path = "/Admin/Account/Request")
    {
        return await _client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["FullName"] = "Test Applicant",
            ["Email"] = email,
            ["Password"] = password,
            ["__RequestVerificationToken"] = await GetFormToken(path)
        }));
    }

    [Fact]
    public async Task RequestAliasesShareALimitSeparateFromOwnerLogin()
    {
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await Apply(Email, "")).StatusCode);
        var blocked = await Apply(Email, _password, "/Account/Request");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Contains("Too many account requests", await blocked.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await Login(Email, _password)).StatusCode);
    }

    [Theory]
    [InlineData("approve", 1)]
    [InlineData("approve", 300)]
    [InlineData("decline", 32)]
    public async Task OwnerControlsAccountAccessAndOnlyPendingRequestsCanChange(string decision, int length)
    {
        const string applicant = "user@example.test";
        var password = new string('Ω', length);
        using var submitted = await Apply(applicant, password);
        Assert.Equal("/Admin/Account/RequestSubmitted", submitted.Headers.Location?.OriginalString);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(submitted, ".AspNetCore.Mvc.CookieTempDataProvider="));
        var receipt = await _client.GetStringAsync(submitted.Headers.Location);
        Assert.Contains("Request submitted", receipt);
        Assert.DoesNotContain(password, receipt);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FareLangDbContext>();
        var account = await db.AdminAccounts.AsNoTracking().SingleAsync();
        Assert.NotEqual(password, account.PasswordHash);
        Assert.Contains(account.Id.ToString("N")[..8].ToUpperInvariant(), receipt);
        var review = $"/Admin/Account/Requests/{account.Id}";
        Assert.Equal(HttpStatusCode.Redirect, (await _client.PostAsync(review, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Apply(applicant.ToUpperInvariant(), _password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Apply(Email, password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(applicant, password)).StatusCode);

        using var owner = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(owner, "FareLang.Admin="));
        using var page = await _client.GetAsync("/Admin");
        var dashboard = await page.Content.ReadAsStringAsync();
        Assert.Contains(applicant, dashboard);
        Assert.Contains($"action=\"{review}\"", dashboard);
        Assert.DoesNotContain(account.PasswordHash, dashboard);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsync(review, null)).StatusCode);
        var token = await Token(page);
        Task<HttpResponseMessage> Decide(string value) =>
            _client.PostAsync(review, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["decision"] = value,
                ["__RequestVerificationToken"] = token
            }));
        Assert.Equal(HttpStatusCode.BadRequest, (await Decide("unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Decide(decision)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Decide("decline")).StatusCode);
        Assert.DoesNotContain(applicant, await _client.GetStringAsync("/Admin"));

        using var login = await Login(applicant.ToUpperInvariant(), password);
        if (decision == "decline")
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            Assert.False(await db.AdminAccounts.AnyAsync());
            Assert.Equal(HttpStatusCode.Redirect, (await Apply(applicant, password)).StatusCode);
            Assert.NotEqual(account.Id, (await db.AdminAccounts.SingleAsync()).Id);
            return;
        }
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        var accountPage = await _client.GetStringAsync("/Admin");
        Assert.Contains("Manage published fares", accountPage);
        Assert.DoesNotContain("Pending requests", accountPage);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide("approve")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Apply(applicant, _password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(applicant, _password)).StatusCode);
    }
}
