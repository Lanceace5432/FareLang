using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FareLang.Data;
using FareLang.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Explicit("Creates and drops one disposable SQL Server database. Set FARELANG_TEST_SQL_INSTANCE for LocalDB.")]
[Category("SqlServer")]
[NonParallelizable]
public sealed class SqlServerRestartTests : AdminTestHost
{
    private SqlServerTestDatabase _database = null!;

    [OneTimeSetUp]
    public void SelectLocalInstance() => _database = new SqlServerTestDatabase();

    [SetUp]
    public Task CreateDatabase() => _database.CreateAsync(121);

    [TearDown]
    public Task DropDatabase() => _database.DropAsync();

    private async Task<WebApplication> StartAsync(string connection)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:FareLangSqlServer"] = connection,
            ["Admin:Email"] = Email,
            ["Admin:PasswordHash"] = new PasswordHasher<string>().HashPassword(Email, _password)
        });
        var app = Program.CreateApp(builder);
        await app.StartAsync();
        return app;
    }

    private HttpClient NewSession(WebApplication app)
    {
        _client = app.GetTestClient();
        _client.BaseAddress = new Uri("https://localhost");
        return _client;
    }

    [Test]
    public async Task MissingCatalogCannotSupplyRoutesOrFares()
    {
        var missing = new SqlConnectionStringBuilder(_database.ConnectionString)
        {
            InitialCatalog = _database.Name + "_Missing", ConnectTimeout = 5, ConnectRetryCount = 0
        };
        await using var app = await StartAsync(missing.ConnectionString);
        using var client = NewSession(app);
        foreach (var path in new[] { "/api/routes", "/api/fares" })
        {
            using var response = await client.GetAsync(path);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable), path);
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        }
    }

    [Test]
    public async Task FreshSessionsSeeOnlyPublishedFaresAcrossDraftAndPublicationRestarts()
    {
        Guid original;
        string session;
        await using (var app = await StartAsync(_database.ConnectionString))
        {
            await SeedPilotAsync(app);
            await CheckRiderAsync(app, 1, 20m);
            using var first = NewSession(app);
            using var denied = await Login(Email, "incorrect");
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var dashboard = await first.GetAsync("/Admin");
            Assert.That(dashboard.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

            var form = await PrepareDraftSubmission();
            form["EffectiveDate"] = DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            await PostAsync("Save", form);
            original = (await GetDraft()).Revision!.Value;
            session = string.Join("; ", first.DefaultRequestHeaders.GetValues("Cookie"));
            await PostAsync("Save", form, HttpStatusCode.Conflict);
            await CheckDraftAsync(original, 16m);
        }

        await using (var restarted = await StartAsync(_database.ConnectionString))
        {
            await CheckRiderAsync(restarted, 1, 20m);
            using var second = NewSession(restarted);
            second.DefaultRequestHeaders.Add("Cookie", session);
            using var expired = await second.GetAsync("/Admin");
            Assert.That(expired.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

            var stale = await PrepareDraftSubmission();
            var reopened = await GetDraft();
            Assert.That(reopened.Revision, Is.EqualTo(original));
            Assert.That(reopened.TraditionalBaseFare, Is.EqualTo(16m));
            stale["EffectiveDate"] = reopened.EffectiveDate!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            stale["Revision"] = original.ToString();
            stale["TraditionalBaseFare"] = "19";

            using var winner = NewSession(restarted);
            var edit = await PrepareDraftSubmission();
            edit["EffectiveDate"] = stale["EffectiveDate"];
            edit["Revision"] = stale["Revision"];
            edit["TraditionalBaseFare"] = "18";
            await PostAsync("Save", edit);
            var saved = await GetDraft();
            var updated = saved.Revision!.Value;
            Assert.That(updated, Is.Not.EqualTo(original));
            Assert.That(saved.CreatedAtUtc, Is.EqualTo(reopened.CreatedAtUtc).And.Not.Null);
            await PostAsync("Save", stale, HttpStatusCode.Conflict, second);
            await PostAsync("Discard", stale, HttpStatusCode.Conflict, second);
            Assert.That((await GetDraft()).UpdatedAtUtc, Is.EqualTo(saved.UpdatedAtUtc).And.Not.Null);
            await CheckDraftAsync(updated, 18m);

            edit["Revision"] = updated.ToString();
            await PostAsync("Discard", edit);
            await PostAsync("Discard", edit, HttpStatusCode.Conflict);
            await using (var reader = Reader())
            {
                Assert.That(await reader.FareMatrixVersions.CountAsync(), Is.EqualTo(1));
                Assert.That(await reader.FareRules.CountAsync(), Is.EqualTo(2));
                Assert.That(await reader.FarePublications.AnyAsync(), Is.False);
            }

            edit.Remove("Revision");
            await PostAsync("Save", edit);
            edit["Revision"] = (await GetDraft()).Revision!.Value.ToString();
            edit["confirmed"] = "true";
            await PostAsync("Publish", edit);
            await PostAsync("Discard", edit, HttpStatusCode.Conflict);
        }

        await using var published = await StartAsync(_database.ConnectionString);
        await CheckRiderAsync(published, 2, 24m);
        await using var db = Reader();
        var versions = await db.FareMatrixVersions.Include(v => v.Rules).OrderBy(v => v.VersionNumber).ToListAsync();
        Assert.That(versions.Select(v => v.VersionNumber), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(versions.All(v => v.Status == FareMatrixStatus.Published && v.Revision == null), Is.True);
        Assert.That(versions.Select(v => v.Rules.Count), Is.EqualTo(new[] { 2, 2 }));
        var rates = versions.SelectMany(v => v.Rules.OrderBy(r => r.JeepneyType))
            .Select(r => (r.BaseFare, r.RatePerKm));
        Assert.That(rates, Is.EqualTo(new[] { (14m, 2m), (17m, 2.40m), (18m, 2m), (20m, 3m) }));
        var audit = await db.FarePublications.SingleAsync();
        Assert.That(audit.VersionId, Is.EqualTo(versions[1].Id));
        Assert.That(audit.PublishedBy, Is.EqualTo(Email));
        Assert.That(audit.PublishedAtUtc, Is.EqualTo(versions[1].UpdatedAtUtc));
    }

    private ApplicationDbContext Reader() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer(_database.ConnectionString).Options);

    private async Task CheckDraftAsync(Guid revision, decimal traditional)
    {
        await using var db = Reader();
        var draft = await db.FareMatrixVersions.Include(v => v.Rules)
            .SingleAsync(v => v.Status == FareMatrixStatus.Draft);
        Assert.That(draft.Revision, Is.EqualTo(revision));
        Assert.That(draft.Rules.Single(r => r.JeepneyType == JeepneyType.Traditional).BaseFare, Is.EqualTo(traditional));
        Assert.That(draft.Rules.Single(r => r.JeepneyType == JeepneyType.Modern).BaseFare, Is.EqualTo(20m));
        Assert.That(await db.FarePublications.AnyAsync(), Is.False);
    }

    private async Task PostAsync(string action, Dictionary<string, string> form,
        HttpStatusCode expected = HttpStatusCode.Redirect, HttpClient? session = null)
    {
        using var response = await (session ?? _client).PostAsync($"{Editor}/{action}", new FormUrlEncodedContent(form));
        Assert.That(response.StatusCode, Is.EqualTo(expected), action);
        if (expected == HttpStatusCode.Redirect)
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo(Editor + "/Manage"));
    }

    private async Task CheckRiderAsync(WebApplication app, int version, decimal regular)
    {
        using var rider = NewSession(app);
        using var response = await rider.GetAsync("/api/routes");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        var routes = await response.Content.ReadFromJsonAsync<RouteSnapshot>();
        Assert.That(routes!.Source, Is.EqualTo("database"));
        Assert.That(routes.Version, Is.EqualTo(version));
        Assert.That(routes.Paths, Has.Count.EqualTo(2));
        Assert.That(routes.Stops, Has.Count.EqualTo(25));
        Assert.That(routes.Journeys, Has.Count.EqualTo(157));
        Assert.That(routes.Journeys.All(j => !j.FareEligible && j.DistanceKm == null &&
            j.RegularFare == null && j.DiscountedFare == null && j.Confidence == "Not verified"), Is.True);
        Assert.That(routes.EstimateFares["Traditional"].Regular[69], Is.EqualTo(regular));

        using var quote = await rider.PostAsync("/FareQuote/Calculate", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await GetFormToken("/Calculator"),
                ["Type"] = "Traditional", ["PassengerType"] = "Regular", ["DistanceKm"] = "7"
            }));
        quote.EnsureSuccessStatusCode();
        Assert.That(quote.Headers.CacheControl?.NoStore, Is.True);
        var fare = await quote.Content.ReadFromJsonAsync<FareQuote>();
        Assert.That(fare!.FareMatrixVersion, Is.EqualTo(version));
        Assert.That(fare.FinalFare, Is.EqualTo(regular));
    }

    private static async Task SeedPilotAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        await FareMatrixSeeder.SeedAsync(db);
        using var stream = typeof(RouteSnapshot).Assembly.GetManifestResourceStream("FareLang.PilotMap.json")!;
        using var reader = new StreamReader(stream);
        var json = await reader.ReadToEndAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT t.routeId, t.tripId, CONVERT(int, j.[key])+1 AS seq, s.id, s.name, s.lat, s.lng
            INTO #visits
            FROM OPENJSON({json}, '$.trips')
                WITH (routeId nvarchar(200), tripId nvarchar(200), stops nvarchar(max) AS JSON) t
            CROSS APPLY OPENJSON(t.stops) j
            CROSS APPLY OPENJSON(j.value) WITH (id nvarchar(200), name nvarchar(max), lat float, lng float) s;
            INSERT farelang.Routes(route_id, route_long_name) SELECT DISTINCT routeId, N'Test' FROM #visits;
            INSERT farelang.Trips(trip_id, route_id) SELECT DISTINCT tripId, routeId FROM #visits;
            INSERT farelang.Stops(stop_id, stop_name, stop_lat, stop_lon) SELECT DISTINCT id, name, lat, lng FROM #visits;
            INSERT farelang.StopTimes(trip_id, stop_sequence, stop_id) SELECT tripId, seq, id FROM #visits;
            """);
    }
}
