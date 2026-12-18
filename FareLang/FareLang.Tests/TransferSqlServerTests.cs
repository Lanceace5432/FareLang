using FareLang.Data;
using FareLang.Services;
using FareLang.Transfer;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Explicit("Requires a private FareLang113_Test LocalDB instance with both #99 database names unused.")]
[Category("SqlServer"), NonParallelizable]
public sealed class TransferSqlServerTests
{
    private readonly List<string> created = [];

    private static string Connection(string database) => new SqlConnectionStringBuilder
    {
        DataSource = @"(localdb)\FareLang113_Test", InitialCatalog = database,
        IntegratedSecurity = true, TrustServerCertificate = true, Pooling = false
    }.ConnectionString;

    private static ApplicationDbContext Context(string target) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(target,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "farelang")).Options);

    private static async Task MasterAsync(string sql)
    {
        await using var db = new SqlConnection(Connection("master"));
        await db.OpenAsync();
        await using var command = new SqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string> CreateAsync(string database)
    {
        // CREATE must succeed before we take ownership. Never reuse an existing fixture.
        var path = Path.Combine(Path.GetTempPath(), $"FareLang113_{Guid.NewGuid():N}").Replace("'", "''");
        await MasterAsync($"""
            CREATE DATABASE [{database}]
            ON (NAME = N'test_data', FILENAME = N'{path}.mdf')
            LOG ON (NAME = N'test_log', FILENAME = N'{path}.ldf')
            """);
        created.Add(database);
        var target = Connection(database);
        await using var context = Context(target);
        await context.Database.MigrateAsync();
        return target;
    }

    [TearDown]
    public async Task Cleanup()
    {
        foreach (var database in created.ToArray())
        {
            await MasterAsync($"DROP DATABASE [{database}]");
            created.Remove(database);
        }
    }

    private static async Task<Dictionary<string, int>> CountsAsync(string target)
    {
        await using var db = new SqlConnection(target);
        await db.OpenAsync();
        var counts = new Dictionary<string, int>();
        foreach (var map in TransferMapping.Tables)
        {
            await using var command = new SqlCommand($"SELECT COUNT(*) FROM farelang.[{map.Target}]", db);
            counts.Add(map.Target, (int)(await command.ExecuteScalarAsync())!);
        }
        return counts;
    }

    [TestCase("duplicate", 2627)]
    [TestCase("malformed", 547)]
    [TestCase("orphan", 547)]
    public async Task BadTripRollsBackAlreadyStagedRoutes(string fault, int errorNumber)
    {
        // Arrange. Bypass source validation deliberately to exercise the database constraints.
        var target = await CreateAsync(ImportOptions.DisposableDatabase);
        var fixture = new TransferFixture();
        var trips = fixture["Trips"].Rows;
        if (fault == "duplicate") trips.Add(trips[0].ItemArray);
        if (fault == "malformed") trips[0]["trip_id"] = "padded ";
        if (fault == "orphan") trips[0]["route_id"] = "missing";

        // Act
        Task Import() => fixture.Writer.ExecuteAsync(target, ImportMode.TransitFailure);

        // Assert
        var error = Assert.ThrowsAsync<SqlException>(Import);
        Assert.That(error!.Number, Is.EqualTo(errorNumber));
        Assert.That((await CountsAsync(target)).Values, Is.All.Zero);
    }

    [Test]
    public async Task FailureAfterFareWritesRollsBackRowsAndDetectsIdentityChanges()
    {
        // Arrange
        var target = await CreateAsync(ImportOptions.DisposableDatabase);
        var writer = new TransferFixture().Writer;

        // Act
        var failure = Assert.ThrowsAsync<TransferException>(() => writer.ExecuteAsync(target, ImportMode.FailureRehearsal));
        var counts = await CountsAsync(target);
        await using var db = new SqlConnection(target);
        await db.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT COUNT(*) FROM sys.identity_columns
            WHERE OBJECT_SCHEMA_NAME(object_id) = 'farelang' AND last_value IS NOT NULL
            """, db);
        var allocated = (int)(await command.ExecuteScalarAsync())!;

        // Assert. SQL Server can retain allocated values even when all rows roll back.
        Assert.That(counts.Values, Is.All.Zero);
        if (allocated == 0)
            Assert.That(failure!.Message, Does.Contain("after both identity tables"));
        else
        {
            Assert.That(failure!.Message, Does.Contain("Identity allocation changed"));
            var retry = Assert.ThrowsAsync<TransferException>(() => writer.ExecuteAsync(target, ImportMode.Rehearsal));
            Assert.That(retry!.Message, Does.Contain("Use a fresh schema-only database"));
        }
    }

    [Test]
    public async Task InterruptedImportRollsBackThenFreshCommitAndReplayKeepOneCopy()
    {
        // Arrange
        var rehearsal = await CreateAsync(ImportOptions.DisposableDatabase);
        var target = await CreateAsync(ImportOptions.FixtureCommitDatabase);
        var fixture = new TransferFixture();
        SourceGuard.CheckCounts(fixture.Tables);
        fixture.Pilot.Validate(fixture.Validate(), fixture.Tables);
        var writer = fixture.Writer;

        // Act. #99 requires distinct local databases for rehearsal and commit.
        var interrupted = Assert.ThrowsAsync<TransferException>(() => writer.ExecuteAsync(rehearsal, ImportMode.TransitFailure));
        var rolledBack = await CountsAsync(rehearsal);
        await writer.ExecuteAsync(target, ImportMode.FixtureCommit);
        var committed = await CountsAsync(target);
        var replay = Assert.ThrowsAsync<TransferException>(() => writer.ExecuteAsync(target, ImportMode.FixtureCommit));
        var final = await CountsAsync(target);

        // Assert using independent reads after transaction completion.
        Assert.That(interrupted!.Message, Does.Contain("before identity writes"));
        Assert.That(rolledBack.Values, Is.All.Zero);
        Assert.That(committed, Is.EqualTo(fixture.Tables.ToDictionary(p => p.Key.Target, p => p.Value.Rows.Count)));
        Assert.That(replay!.Message, Does.Contain("Destination must be empty"));
        Assert.That(final, Is.EqualTo(committed));

        await using var connection = new SqlConnection(target);
        await connection.OpenAsync();
        await using var query = new SqlCommand("""
            SELECT stop_sequence, stop_id FROM farelang.StopTimes
            WHERE trip_id = N'FL99_TEST_T_001' ORDER BY stop_sequence
            """, connection);
        var sequence = new List<(int, string)>();
        await using (var reader = await query.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                sequence.Add((reader.GetInt32(0), reader.GetString(1)));
        Assert.That(sequence, Is.EqualTo(new[] { (1, "FL99_TEST_S_001A"), (3, "FL99_TEST_S_001B"), (4, "FL99_TEST_S_001A") }));

        await using var db = Context(target);
        Assert.That(await db.FareMatrixVersions.OrderBy(v => v.Id).Select(v => v.Id).ToArrayAsync(),
            Is.EqualTo(new[] { 101, 205, 309 }));
        var visits = await db.ReviewedRouteStops.OrderBy(v => v.Sequence).ToListAsync();
        Assert.That(visits.Count(v => v.CumulativeKm == null), Is.EqualTo(12));
        Assert.That(visits.Single(v => v.TripId == "MJ_TR_9279677" && v.Sequence == 2).CumulativeKm, Is.EqualTo(0.123456789m));
        var fares = new FareCalculationService(new FareMatrixRepository(db));
        var date = new DateOnly(2021, 1, 1);
        var traditional = await fares.CalculateFareQuoteAsync(JeepneyType.Traditional, 4m, PassengerType.Regular, date);
        var modern = await fares.CalculateFareQuoteAsync(JeepneyType.Modern, 6m, PassengerType.Student, date);
        Assert.That(traditional.FinalFare, Is.EqualTo(13.25m));
        Assert.That(modern.RegularFare, Is.EqualTo(18.75m));
        Assert.That(modern.FinalFare, Is.EqualTo(15m));
    }
}
