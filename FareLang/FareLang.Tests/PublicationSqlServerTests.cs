using System.Text.Json;
using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using System.Security.Claims;
using FareLang.Controllers;
using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Explicit("Creates and drops an isolated SQL Server LocalDB database per test.")]
[Category("SqlServer")]
[NonParallelizable]
public sealed class PublicationSqlServerTests
{
    private static readonly DateOnly SwitchDate = new(2030, 1, 1);
    private static readonly DateTimeOffset PublishedAt = new(2029, 12, 31, 15, 59, 59, TimeSpan.Zero);
    private string? _database;

    private static string ConnectionString(string database) => new SqlConnectionStringBuilder
    {
        DataSource = @"(localdb)\MSSQLLocalDB", InitialCatalog = database,
        IntegratedSecurity = true, TrustServerCertificate = true, Pooling = false, ConnectTimeout = 60
    }.ConnectionString;

    private static async Task RunOnMasterAsync(string sql)
    {
        await using var connection = new SqlConnection(ConnectionString("master"));
        await connection.OpenAsync();
        using var command = new SqlCommand(sql, connection) { CommandTimeout = 90 };
        await command.ExecuteNonQueryAsync();
    }

    [SetUp]
    public async Task CreateDatabase()
    {
        var name = $"FareLang102_Test_{Guid.NewGuid():N}";
        await RunOnMasterAsync($"CREATE DATABASE [{name}]");
        _database = name;
    }

