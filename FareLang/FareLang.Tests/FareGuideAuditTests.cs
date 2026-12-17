using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Tests;

public sealed class FareGuideAuditTests
{
    private static readonly DateOnly EffectiveDate = new(2026, 9, 28);

    // Both NEW FARE RATE columns from each LTFRB guide, independent of application
    // arithmetic. See docs/fare-matrix-audit.md for PDF hashes and scope.
    private static readonly (int Km, decimal Traditional, decimal TraditionalDiscount,
        decimal Modern, decimal ModernDiscount)[] Guide =
    [
        ( 1,  14.00m, 11.25m,  17.00m,  13.50m),
        ( 2,  14.00m, 11.25m,  17.00m,  13.50m),
        ( 3,  14.00m, 11.25m,  17.00m,  13.50m),
        ( 4,  14.00m, 11.25m,  17.00m,  13.50m),
        ( 5,  16.00m, 12.75m,  19.50m,  15.50m),
        ( 6,  18.00m, 14.50m,  21.75m,  17.50m),
        ( 7,  20.00m, 16.00m,  24.25m,  19.25m),
        ( 8,  22.00m, 17.50m,  26.50m,  21.25m),
        ( 9,  24.00m, 19.25m,  29.00m,  23.25m),
        (10,  26.00m, 20.75m,  31.50m,  25.00m),
        (11,  28.00m, 22.50m,  33.75m,  27.00m),
        (12,  30.00m, 24.00m,  36.25m,  29.00m),
        (13,  32.00m, 25.50m,  38.50m,  31.00m),
        (14,  34.00m, 27.25m,  41.00m,  32.75m),
        (15,  36.00m, 28.75m,  43.50m,  34.75m),
        (16,  38.00m, 30.50m,  45.75m,  36.75m),
        (17,  40.00m, 32.00m,  48.25m,  38.50m),
        (18,  42.00m, 33.50m,  50.50m,  40.50m),
        (19,  44.00m, 35.25m,  53.00m,  42.50m),
        (20,  46.00m, 36.75m,  55.50m,  44.25m),
        (21,  48.00m, 38.50m,  57.75m,  46.25m),
        (22,  50.00m, 40.00m,  60.25m,  48.25m),
        (23,  52.00m, 41.50m,  62.50m,  50.00m),
        (24,  54.00m, 43.25m,  65.00m,  52.00m),
        (25,  56.00m, 44.75m,  67.50m,  54.00m),
        (26,  58.00m, 46.50m,  69.75m,  55.75m),
        (27,  60.00m, 48.00m,  72.25m,  57.75m),
        (28,  62.00m, 49.50m,  74.50m,  59.75m),
        (29,  64.00m, 51.25m,  77.00m,  61.50m),
        (30,  66.00m, 52.75m,  79.50m,  63.50m),
        (31,  68.00m, 54.50m,  81.75m,  65.50m),
        (32,  70.00m, 56.00m,  84.25m,  67.25m),
        (33,  72.00m, 57.50m,  86.50m,  69.25m),
        (34,  74.00m, 59.25m,  89.00m,  71.25m),
        (35,  76.00m, 60.75m,  91.50m,  73.00m),
        (36,  78.00m, 62.50m,  93.75m,  75.00m),
        (37,  80.00m, 64.00m,  96.25m,  77.00m),
        (38,  82.00m, 65.50m,  98.50m,  79.00m),
        (39,  84.00m, 67.25m, 101.00m,  80.75m),
        (40,  86.00m, 68.75m, 103.50m,  82.75m),
        (41,  88.00m, 70.50m, 105.75m,  84.75m),
        (42,  90.00m, 72.00m, 108.25m,  86.50m),
        (43,  92.00m, 73.50m, 110.50m,  88.50m),
        (44,  94.00m, 75.25m, 113.00m,  90.50m),
        (45,  96.00m, 76.75m, 115.50m,  92.25m),
        (46,  98.00m, 78.50m, 117.75m,  94.25m),
        (47, 100.00m, 80.00m, 120.25m,  96.25m),
        (48, 102.00m, 81.50m, 122.50m,  98.00m),
        (49, 104.00m, 83.25m, 125.00m, 100.00m),
        (50, 106.00m, 84.75m, 127.50m, 102.00m),
    ];

