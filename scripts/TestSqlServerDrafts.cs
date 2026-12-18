#:project ../FareLang/FareLang/FareLang.csproj
#:property PublishAot=false
// Run only after --schema-only in a new local database. Leave synthetic fares for SSMS.
using System.Security.Claims;
using System.Text.RegularExpressions;
using FareLang.Controllers;
using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

if (args.Length != 1 || !Regex.IsMatch(args[0], @"\AFareLang100_Test_[a-zA-Z0-9_]+\z"))
    throw new ArgumentException("Provide a disposable FareLang100_Test_ database name.");

var connection = new SqlConnectionStringBuilder
{
    DataSource = @".\SQLEXPRESS", InitialCatalog = args[0],
    IntegratedSecurity = true, Encrypt = true, TrustServerCertificate = true, ConnectTimeout = 30
};

// Use the registered SQL Server reader, service and controller without starting a web server.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    ApplicationName = typeof(FareLang.Program).Assembly.GetName().Name, EnvironmentName = "Testing"
});
builder.Configuration.Sources.Clear();
builder.Configuration.AddInMemoryCollection();
builder.Configuration["ConnectionStrings:FareLangSqlServer"] = connection.ConnectionString;
builder.Logging.ClearProviders();
var barrier = new ConcurrentDraftSaves();
builder.Services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(barrier));
await using var app = FareLang.Program.CreateApp(builder);

