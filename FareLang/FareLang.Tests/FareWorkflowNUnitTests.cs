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
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class FareWorkflowNUnitTests
{
    private static readonly DateOnly OriginalDate = new(2026, 9, 28);
    private static readonly DateOnly ChangeDate = new(2027, 1, 1);
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 15, 59, 59, TimeSpan.Zero);
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private DbContextOptions<ApplicationDbContext> _options = null!;

    [SetUp]
    public async Task CreateDatabase()
    {
        await _connection.OpenAsync();
        _options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options;
        await using var db = new ApplicationDbContext(_options);
        await db.Database.EnsureCreatedAsync();

        // Model an imported publication without an audit, independent of the demo seed.
        db.FareMatrixVersions.Add(new FareMatrixVersionEntity
        {
            VersionNumber = 1,
            EffectiveDate = OriginalDate,
            Status = FareMatrixStatus.Published,
            Source = "Original test guide",
            ChangeNote = "Opening rates",
            Rules =
            [
                new() { JeepneyType = JeepneyType.Traditional, BaseFare = 14m, RatePerKm = 2m },
                new() { JeepneyType = JeepneyType.Modern, BaseFare = 17m, RatePerKm = 2.40m }
            ]
        });
        await db.SaveChangesAsync();
    }

    [TearDown]
    public async Task CloseDatabase() => await _connection.DisposeAsync();

    [Test]
    public async Task SavedDraftRoundTripsBothRulesWithoutChangingPublicFares()
    {
        var proposal = Proposal();
        await using var writer = new ApplicationDbContext(_options);

        await Management(writer).SaveAsync(proposal, "author");

        await using var reader = new ApplicationDbContext(_options);
        var saved = await Management(reader).GetEditorAsync();
        Assert.That(saved.Revision, Is.Not.Null.And.Not.EqualTo(Guid.Empty));
        Assert.That(saved.EffectiveDate, Is.EqualTo(ChangeDate));
        Assert.That(saved.Source, Is.EqualTo(proposal.Source));
        Assert.That(saved.ChangeNote, Is.EqualTo(proposal.ChangeNote));
        Assert.That(saved.CreatedBy, Is.EqualTo("author"));
        Assert.That(saved.CreatedAtUtc, Is.EqualTo(Now.UtcDateTime));
        Assert.That(saved.TraditionalBaseFare, Is.EqualTo(16m));
        Assert.That(saved.TraditionalRatePerKm, Is.EqualTo(2.50m));
        Assert.That(saved.ModernBaseFare, Is.EqualTo(20m));
        Assert.That(saved.ModernRatePerKm, Is.EqualTo(3m));
        var quote = await Quotes(reader).CalculateFareQuoteAsync(
            JeepneyType.Modern, 6m, PassengerType.Regular, ChangeDate);
        Assert.That(quote.FareMatrixVersion, Is.EqualTo(1));
        Assert.That(quote.FinalFare, Is.EqualTo(21.75m));
        Assert.That(await reader.FarePublications.AnyAsync(), Is.False);
    }

    [Test]
    public async Task SecondCreateCannotReplaceAnOpenDraftOrAppendRules()
    {
        var revision = await CreateDraftAsync();
        var competing = Proposal();
        competing.TraditionalBaseFare = 18m;
        competing.TraditionalRatePerKm = 2.75m;
        competing.ModernBaseFare = 22m;
        competing.ModernRatePerKm = 3.50m;
        await using var writer = new ApplicationDbContext(_options);

        Assert.ThrowsAsync<FareDraftConflictException>(() => Management(writer).SaveAsync(competing, "second"));

        await using var reader = new ApplicationDbContext(_options);
        var draft = await reader.FareMatrixVersions.Include(v => v.Rules)
            .SingleAsync(v => v.Status == FareMatrixStatus.Draft);
        Assert.That(draft.Revision, Is.EqualTo(revision));
        Assert.That(draft.CreatedBy, Is.EqualTo("author"));
        Assert.That(draft.Rules, Has.Count.EqualTo(2));
        var traditional = draft.Rules.Single(r => r.JeepneyType == JeepneyType.Traditional);
        var modern = draft.Rules.Single(r => r.JeepneyType == JeepneyType.Modern);
        Assert.That(traditional.BaseFare, Is.EqualTo(16m));
        Assert.That(traditional.RatePerKm, Is.EqualTo(2.50m));
        Assert.That(modern.BaseFare, Is.EqualTo(20m));
        Assert.That(modern.RatePerKm, Is.EqualTo(3m));
        Assert.That(await reader.FareRules.CountAsync(), Is.EqualTo(4));
    }

    [TestCase(-1, 6, 1, 21.75)]
    [TestCase(0, 3.9, 2, 20)]
    [TestCase(0, 4, 2, 20)]
    [TestCase(0, 4.1, 2, 20.25)]
    [TestCase(1, 6, 2, 26)]
    public async Task RiderUsesEffectiveRatesAcrossTheFourKmBoundary(
        int daysFromChange, decimal km, int expectedVersion, decimal expectedFare)
    {
        await PublishNextVersionAsync();
        await using var reader = new ApplicationDbContext(_options);

        var quote = await Quotes(reader).CalculateFareQuoteAsync(
            JeepneyType.Modern, km, PassengerType.Regular, ChangeDate.AddDays(daysFromChange));

        Assert.That(quote.FareMatrixVersion, Is.EqualTo(expectedVersion));
        Assert.That(quote.FareMatrixEffectiveDate, Is.EqualTo(expectedVersion == 1 ? OriginalDate : ChangeDate));
        Assert.That(quote.RegularFare, Is.EqualTo(expectedFare));
        Assert.That(quote.FinalFare, Is.EqualTo(expectedFare));
    }

    [TestCase(PassengerType.Student)]
    [TestCase(PassengerType.SeniorCitizen)]
    [TestCase(PassengerType.Pwd)]
    public async Task DiscountAppliesBeforeQuarterPesoRounding(PassengerType passenger)
    {
        await using var reader = new ApplicationDbContext(_options);

        var quote = await Quotes(reader).CalculateFareQuoteAsync(
            JeepneyType.Modern, 7m, passenger, OriginalDate);

        // 24.20 x 0.8 = 19.36 rounds to 19.25. Discounting 24.25 instead would yield 19.50.
        Assert.That(quote.RegularFare, Is.EqualTo(24.25m));
        Assert.That(quote.DiscountPercentage, Is.EqualTo(20m));
        Assert.That(quote.FinalFare, Is.EqualTo(19.25m));
        Assert.That(quote.DiscountAmount, Is.EqualTo(5m));
    }

    [Test]
    public async Task MissingRuleInEffectiveVersionCannotFallBackToAnOlderFare()
    {
        // The scheduled publication in #127 contains only a Modern rule.
        await using var writer = new ApplicationDbContext(_options);
        writer.FareMatrixVersions.Add(new FareMatrixVersionEntity
        {
            VersionNumber = 2,
            Status = FareMatrixStatus.Published,
            EffectiveDate = ChangeDate,
            Rules = [new() { JeepneyType = JeepneyType.Modern, BaseFare = 20m, RatePerKm = 3m }]
        });
        await writer.SaveChangesAsync();
        await using var reader = new ApplicationDbContext(_options);
        var service = Quotes(reader);

        var previous = await service.CalculateFareQuoteAsync(
            JeepneyType.Traditional, 6m, PassengerType.Regular, ChangeDate.AddDays(-1));
        var modern = await service.CalculateFareQuoteAsync(
            JeepneyType.Modern, 6m, PassengerType.Regular, ChangeDate);

        Assert.That(previous.FinalFare, Is.EqualTo(18m));
        Assert.That(modern.FinalFare, Is.EqualTo(26m));
        Assert.ThrowsAsync<InvalidFareRuleException>(() => service.CalculateFareQuoteAsync(
            JeepneyType.Traditional, 6m, PassengerType.Regular, ChangeDate));
    }

    [Test]
    public async Task RepeatedPublicationLeavesExactlyOneAuditForTheSavedVersion()
    {
        var revision = await CreateDraftAsync();
        await using var publisher = new ApplicationDbContext(_options);
        var draftId = await publisher.FareMatrixVersions.Where(v => v.Revision == revision)
            .Select(v => v.Id).SingleAsync();

        await Management(publisher).PublishAsync(revision, true, "publisher");
        await using var retry = new ApplicationDbContext(_options);
        Assert.ThrowsAsync<FareDraftConflictException>(() => Management(retry).PublishAsync(revision, true, "retry"));

        await using var reader = new ApplicationDbContext(_options);
        var version = await reader.FareMatrixVersions.SingleAsync(v => v.Id == draftId);
        var audit = await reader.FarePublications.SingleAsync();
        Assert.That(version.Status, Is.EqualTo(FareMatrixStatus.Published));
        Assert.That(version.Revision, Is.Null);
        Assert.That(audit.VersionId, Is.EqualTo(draftId));
        Assert.That(audit.PublishedBy, Is.EqualTo("publisher"));
        Assert.That(audit.PublishedAtUtc, Is.EqualTo(Now.UtcDateTime));
        Assert.That(await reader.FareMatrixVersions.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task UnconfirmedPublicationLeavesDraftAndHistoryUntouched()
    {
        var revision = await CreateDraftAsync();
        await using var writer = new ApplicationDbContext(_options);

        Assert.ThrowsAsync<ValidationException>(() => Management(writer).PublishAsync(revision, false, "publisher"));

        await using var reader = new ApplicationDbContext(_options);
        Assert.That((await Management(reader).GetEditorAsync()).Revision, Is.EqualTo(revision));
        Assert.That(await reader.FarePublications.AnyAsync(), Is.False);
        Assert.That((await Management(reader).GetHistoryPageAsync()).Publications, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task IncompleteDraftCannotBePublishedEvenWithConfirmation()
    {
        var revision = await CreateDraftAsync();
        // Simulate a stored draft with a missing rule, bypassing the editor's validation.
        await using (var setup = new ApplicationDbContext(_options))
        {
            var draft = await new FareMatrixRepository(setup).GetDraftAsync();
            setup.FareRules.Remove(draft!.Rules.Single(r => r.JeepneyType == JeepneyType.Traditional));
            await setup.SaveChangesAsync();
        }

        await using var writer = new ApplicationDbContext(_options);
        Assert.ThrowsAsync<ValidationException>(() => Management(writer).PublishAsync(revision, true, "publisher"));

        await using var reader = new ApplicationDbContext(_options);
        var saved = await Management(reader).GetEditorAsync();
        Assert.That(saved.Revision, Is.EqualTo(revision));
        Assert.That(saved.TraditionalBaseFare, Is.Null);
        Assert.That(await reader.FarePublications.AnyAsync(), Is.False);
        var quote = await Quotes(reader).CalculateFareQuoteAsync(
            JeepneyType.Traditional, 6m, PassengerType.Regular, ChangeDate);
        Assert.That(quote.FareMatrixVersion, Is.EqualTo(1));
        Assert.That(quote.FinalFare, Is.EqualTo(18m));
    }

    [Test]
    public async Task RestoringAndEditingAnEarlierVersionPreservesBothPublications()
    {
        await PublishNextVersionAsync();
        var restoreDate = ChangeDate.AddDays(10);
        await using var writer = new ApplicationDbContext(_options);

        await Management(writer).RestoreAsync(1, restoreDate, "Reuse original rates", "restorer");

        await using var editor = new ApplicationDbContext(_options);
        var restored = await Management(editor).GetEditorAsync();
        Assert.That(restored.Revision, Is.Not.Null);
        Assert.That(restored.EffectiveDate, Is.EqualTo(restoreDate));
        Assert.That(restored.Source, Is.EqualTo("Original test guide"));
        Assert.That(restored.CreatedBy, Is.EqualTo("restorer"));
        Assert.That(restored.TraditionalBaseFare, Is.EqualTo(14m));
        Assert.That(restored.TraditionalRatePerKm, Is.EqualTo(2m));
        Assert.That(restored.ModernBaseFare, Is.EqualTo(17m));
        Assert.That(restored.ModernRatePerKm, Is.EqualTo(2.40m));

        restored.ModernBaseFare = 19m;
        await Management(editor).SaveAsync(restored, "editor");

        await using var reader = new ApplicationDbContext(_options);
        var draft = await new FareMatrixRepository(reader).GetDraftAsync();
        Assert.That(draft, Is.Not.Null);
        Assert.That(draft!.VersionNumber, Is.EqualTo(3));
        Assert.That(draft.Rules.Single(r => r.JeepneyType == JeepneyType.Modern).BaseFare, Is.EqualTo(19m));
        var history = (await Management(reader).GetHistoryPageAsync()).Publications;
        Assert.That(history.Select(h => h.Version.VersionNumber), Is.EqualTo(new[] { 2, 1 }));
        Assert.That(history[0].Version.EffectiveDate, Is.EqualTo(ChangeDate));
        Assert.That(history[0].Version.Rules[JeepneyType.Traditional], Is.EqualTo(new FareRule(16m, 2.50m)));
        Assert.That(history[0].Publisher, Is.EqualTo("publisher"));
        Assert.That(history[0].PublishedAtUtc, Is.EqualTo(Now.UtcDateTime));
        Assert.That(history[0].Version.Rules[JeepneyType.Modern], Is.EqualTo(new FareRule(20m, 3m)));
        Assert.That(history[1].Version.EffectiveDate, Is.EqualTo(OriginalDate));
        Assert.That(history[1].Version.Rules[JeepneyType.Traditional], Is.EqualTo(new FareRule(14m, 2m)));
        Assert.That(history[1].Publisher, Is.Null);
        Assert.That(history[1].Version.Rules[JeepneyType.Modern], Is.EqualTo(new FareRule(17m, 2.40m)));
        var quote = await Quotes(reader).CalculateFareQuoteAsync(
            JeepneyType.Modern, 6m, PassengerType.Regular, restoreDate);
        Assert.That(quote.FareMatrixVersion, Is.EqualTo(2));
        Assert.That(quote.FinalFare, Is.EqualTo(26m));
    }

    private async Task<Guid> CreateDraftAsync()
    {
        await using var db = new ApplicationDbContext(_options);
        var service = Management(db);
        await service.SaveAsync(Proposal(), "author");
        return (await service.GetEditorAsync()).Revision!.Value;
    }

    private async Task PublishNextVersionAsync()
    {
        var revision = await CreateDraftAsync();
        await using var db = new ApplicationDbContext(_options);
        await Management(db).PublishAsync(revision, true, "publisher");
    }

    private static FareMatrixDraftModel Proposal() => new()
    {
        EffectiveDate = ChangeDate,
        Source = "Revised test guide",
        ChangeNote = "Change both vehicle rates",
        TraditionalBaseFare = 16m, TraditionalRatePerKm = 2.50m,
        ModernBaseFare = 20m, ModernRatePerKm = 3m
    };

    private static FareMatrixService Management(ApplicationDbContext db) =>
        new(new FareMatrixRepository(db), new FixedClock());

    private static FareCalculationService Quotes(ApplicationDbContext db) => new(new FareMatrixRepository(db));

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