    [TearDown]
    public async Task DropDatabase()
    {
        if (_database == null) return;
        await RunOnMasterAsync($"DROP DATABASE [{_database}]");
        _database = null;
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task<WebApplication> StartAppAsync(DateTimeOffset now)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name, EnvironmentName = "Testing"
        });
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection();
        builder.Configuration["ConnectionStrings:FareLangSqlServer"] = ConnectionString(_database!);
        builder.Services.AddSingleton<TimeProvider>(new Clock(now));
        builder.Logging.ClearProviders();
        var app = Program.CreateApp(builder);
        await app.StartAsync();
        return app;
    }

    private static async Task<Guid> PrepareAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        await FareMatrixSeeder.SeedAsync(db);
        var admin = scope.ServiceProvider.GetRequiredService<IFareMatrixManagementService>();
        await admin.SaveAsync(new FareMatrixDraftModel
        {
            EffectiveDate = SwitchDate, Source = "January rates", ChangeNote = "New year",
            TraditionalBaseFare = 16m, TraditionalRatePerKm = 2.50m,
            ModernBaseFare = 20m, ModernRatePerKm = 3m
        }, "Editor");
        return (await admin.GetEditorAsync()).Revision!.Value;
    }

    [Test]
    public async Task SeededFaresWithoutTripsStillServeBothDistanceTables()
    {
        await using var app = await StartAppAsync(PublishedAt);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        await FareMatrixSeeder.SeedAsync(db);

        using var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://localhost");
        using var routes = await client.GetAsync("/api/routes");
        Assert.That((int)routes.StatusCode, Is.EqualTo(503));
        using var fares = await client.GetAsync("/api/fares");
        fares.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await fares.Content.ReadAsStringAsync());
        var data = json.RootElement;
        Assert.That(data.GetProperty("source").GetString(), Is.EqualTo("database"));
        Assert.That(data.GetProperty("version").GetInt32(), Is.EqualTo(1));
        var tables = data.GetProperty("estimateFares");
        foreach (var vehicle in new[] { "Traditional", "Modern" })
            foreach (var column in new[] { "regular", "discounted" })
                Assert.That(tables.GetProperty(vehicle).GetProperty(column).GetArrayLength(), Is.EqualTo(500));
        Assert.That(tables.GetProperty("Traditional").GetProperty("regular")[39].GetDecimal(), Is.EqualTo(14m));
        Assert.That(tables.GetProperty("Modern").GetProperty("discounted")[39].GetDecimal(), Is.EqualTo(13.5m));
    }

    // Let connection B commit between A's form check and its next database read.
    // No sleep or scheduling assumptions are needed to reproduce the race.
    private sealed class AfterDateRead(Func<Task> publish) : DbCommandInterceptor
    {
        private bool readDate;
        public bool Fired { get; private set; }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (readDate && !Fired)
            {
                Fired = true;
                await publish();
            }
            if (command.CommandText.Contains("MAX(") && command.CommandText.Contains("EffectiveDate"))
                readDate = true;
            return result;
        }
    }

    [Test]
    public async Task CompetingPublicationBetweenCheckAndSaveReturns409AndPreservesVersionTwo()
    {
        await using var app = await StartAppAsync(PublishedAt);
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var second = services.GetRequiredService<ApplicationDbContext>();
        await second.Database.MigrateAsync();
        await FareMatrixSeeder.SeedAsync(second);
        await second.Database.OpenConnectionAsync();
        var winner = services.GetRequiredService<IFareMatrixManagementService>();
        var form = await winner.GetManagementAsync();
        var expected = form.LatestPublishedDate;
        form.EffectiveDate = SwitchDate.AddDays(1);
        form.ChangeNote = "Stale proposal";
        var interleaving = new AfterDateRead(async () =>
        {
            var edit = await winner.GetManagementAsync();
            edit.EffectiveDate = SwitchDate;
            edit.ModernBaseFare = 20m;
            edit.ChangeNote = "Winning proposal";
            var revision = await winner.SaveAsync(edit, "B");
            await winner.PublishAsync(revision, true, "B");
        });
        await using var first = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(ConnectionString(_database!)).AddInterceptors(interleaving).Options);
        await first.Database.OpenConnectionAsync();
        var context = new DefaultHttpContext { RequestServices = services };
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "A")], "Test"));
        context.Request.Headers.Accept = "text/html";
        var controller = new AdminFareMatrixController(
            new FareMatrixService(new FareMatrixRepository(first), new Clock(PublishedAt)),
            app.Environment, services.GetRequiredService<IAdminFareGuideService>())
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };

        var result = await controller.SaveChanges(form, true, expected, first);

        Assert.That(interleaving.Fired, Is.True);
        Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status409Conflict));
        Assert.That((result as ViewResult)?.ViewName, Is.EqualTo("Conflict"));
        var history = await winner.GetHistoryPageAsync();
        Assert.That(history.Publications.Select(p => p.Version.VersionNumber), Is.EqualTo(new[] { 2, 1 }));
        Assert.That(history.Publications[0].Version.Rules[JeepneyType.Modern].BaseFare, Is.EqualTo(20m));
        Assert.That(history.Publications[0].Publisher, Is.EqualTo("B"));
        Assert.That(history.Editor.Revision, Is.Null);
        Assert.That(await second.FarePublications.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task FailedAuditInsertLeavesTheConfirmedDraftIntact()
    {
        await using var app = await StartAppAsync(PublishedAt);
        var revision = await PrepareAsync(app);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Fail the audit write in SQL Server, after all service validation succeeds.
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE farelang.FarePublications ADD CONSTRAINT CK_TestPublisher
                CHECK (PublishedBy <> N'Blocked')
                """);
            var admin = scope.ServiceProvider.GetRequiredService<IFareMatrixManagementService>();
            var failure = Assert.ThrowsAsync<DbUpdateException>(() => admin.PublishAsync(revision, true, "Blocked"));
            Assert.That(failure!.InnerException, Is.InstanceOf<SqlException>());
            Assert.That(((SqlException)failure.InnerException!).Number, Is.EqualTo(547));
            Assert.That(failure.InnerException.Message, Does.Contain("CK_TestPublisher"));
        }

        await using var reader = app.Services.CreateAsyncScope();
        var repository = reader.ServiceProvider.GetRequiredService<IFareMatrixDraftRepository>();
        var draft = await repository.GetDraftAsync();
        Assert.That(draft!.Revision, Is.EqualTo(revision));
        Assert.That(draft.Rules.Single(r => r.JeepneyType == JeepneyType.Modern).BaseFare, Is.EqualTo(20m));
        Assert.That(draft.Rules.Single(r => r.JeepneyType == JeepneyType.Traditional).BaseFare, Is.EqualTo(16m));
        Assert.That(await repository.GetPublishedVersionAsync(2), Is.Null);
        Assert.That(await reader.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .FarePublications.AnyAsync(), Is.False);
    }

    [Test]
    public async Task PublicationAndRestoredDraftSurviveAppRestart()
    {
        Guid revision;
        await using (var app = await StartAppAsync(PublishedAt))
        {
            var stale = await PrepareAsync(app);
            await using var scope = app.Services.CreateAsyncScope();
            var admin = scope.ServiceProvider.GetRequiredService<IFareMatrixManagementService>();
            var edit = await admin.GetEditorAsync();
            edit.ChangeNote = "Confirmed new year rates";
            await admin.SaveAsync(edit, "Editor");
            revision = (await admin.GetEditorAsync()).Revision!.Value;
            Assert.That(revision, Is.Not.EqualTo(stale));
            Assert.ThrowsAsync<FareDraftConflictException>(() => admin.PublishAsync(stale, true, "Publisher"));
            Assert.ThrowsAsync<ValidationException>(() => admin.PublishAsync(revision, false, "Publisher"));
            await admin.PublishAsync(revision, true, "Publisher");
            var page = await admin.GetHistoryPageAsync();
            Assert.That(page.Editor.Current!.VersionNumber, Is.EqualTo(1));
            Assert.That(page.Publications[0].State(page.Today, 1), Is.EqualTo("Scheduled"));
        }

        // Start a new application and service provider at midnight in Manila.
        await using (var app = await StartAppAsync(PublishedAt.AddSeconds(1)))
        {
            await using var scope = app.Services.CreateAsyncScope();
            var admin = scope.ServiceProvider.GetRequiredService<IFareMatrixManagementService>();
            Assert.ThrowsAsync<FareDraftConflictException>(() => admin.PublishAsync(revision, true, "Retry"));
            var page = await admin.GetHistoryPageAsync();
            Assert.That(page.Editor.Current!.VersionNumber, Is.EqualTo(2));
            AssertHistory(page.Publications);

            await admin.RestoreAsync(1, SwitchDate.AddDays(1), "Review prior rates", "Editor");
            var restored = await admin.GetEditorAsync();
            Assert.That(restored.Revision, Is.Not.Null.And.Not.EqualTo(Guid.Empty));
            Assert.That(restored.Source, Is.EqualTo(page.Publications[1].Version.Source));
            Assert.That(restored.TraditionalBaseFare, Is.EqualTo(14m));
            Assert.That(restored.ModernBaseFare, Is.EqualTo(17m));
            restored.ModernBaseFare = 18m;
            await admin.SaveAsync(restored, "Editor");
        }

        await using var restarted = await StartAppAsync(PublishedAt.AddDays(2));
        await using var reader = restarted.Services.CreateAsyncScope();
        var history = await reader.ServiceProvider.GetRequiredService<IFareMatrixManagementService>().GetHistoryPageAsync();
        AssertHistory(history.Publications);
        Assert.That(history.Editor.ModernBaseFare, Is.EqualTo(18m));
        Assert.That(history.Editor.Current!.VersionNumber, Is.EqualTo(2));
        var db = reader.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.FarePublications.CountAsync(), Is.EqualTo(1));
        Assert.That(await db.FareMatrixVersions.Where(v => v.Status == FareMatrixStatus.Draft)
            .Select(v => v.VersionNumber).SingleAsync(), Is.EqualTo(3));

        var quotes = new FareCalculationService(reader.ServiceProvider.GetRequiredService<IFareMatrixReader>());
        Task<FareQuote> Quote(DateOnly date) =>
            quotes.CalculateFareQuoteAsync(JeepneyType.Modern, 4m, PassengerType.Regular, date);
        Assert.That((await Quote(SwitchDate.AddDays(-1))).RegularFare, Is.EqualTo(17m));
        Assert.That((await Quote(SwitchDate)).RegularFare, Is.EqualTo(20m));
        Assert.That((await Quote(SwitchDate.AddDays(1))).RegularFare, Is.EqualTo(20m));
    }

    private static void AssertHistory(IReadOnlyList<PublishedMatrix> history)
    {
        Assert.That(history.Select(row => row.Version.VersionNumber), Is.EqualTo(new[] { 2, 1 }));
        Assert.That(history[0].Publisher, Is.EqualTo("Publisher"));
        Assert.That(history[0].PublishedAtUtc, Is.EqualTo(PublishedAt.UtcDateTime));
        Assert.That(history[0].Version.ChangeNote, Is.EqualTo("Confirmed new year rates"));
        Assert.That(history[0].Version.Rules[JeepneyType.Modern], Is.EqualTo(new FareRule(20m, 3m)));
        Assert.That(history[1].Publisher, Is.Null);
        Assert.That(history[1].PublishedAtUtc, Is.Null);
        Assert.That(history[1].Version.Rules[JeepneyType.Modern], Is.EqualTo(new FareRule(17m, 2.40m)));
    }
}
