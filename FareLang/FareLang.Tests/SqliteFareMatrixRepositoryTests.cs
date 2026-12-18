
using FareLang.Data;
using FareLang.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FareLang.Tests
{
    public class SqliteFareMatrixRepositoryTests
    {
        [Theory]
        [Trait("Category", "Integration")]
        [InlineData("empty", null)]
        [InlineData("draft only", null)]
        [InlineData("future only", null)]
        [InlineData("effective with draft and future", 5)]
        public async Task EffectiveReaderMatchesInMemory(string scenario, int? expectedVersion)
        {
            var today = new DateOnly(2026, 11, 5);
            var effective = new FareMatrixVersion(5, today, FareMatrixStatus.Published, "Test", "Current",
                new Dictionary<JeepneyType, FareRule> { [JeepneyType.Modern] = new(17m, 2.40m) });
            var draft = effective with { VersionNumber = 6, Status = FareMatrixStatus.Draft };
            var future = effective with { VersionNumber = 7, EffectiveDate = today.AddDays(1) };
            var sameDate = effective with { VersionNumber = 4 };
            var olderDate = effective with { VersionNumber = 8, EffectiveDate = today.AddDays(-1) };
            FareMatrixVersion[] versions = scenario switch
            {
                "empty" => [],
                "draft only" => [draft],
                "future only" => [future],
                "effective with draft and future" => [sameDate, draft, future, olderDate, effective],
                _ => throw new ArgumentException("Unknown scenario.", nameof(scenario))
            };

            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(connection).Options;
            await using (var setup = new FareLangDbContext(options))
            {
                await setup.Database.EnsureCreatedAsync();
                setup.FareMatrixVersions.AddRange(versions.Select(version => new FareMatrixVersionEntity
                {
                    VersionNumber = version.VersionNumber,
                    EffectiveDate = version.EffectiveDate,
                    Status = version.Status,
                    Source = version.Source,
                    ChangeNote = version.ChangeNote,
                    Rules = version.Rules.Select(rule => new FareRuleEntity
                    {
                        JeepneyType = rule.Key,
                        BaseFare = rule.Value.BaseFare,
                        RatePerKm = rule.Value.RatePerKm
                    }).ToList()
                }));
                await setup.SaveChangesAsync();
            }

            await using var db = new FareLangDbContext(options);
            IFareMatrixReader[] readers = [new InMemoryFareMatrixRepository(versions), new FareMatrixRepository(db)];
            foreach (var reader in readers)
            {
                var result = await reader.GetVersionInEffectAsync(today);
                Assert.Equal(expectedVersion, result?.VersionNumber);

                var calculator = new FareCalculationService(reader);
                if (expectedVersion is null)
                {
                    await Assert.ThrowsAsync<FareMatrixUnavailableException>(() =>
                        calculator.CalculateFareQuoteAsync(JeepneyType.Modern, 6m, PassengerType.Student, today));
                }
                else
                {
                    var quote = await calculator.CalculateFareQuoteAsync(
                        JeepneyType.Modern, 6m, PassengerType.Student, today);
                    Assert.Equal(today, quote.FareMatrixEffectiveDate);
                    Assert.Equal(expectedVersion, quote.FareMatrixVersion);
                    Assert.Equal(21.75m, quote.RegularFare);
                    Assert.Equal(17.50m, quote.FinalFare);
                }
            }
            Assert.Empty(db.ChangeTracker.Entries());
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task RiderQuote_IsIdenticalWithEfCoreAndInMemoryRepositories()
        {
            using var connection =
                new SqliteConnection("Data Source=:memory:");

            await connection.OpenAsync();

            var options =
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlite(connection)
                    .Options;

            await using var db = new ApplicationDbContext(options);

            await db.Database.EnsureCreatedAsync();
            await FareMatrixSeeder.SeedAsync(db);

            IFareQuoteService databaseService = new FareCalculationService(new FareMatrixRepository(db));
            IFareQuoteService demoService = new FareCalculationService(new InMemoryFareMatrixRepository());

            var databaseQuote = await databaseService.CalculateFareQuoteAsync(JeepneyType.Modern, 7m, PassengerType.Student);
            var demoQuote = await demoService.CalculateFareQuoteAsync(JeepneyType.Modern, 7m, PassengerType.Student);

            Assert.Equal(databaseQuote, demoQuote);
            Assert.Equal(24.25m, databaseQuote.RegularFare);
            Assert.Equal(19.25m, databaseQuote.FinalFare);
            Assert.Equal(1, databaseQuote.FareMatrixVersion);
            Assert.Equal(new DateOnly(2026, 9, 28), databaseQuote.FareMatrixEffectiveDate);
        }

        [Fact]
        public async Task UpdatedMatrix_UsesNewFareRates()
        {
            using var connection =
                new SqliteConnection("Data Source=:memory:");

            await connection.OpenAsync();

            var options =
                new DbContextOptionsBuilder<FareLangDbContext>()
                    .UseSqlite(connection)
                    .Options;

            await using var db = new FareLangDbContext(options);

            await db.Database.EnsureCreatedAsync();
            await FareMatrixSeeder.SeedAsync(db);

            var updatedVersion = new FareMatrixVersionEntity
            {
                VersionNumber = 2,
                EffectiveDate = new DateOnly(2027, 1, 1),
                Status = FareMatrixStatus.Published,
                Source = "Test fare matrix",
                ChangeNote = "Testing updated rates",

                Rules = new List<FareRuleEntity>
        {
            new()
            {
                JeepneyType = JeepneyType.Traditional,
                BaseFare = 16.00m,
                RatePerKm = 2.50m
            },
            new()
            {
                JeepneyType = JeepneyType.Modern,
                BaseFare = 20.00m,
                RatePerKm = 3.00m
            }
        }
            };

            db.FareMatrixVersions.Add(updatedVersion);
            await db.SaveChangesAsync();

            var repository = new FareMatrixRepository(db);
            var service = new FareCalculationService(repository);

            var oldResult = service.CalculateFareQuote(
                JeepneyType.Modern,
                6,
                new DateOnly(2026, 11, 5));

            var newResult = service.CalculateFareQuote(
                JeepneyType.Modern,
                6,
                new DateOnly(2027, 1, 2));

            Assert.Equal(21.75m, oldResult.RegularFare);
            Assert.Equal(1, oldResult.FareMatrixVersion);

            Assert.Equal(26.00m, newResult.RegularFare);
            Assert.Equal(2, newResult.FareMatrixVersion);
        }


        [Fact]
        public async Task SqliteRepository_CalculatesFractionalDistance()
        {
            using var connection =
                new SqliteConnection("Data Source=:memory:");

            await connection.OpenAsync();

            var options =
                new DbContextOptionsBuilder<FareLangDbContext>()
                    .UseSqlite(connection)
                    .Options;

            await using var db = new FareLangDbContext(options);

            await db.Database.EnsureCreatedAsync();
            await FareMatrixSeeder.SeedAsync(db);

            var repository = new FareMatrixRepository(db);
            var service = new FareCalculationService(repository);

            var result = service.CalculateFareQuote(
                JeepneyType.Traditional,
                5.5m,
                new DateOnly(2026, 11, 5));

            Assert.Equal(17.00m, result.RegularFare);
            Assert.Equal(1, result.FareMatrixVersion);
        }


    }
}
