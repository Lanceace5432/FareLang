
using FareLang.Data;
using FareLang.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FareLang.Tests
{
    public class SqliteFareMatrixRepositoryTests
    {
        [Fact]
        public async Task SqliteRepository_ReturnsCorrectFare()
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

            var repository = new SqliteFareMatrixRepository(db);
            var service = new FareCalculationService(repository);

            var result = service.CalculateFareQuote(
                JeepneyType.Modern,
                6,
                new DateOnly(2026, 11, 5));

            Assert.Equal(21.75m, result.RegularFare);
            Assert.Equal(1, result.FareMatrixVersion);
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

            var repository = new SqliteFareMatrixRepository(db);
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

            var repository = new SqliteFareMatrixRepository(db);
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