var january = new DateOnly(2030, 1, 1);
await using (var setup = app.Services.CreateAsyncScope())
{
    var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var reader = setup.ServiceProvider.GetRequiredService<IFareMatrixReader>();
    var history = await db.Database.GetAppliedMigrationsAsync();
    if (!history.Contains("20261217190243_InitialSqlServer")
        || await db.FareMatrixVersions.AnyAsync() || await db.FareRules.AnyAsync()
        || await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] WHERE EXISTS (SELECT 1 FROM farelang.Routes)
                OR EXISTS (SELECT 1 FROM farelang.Stops)
                OR EXISTS (SELECT 1 FROM farelang.TripDistanceReadings)
                OR EXISTS (SELECT 1 FROM farelang.TripServiceReviews)
            """).AnyAsync())
        throw new InvalidOperationException("Use a fresh empty database with the #97 schema.");

    Require(await reader.GetVersionInEffectAsync(january) is null, "Empty database exposed a fare.");
    var routes = setup.ServiceProvider.GetRequiredService<IRouteData>();
    await using (var transaction = await db.Database.BeginTransactionAsync())
    {
        await db.Database.ExecuteSqlRawAsync("""
            INSERT farelang.Routes (route_id, route_long_name) VALUES ('test-route', 'Synthetic route');
            INSERT farelang.Trips (trip_id, route_id) VALUES ('test-trip', 'test-route');
            INSERT farelang.Stops (stop_id, stop_name, stop_lat, stop_lon)
                VALUES ('a', 'First', 14.0, 121.0), ('b', 'Last', 14.1, 121.1);
            INSERT farelang.StopTimes (trip_id, stop_sequence, stop_id)
                VALUES ('test-trip', 1, 'a'), ('test-trip', 2, 'b');
            """);
        Require(routes.Source == "database" && (await routes.ReadAsync(default)).Count == 0,
            "An unapproved trip reached the public route reader.");
        await transaction.RollbackAsync();
    }

    db.FareMatrixVersions.Add(Published(2, january.AddMonths(1), 19m));
    await db.SaveChangesAsync();
    Require(await reader.GetVersionInEffectAsync(january) is null, "A future version leaked early.");
    db.FareMatrixVersions.Add(Published(1, january, 17m));
    await db.SaveChangesAsync();
}

// Both requests see the same empty draft slot before either reaches SQL Server.
var proposals = new[] { Proposal(16.25m, 2.15m, 21.50m, 2.65m), Proposal(18.75m, 2.05m, 23.25m, 2.55m) };
var results = await Task.WhenAll(proposals.Select(CreateAsync));
Require(results.Count(r => r is RedirectToActionResult) == 1 &&
        results.Count(r => r is ObjectResult { StatusCode: 409 }) == 1,
    "Expected one successful save and one handled conflict.");
var winner = proposals[Array.FindIndex(results, r => r is RedirectToActionResult)];

await using (var check = app.Services.CreateAsyncScope())
{
    var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var draft = await check.ServiceProvider.GetRequiredService<IFareMatrixDraftRepository>().GetDraftAsync();
    Require(draft is { VersionNumber: 3, Revision: not null, Rules.Count: 2 }
        && draft.Revision != Guid.Empty
        && draft.EffectiveDate == winner.EffectiveDate && draft.Status == FareMatrixStatus.Draft
        && draft.Rules.Any(r => r.JeepneyType == JeepneyType.Traditional &&
            r.BaseFare == winner.TraditionalBaseFare && r.RatePerKm == winner.TraditionalRatePerKm)
        && draft.Rules.Any(r => r.JeepneyType == JeepneyType.Modern &&
            r.BaseFare == winner.ModernBaseFare && r.RatePerKm == winner.ModernRatePerKm),
        "The two saved rules must both belong to the winning request.");
    Require(await db.FareMatrixVersions.CountAsync() == 3 && await db.FareRules.CountAsync() == 6
        && !await db.FarePublications.AnyAsync(), "Unexpected partial write or publication.");

    var reader = check.ServiceProvider.GetRequiredService<IFareMatrixReader>();
    var effective = await reader.GetVersionInEffectAsync(january);
    Require(effective?.VersionNumber == 1 && effective.Rules[JeepneyType.Modern].BaseFare == 17m
        && (await reader.GetVersionInEffectAsync(january.AddMonths(1)))?.VersionNumber == 2
        && (await reader.GetVersionInEffectAsync(january.AddMonths(2)))?.VersionNumber == 2,
        "Public reads did not respect publication status and effective dates.");
}
Console.WriteLine("PASS. Empty, future, effective and draft reads. Unapproved route excluded.");
Console.WriteLine("PASS. Two concurrent creates, one redirect and one 409. Fresh context read one draft with two rules.");

async Task<IActionResult> CreateAsync(FareMatrixDraftModel model)
{
    await using var scope = app.Services.CreateAsyncScope();
    var controller = ActivatorUtilities.CreateInstance<AdminFareMatrixController>(scope.ServiceProvider);
    controller.ControllerContext = new ControllerContext
    {
        RouteData = new RouteData(),
        ActionDescriptor = new ControllerActionDescriptor(),
        HttpContext = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "fixture")], "test"))
        }
    };
    return await controller.Save(model);
}

FareMatrixDraftModel Proposal(decimal traditional, decimal traditionalRate, decimal modern, decimal modernRate) => new()
{
    EffectiveDate = january.AddMonths(2), Source = "Test", ChangeNote = "Synthetic draft",
    TraditionalBaseFare = traditional, TraditionalRatePerKm = traditionalRate,
    ModernBaseFare = modern, ModernRatePerKm = modernRate
};

static FareMatrixVersionEntity Published(int version, DateOnly date, decimal modern) => new()
{
    VersionNumber = version, Status = FareMatrixStatus.Published, EffectiveDate = date,
    Source = "Test", ChangeNote = "Synthetic publication",
    Rules =
    [
        new() { JeepneyType = JeepneyType.Traditional, BaseFare = 14m, RatePerKm = 2m },
        new() { JeepneyType = JeepneyType.Modern, BaseFare = modern, RatePerKm = 2.40m }
    ]
};

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class ConcurrentDraftSaves : SaveChangesInterceptor
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _waiting;

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context!.ChangeTracker.Entries<FareMatrixVersionEntity>()
            .Any(e => e.State == EntityState.Added && e.Entity.Status == FareMatrixStatus.Draft))
        {
            if (Interlocked.Increment(ref _waiting) == 2) _ready.SetResult();
            await _ready.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }
        return result;
    }
}
