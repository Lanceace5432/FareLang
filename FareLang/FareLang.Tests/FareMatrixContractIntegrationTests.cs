using System.ComponentModel.DataAnnotations;
using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Category("Integration")]
public sealed class FareMatrixContractIntegrationTests
{
    private static readonly DateOnly FirstEffectiveDate = new(2026, 9, 28);
    private static readonly DateOnly NextEffectiveDate = new(2027, 1, 1);
    private static readonly FareMatrixVersion Published =
        new InMemoryFareMatrixRepository().GetVersionInEffect(FirstEffectiveDate)!;
    private static readonly FareMatrixVersion Scheduled = Published with
    {
        VersionNumber = 2,
        EffectiveDate = NextEffectiveDate,
        Rules = new Dictionary<JeepneyType, FareRule> { [JeepneyType.Modern] = new(20m, 3m) }
    };
    private static readonly FareMatrixVersion Draft = Scheduled with
    {
        VersionNumber = 3,
        EffectiveDate = FirstEffectiveDate.AddDays(1),
        Status = FareMatrixStatus.Draft,
        Rules = new Dictionary<JeepneyType, FareRule> { [JeepneyType.Modern] = new(50m, 5m) }
    };

    private SqliteConnection _connection = null!;
    private DbContextOptions<FareLangDbContext> _options = null!;

    [SetUp]
    public async Task CreateDatabase()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        _options = new DbContextOptionsBuilder<FareLangDbContext>()
            .UseSqlite(_connection)
            .Options;
        await using var db = new FareLangDbContext(_options);
        await db.Database.EnsureCreatedAsync();
    }

    [TearDown]
    public async Task CloseDatabase() => await _connection.DisposeAsync();

    private static IEnumerable<TestCaseData> EffectiveDateCases()
    {
        yield return new TestCaseData(Array.Empty<FareMatrixVersion>(), FirstEffectiveDate, null, null)
            .SetArgDisplayNames("MissingData");
        yield return new TestCaseData(new[] { Draft }, Draft.EffectiveDate, null, null)
            .SetArgDisplayNames("DraftOnly");
        yield return new TestCaseData(new[] { Scheduled }, NextEffectiveDate.AddDays(-1), null, null)
            .SetArgDisplayNames("FuturePublicationOnly");
        yield return new TestCaseData(new[] { Published }, FirstEffectiveDate, Published, 21.75m)
            .SetArgDisplayNames("PublicationStartsOnEffectiveDate");
        yield return new TestCaseData(new[] { Published, Scheduled, Draft }, NextEffectiveDate.AddDays(-1),
            Published, 21.75m)
            .SetArgDisplayNames("DraftAndFutureRatesDoNotReplaceCurrentRates");
        yield return new TestCaseData(new[] { Published, Scheduled, Draft }, NextEffectiveDate,
            Scheduled, 26m)
            .SetArgDisplayNames("ScheduledPublicationTakesEffect");
    }

    [TestCaseSource(nameof(EffectiveDateCases))]
    public async Task BothRepositoriesReturnTheSameEffectiveQuote(
        FareMatrixVersion[] versions, DateOnly date, FareMatrixVersion? expected, decimal? expectedFare)
    {
        await using var db = new FareLangDbContext(_options);
        db.FareMatrixVersions.AddRange(versions.Select(ToEntity));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        IFareMatrixRepository memory = new InMemoryFareMatrixRepository(versions);
        IFareMatrixRepository sqlite = new FareMatrixRepository(db);

        var memoryVersion = await memory.GetVersionInEffectAsync(date);
        var sqliteVersion = await sqlite.GetVersionInEffectAsync(date);

        Assert.That(memoryVersion?.VersionNumber, Is.EqualTo(expected?.VersionNumber));
        Assert.That(sqliteVersion?.VersionNumber, Is.EqualTo(expected?.VersionNumber));
        if (expected is null)
        {
            Assert.Throws<FareMatrixUnavailableException>(() => Quote(memory, date));
            Assert.Throws<FareMatrixUnavailableException>(() => Quote(sqlite, date));
            return;
        }

        Assert.That(memoryVersion!.EffectiveDate, Is.EqualTo(expected.EffectiveDate));
        Assert.That(sqliteVersion!.EffectiveDate, Is.EqualTo(expected.EffectiveDate));
        var memoryQuote = Quote(memory, date);
        var sqliteQuote = Quote(sqlite, date);
        Assert.That(memoryQuote.RegularFare, Is.EqualTo(expectedFare));
        Assert.That(memoryQuote.FareMatrixVersion, Is.EqualTo(expected.VersionNumber));
        Assert.That(memoryQuote.FareMatrixEffectiveDate, Is.EqualTo(expected.EffectiveDate));
        Assert.That(sqliteQuote, Is.EqualTo(memoryQuote));
    }

    [Test]
    public async Task SaveRejectsInvalidAmountAndKeepsStoredDraft()
    {
        await using var db = new FareLangDbContext(_options);
        var service = new FareMatrixService(new FareMatrixRepository(db));
        var proposal = new FareMatrixDraftModel
        {
            TraditionalBaseFare = 16m,
            TraditionalRatePerKm = 2.50m,
            ModernBaseFare = 20m,
            ModernRatePerKm = 3m,
            EffectiveDate = NextEffectiveDate,
            Source = "Test guide",
            ChangeNote = "Original draft"
        };
        await service.SaveAsync(proposal, "test-admin");
        var edit = await service.GetEditorAsync();
        var revision = edit.Revision;
        edit.ModernBaseFare = 20.001m;
        edit.ChangeNote = "Rejected edit";

        var error = Assert.ThrowsAsync<ValidationException>(() => service.SaveAsync(edit, "test-admin"));

        await using var readDb = new FareLangDbContext(_options);
        var stored = await readDb.FareMatrixVersions.Include(version => version.Rules).SingleAsync();
        Assert.That(error!.ValidationResult.MemberNames, Does.Contain(nameof(edit.ModernBaseFare)));
        Assert.That(revision, Is.Not.Null);
        Assert.That(stored.Revision, Is.EqualTo(revision));
        Assert.That(stored.Status, Is.EqualTo(FareMatrixStatus.Draft));
        Assert.That(stored.ChangeNote, Is.EqualTo("Original draft"));
        Assert.That(stored.Rules.Single(rule => rule.JeepneyType == JeepneyType.Modern).BaseFare,
            Is.EqualTo(20m));
    }

    private static FareQuote Quote(IFareMatrixRepository repository, DateOnly date) =>
        new FareCalculationService(repository).CalculateFareQuote(JeepneyType.Modern, 6m, date);

    private static FareMatrixVersionEntity ToEntity(FareMatrixVersion version) => new()
    {
        VersionNumber = version.VersionNumber,
        EffectiveDate = version.EffectiveDate,
        Status = version.Status,
        Source = version.Source,
        ChangeNote = version.ChangeNote,
        Rules = version.Rules.Select(entry => new FareRuleEntity
        {
            JeepneyType = entry.Key,
            BaseFare = entry.Value.BaseFare,
            RatePerKm = entry.Value.RatePerKm
        }).ToList()
    };
}
