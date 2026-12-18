using System.Data;
using System.Diagnostics;
using System.Text.RegularExpressions;
using FareLang.Data;
using FareLang.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Explicit("Requires a local SQL Server instance with permission to create and drop test databases.")]
[Category("SqlServer")]
[NonParallelizable]
public sealed class SqlServerMigrationIntegrationTests
{
    private string _instance = @".\SQLEXPRESS";
    private string _database = string.Empty;

    [OneTimeSetUp]
    public void SelectLocalInstance()
    {
        var instance = Environment.GetEnvironmentVariable("FARELANG_TEST_SQL_INSTANCE")?.Trim();
        if (string.IsNullOrEmpty(instance)) return;

        // Only the local instance can change. The fixture owns the database name and authentication.
        if (!Regex.IsMatch(instance, @"\A(?:\.|localhost|\(localdb\))\\[a-z0-9_-]+\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidOperationException(
                @"Set FARELANG_TEST_SQL_INSTANCE to a local instance such as .\SQLEXPRESS or (localdb)\MSSQLLocalDB.");
        _instance = instance;
    }

    [SetUp]
    public async Task CreateEmptyDatabase()
    {
        var name = $"FareLang109_Test_{Guid.NewGuid():N}";
        await ExecuteOnMasterAsync($"CREATE DATABASE [{name}]");
        _database = name;
    }

    [TearDown]
    public async Task RemoveTestDatabase()
    {
        if (_database.Length == 0) return;
        await ExecuteOnMasterAsync($"DROP DATABASE [{_database}]");
        _database = string.Empty;
    }

    [TestCase("--schema-only", 0, 0)]
    [TestCase("--migrate", 1, 2)]
    public async Task RepeatingSetupPreservesSchemaHistoryAndSeed(string command, int versions, int rules)
    {
        // Arrange
        await RunSetupAsync(command);
        using var first = Snapshot(command, 1);

        // Act
        await RunSetupAsync(command);
        using var second = Snapshot(command, 2);

        // Assert
        AssertSetup(first, versions, rules);
        AssertSetup(second, versions, rules);
        Assert.That(second.GetXml(), Is.EqualTo(first.GetXml()), "The second pass changed the database.");

        if (versions > 0)
        {
            // A published v1 can legitimately predate the publication audit table.
            await using var db = Context();
            var published = (await new FareMatrixRepository(db).HistoryAsync()).Single();
            Assert.That(published.Version.VersionNumber, Is.EqualTo(1));
            Assert.That(published.Version.EffectiveDate, Is.EqualTo(new DateOnly(2026, 9, 28)));
            Assert.That(published.Version.Rules[JeepneyType.Traditional], Is.EqualTo(new FareRule(14m, 2m)));
            Assert.That(published.Version.Rules[JeepneyType.Modern], Is.EqualTo(new FareRule(17m, 2.40m)));
            Assert.That(published.Publisher, Is.Null);
            Assert.That(published.PublishedAtUtc, Is.Null);
        }
    }

    [Test]
    public async Task SecondDraftHitsTheFilteredIndexAndLeavesTheFirstDraftIntact()
    {
        // Arrange
        await RunSetupAsync("--migrate");
        await using var db = Context();
        // Keep one connection per context for the repeated reads and writes. No pooled sessions survive teardown.
        await db.Database.OpenConnectionAsync();
        var repository = new FareMatrixRepository(db);

        // The seed is published v1. Publishing v2 must not collide with it or occupy the draft slot.
        var nextVersion = NewDraft();
        nextVersion.EffectiveDate = new DateOnly(2026, 12, 1);
        nextVersion.Rules.Add(new() { JeepneyType = JeepneyType.Modern, BaseFare = 18m, RatePerKm = 2.50m });
        await repository.SaveDraftAsync(nextVersion);
        await repository.PublishAsync(nextVersion, "Local test", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        var draft = NewDraft();
        await repository.SaveDraftAsync(draft);
        var second = NewDraft();

        // Act
        var conflict = Assert.ThrowsAsync<FareDraftConflictException>(() => repository.SaveDraftAsync(second));

        // Assert
        Assert.That(second.VersionNumber, Is.Not.EqualTo(draft.VersionNumber));
        AssertSqlError(conflict!.InnerException, 2601, "IX_FareMatrixVersions_Status");
        await using var reader = Context();
        await reader.Database.OpenConnectionAsync();
        var published = await reader.FareMatrixVersions
            .Where(version => version.Status == FareMatrixStatus.Published)
            .OrderBy(version => version.VersionNumber)
            .Select(version => version.VersionNumber)
            .ToArrayAsync();
        Assert.That(published, Is.EqualTo(new[] { 1, 2 }));
        var remaining = await new FareMatrixRepository(reader).GetDraftAsync();
        Assert.That(remaining!.Id, Is.EqualTo(draft.Id));
        Assert.That(remaining.Revision, Is.EqualTo(draft.Revision));
        Assert.That(remaining.Rules.Single().BaseFare, Is.EqualTo(15.37m));
        Assert.That(remaining.Rules.Single().RatePerKm, Is.EqualTo(2.09m));
        Assert.That(await reader.FareRules.CountAsync(), Is.EqualTo(5));
    }

    [Test]
    public async Task RuleWithoutAMatrixIsRejectedAndNeverStored()
    {
        // Arrange
        await RunSetupAsync("--schema-only");
        await using var db = Context();
        db.FareRules.Add(new FareRuleEntity
        {
            FareMatrixVersionEntityId = 1, JeepneyType = JeepneyType.Modern,
            BaseFare = 17m, RatePerKm = 2.40m
        });

        // Act
        var failure = Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        // Assert
        AssertSqlError(failure, 547, "FK_FareRules_FareMatrixVersions_FareMatrixVersionEntityId");
        await using var reader = Context();
        Assert.That(await reader.FareRules.AnyAsync(), Is.False);
    }

    private static FareMatrixVersionEntity NewDraft() => new()
    {
        EffectiveDate = new DateOnly(2027, 1, 1),
        Status = FareMatrixStatus.Draft,
        Source = "Local test",
        Rules = [new() { JeepneyType = JeepneyType.Traditional, BaseFare = 15.37m, RatePerKm = 2.09m }]
    };

    private static void AssertSqlError(Exception? failure, int number, string constraint)
    {
        Assert.That(failure, Is.InstanceOf<DbUpdateException>());
        Assert.That(failure!.InnerException, Is.TypeOf<SqlException>());
        var sql = (SqlException)failure.InnerException!;
        Assert.That(sql.Number, Is.EqualTo(number));
        Assert.That(sql.Message, Does.Contain(constraint));
    }

    private DataSet Snapshot(string setup, int pass)
    {
        // Reuse the seven ordered SSMS results. Include the actual seed keys and values too.
        using var stream = GetType().Assembly.GetManifestResourceStream("verify-sql-server-schema.sql")!;
        using var script = new StreamReader(stream);
        var sql = script.ReadToEnd() + """

            -- Snapshot: SeedVersions
            SELECT Id, VersionNumber, Status, EffectiveDate, Source, ChangeNote
            FROM farelang.FareMatrixVersions ORDER BY Id;
            -- Snapshot: SeedRules
            SELECT Id, FareMatrixVersionEntityId, JeepneyType, BaseFare, RatePerKm
            FROM farelang.FareRules ORDER BY Id;
            """;
        using var connection = new SqlConnection(ConnectionString(_database));
        connection.Open();
        var snapshot = new DataSet();
        // Keep one session but give each result its own command and failure context.
        var sections = sql.Split("-- Snapshot: ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var section in sections)
        {
            using var query = new StringReader(section);
            var name = query.ReadLine()!;
            using var command = new SqlCommand(query.ReadToEnd(), connection) { CommandTimeout = 30 };
            using var adapter = new SqlDataAdapter(command);
            var result = snapshot.Tables.Count + 1;
            var timer = Stopwatch.StartNew();
            try
            {
                adapter.Fill(snapshot, name);
            }
            catch (SqlException error) when (error.Number == -2)
            {
                throw new TimeoutException(
                    $"Snapshot {setup} pass {pass}, result {result} ({name}) timed out. " +
                    $"SQL Server error -2, command timeout {command.CommandTimeout} s, " +
                    $"elapsed {timer.ElapsedMilliseconds} ms.", error);
            }
            Assert.That(snapshot.Tables.Count, Is.EqualTo(result), $"Expected one result for {name}.");
        }
        return snapshot;
    }

    private void AssertSetup(DataSet snapshot, int versions, int rules)
    {
        using var db = Context();
        var tables = snapshot.Tables;
        Assert.That(tables.Cast<DataTable>().Select(t => t.TableName), Is.EqualTo(new[]
        {
            "MigrationHistory", "RowCounts", "Objects", "Columns", "IndexKeys",
            "ForeignKeys", "CheckConstraints", "SeedVersions", "SeedRules"
        }));
        var migrations = db.Database.GetMigrations().ToArray();
        Assert.That(migrations, Is.Not.Empty);
        Assert.That(tables[0].Rows.Cast<DataRow>().Select(row => row["MigrationId"]), Is.EqualTo(migrations));

        var counts = tables[1].Rows[0];
        Assert.That(counts["DatabaseName"], Is.EqualTo(_database));
        foreach (DataColumn column in counts.Table.Columns)
        {
            if (column.ColumnName == "DatabaseName") continue;
            var expected = column.ColumnName switch
            {
                "Migrations" => migrations.Length,
                "Versions" => versions,
                "Rules" => rules,
                _ => 0 // No audit, transit data or review evidence is seeded.
            };
            Assert.That(counts[column], Is.EqualTo(expected), column.ColumnName);
        }

        Assert.That(tables[2].Select("type_desc = 'USER_TABLE'"), Has.Length.EqualTo(10));
        Assert.That(tables[2].Select("type_desc = 'VIEW'"), Has.Length.EqualTo(2));
        var keys = tables["IndexKeys"]!;
        // Include the EF history key. Losing the same rows on both passes would evade GetXml().
        Assert.That(keys.Rows, Has.Count.EqualTo(22));
        var indexes = keys.AsEnumerable().Select(row => (row["TableName"], row["IndexName"])).Distinct();
        Assert.That(indexes.Count(), Is.EqualTo(15));
        Assert.That(keys.Select("ColumnName IS NULL"), Is.Empty);
        var distanceKey = keys.AsEnumerable()
            .Where(row => row.Field<string>("TableName") == "TripDistanceReadings" && row.Field<bool>("is_primary_key"))
            .Select(row => row["ColumnName"]);
        Assert.That(distanceKey, Is.EqualTo(new[] { "route_id", "trip_id", "trip_fingerprint", "stop_sequence" }));
        Assert.That(keys.Select("is_disabled = true"), Is.Empty);
        var statusIndex = keys.Select(
            "TableName = 'FareMatrixVersions' AND IndexName = 'IX_FareMatrixVersions_Status'").Single();
        Assert.That(statusIndex["ColumnName"], Is.EqualTo("Status"));
        Assert.That(statusIndex["is_unique"], Is.True);
        // SQL Server adds parentheses around the predicate and literal in sys.indexes.
        var filter = statusIndex.Field<string>("filter_definition") ?? string.Empty;
        Assert.That(Regex.Replace(filter, @"[\s()]", string.Empty),
            Is.EqualTo($"[Status]={(int)FareMatrixStatus.Draft}"), $"Unexpected draft index filter: {filter}");
        Assert.That(tables[5].Rows, Has.Count.EqualTo(5));
        Assert.That(tables[6].Rows, Has.Count.EqualTo(22));
        foreach (var constraints in new[] { tables[5], tables[6] })
            Assert.That(constraints.Select("is_disabled = true OR is_not_trusted = true"), Is.Empty);
    }

    private ApplicationDbContext Context() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(ConnectionString(_database)).Options);

    private string ConnectionString(string name) => new SqlConnectionStringBuilder
    {
        DataSource = _instance, InitialCatalog = name, IntegratedSecurity = true,
        Encrypt = true, TrustServerCertificate = true, Pooling = false, ConnectTimeout = 60
    }.ConnectionString;

    private async Task ExecuteOnMasterAsync(string sql)
    {
        await using var connection = new SqlConnection(ConnectionString("master"));
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 90 };
        await command.ExecuteNonQueryAsync();
    }

    private async Task RunSetupAsync(string command)
    {
        // Exercise the real CLI without changing the test runner's configuration or starting a host.
        if (command is not ("--schema-only" or "--migrate"))
            throw new ArgumentOutOfRangeException(nameof(command));

        var start = new ProcessStartInfo("dotnet")
        {
            ArgumentList = { typeof(FareLang.Program).Assembly.Location, command },
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.Environment.Clear();
        foreach (var key in new[] { "PATH", "SystemRoot", "TEMP", "TMP", "USERPROFILE", "LOCALAPPDATA", "DOTNET_ROOT" })
            start.Environment[key] = Environment.GetEnvironmentVariable(key);
        start.Environment["DOTNET_ENVIRONMENT"] = "Testing";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        start.Environment["ConnectionStrings__FareLangSqlServer"] = ConnectionString(_database);
        start.Environment["Logging__LogLevel__Default"] = "Warning";
        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            Assert.Fail($"FareLang {command} timed out.");
        }
        Assert.That(process.ExitCode, Is.Zero, $"FareLang {command} failed.");
    }
}