    [Fact]
    public async Task DemoMatchesBothPublishedGuides() =>
        await CheckGuides(new InMemoryFareMatrixRepository());

    [Fact]
    public async Task DatabaseSeedMatchesBothPublishedGuides()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(connection).Options;
        await using var db = new FareLangDbContext(options);
        await db.Database.EnsureCreatedAsync();
        await FareMatrixSeeder.SeedAsync(db);
        await CheckGuides(new FareMatrixRepository(db));
    }

    private static async Task CheckGuides(IFareMatrixRepository repository)
    {
        Assert.Equal(Enumerable.Range(1, 50), Guide.Select(row => row.Km));
        Assert.Null(repository.GetVersionInEffect(EffectiveDate.AddDays(-1)));
        var version = Assert.IsType<FareMatrixVersion>(repository.GetVersionInEffect(EffectiveDate));
        Assert.Equal(1, version.VersionNumber);
        Assert.Equal(EffectiveDate, version.EffectiveDate);
        var calculator = new FareCalculationService(repository);
        foreach (var vehicle in new[] { JeepneyType.Traditional, JeepneyType.Modern })
        {
            var modern = vehicle == JeepneyType.Modern;
            var page = await new FareGuideService(repository).LoadAsync(modern);
            Assert.Equal(Guide.Length, page.Fares.Count);
            Assert.True(page.MatchesAuditedGuide);
            Assert.False((page with { IsAdminPreview = true }).MatchesAuditedGuide);
            Assert.False((page with { Version = version with { VersionNumber = 2 } }).MatchesAuditedGuide);
            Assert.False((page with { Version = version with { EffectiveDate = EffectiveDate.AddDays(1) } }).MatchesAuditedGuide);
            Assert.False((page with { Fares = page.Fares.Reverse().ToArray() }).MatchesAuditedGuide);
            var changed = page.Fares.ToArray();
            changed[26].Discounted += 0.25m;
            Assert.False((page with { Fares = changed }).MatchesAuditedGuide);
            Assert.Equal(version.VersionNumber, page.Version?.VersionNumber);
            Assert.Equal(EffectiveDate, page.Version?.EffectiveDate);
            foreach (var row in Guide)
            {
                var (regular, discounted) = modern
                    ? (row.Modern, row.ModernDiscount)
                    : (row.Traditional, row.TraditionalDiscount);
                var km = row.Km;
                var expected = (vehicle, km, regular, discounted);
                var actual = page.Fares[km - 1];
                Assert.Equal(expected, (vehicle, km, actual.Regular, actual.Discounted));

                foreach (var passenger in Enum.GetValues<PassengerType>())
                {
                    var quote = calculator.CalculateFareQuote(vehicle, km, passenger, EffectiveDate);
                    var final = passenger == PassengerType.Regular ? regular : discounted;
                    Assert.Equal((vehicle, km, passenger, regular, final),
                        (vehicle, km, passenger, quote.RegularFare, quote.FinalFare));
                    Assert.Equal(version.VersionNumber, quote.FareMatrixVersion);
                    Assert.Equal(EffectiveDate, quote.FareMatrixEffectiveDate);
                }

                // A synthetic, eligible trip exercises the calculator's API path.
                var journey = Assert.Single(RouteSnapshot.Build("fixture", version,
                [
                    new("R", "T", vehicle.ToString(), 1, "a", "A", 14.5, 121, 0, "Verified", true),
                    new("R", "T", vehicle.ToString(), 2, "b", "B", 14.6, 121, km, "Verified", true)
                ]).Journeys);
                Assert.Equal(expected, (vehicle, km, journey.RegularFare, journey.DiscountedFare));
            }
        }
    }
}
