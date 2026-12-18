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
public sealed class DraftChangeNUnitTests
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private DbContextOptions<FareLangDbContext> options = null!;
    private FareLangDbContext Open() => new(options);
    private static FareMatrixService Editor(FareLangDbContext db) => new(new FareMatrixRepository(db));

    [SetUp]
    public async Task CreateIsolatedDatabase()
    {
        await connection.OpenAsync();
        options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(connection).Options;
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
        // The legacy published matrix deliberately has no publication audit.
        await FareMatrixSeeder.SeedAsync(db);
    }

    [TearDown]
    public async Task CloseDatabase() => await connection.DisposeAsync();

    private async Task<Guid> CreateDraft()
    {
        await using var db = Open();
        var service = Editor(db);
        await service.SaveAsync(new FareMatrixDraftModel
        {
            Source = "Synthetic", ChangeNote = "Opening draft", EffectiveDate = new(2030, 1, 1),
            TraditionalBaseFare = 16m, TraditionalRatePerKm = 2.10m,
            ModernBaseFare = 20m, ModernRatePerKm = 2.60m
        }, "creator");
        return (await service.GetEditorAsync()).Revision!.Value;
    }

    // Read all tables independently so an orphan cannot disappear behind an inner join.
    private async Task<object[]> StoredRows()
    {
        await using var db = Open();
        var versions = await db.FareMatrixVersions.OrderBy(v => v.Id).Select(v => new
        {
            v.Id, v.VersionNumber, v.Status, v.Revision, v.EffectiveDate, v.Source, v.ChangeNote,
            v.CreatedAtUtc, v.CreatedBy, v.UpdatedAtUtc
        }).ToListAsync();
        var rules = await db.FareRules.OrderBy(r => r.Id).Select(r => new
        {
            r.Id, r.FareMatrixVersionEntityId, r.JeepneyType, r.BaseFare, r.RatePerKm
        }).ToListAsync();
        var audits = await db.FarePublications.OrderBy(p => p.VersionId)
            .Select(p => new { p.VersionId, p.PublishedBy, p.PublishedAtUtc }).ToListAsync();
        Assert.That(rules.All(r => versions.Any(v => v.Id == r.FareMatrixVersionEntityId)), Is.True);
        return [.. versions, .. rules, .. audits];
    }

    [Test]
    public async Task EditRotatesRevisionAndUpdatesBothRulesInPlace()
    {
        // Arrange
        var original = await CreateDraft();
        await using var db = Open();
        var editor = Editor(db);
        var model = await editor.GetEditorAsync();
        var before = await db.FareRules.OrderBy(r => r.Id).Select(r => new { r.Id, r.FareMatrixVersionEntityId }).ToListAsync();
        model.TraditionalBaseFare = 16.25m;
        model.TraditionalRatePerKm = 2.15m;
        model.ModernBaseFare = 21.50m;
        model.ModernRatePerKm = 2.65m;
        model.ChangeNote = "Both vehicles";

        // Act
        await editor.SaveAsync(model, "second editor");

        // Assert
        await using var check = Open();
        var saved = await Editor(check).GetEditorAsync();
        Assert.That(saved.Revision, Is.Not.Null.And.Not.EqualTo(original).And.Not.EqualTo(Guid.Empty));
        Assert.That(saved.CreatedBy, Is.EqualTo("creator"));
        Assert.That(saved.ChangeNote, Is.EqualTo("Both vehicles"));
        Assert.That(saved.TraditionalBaseFare, Is.EqualTo(16.25m));
        Assert.That(saved.TraditionalRatePerKm, Is.EqualTo(2.15m));
        Assert.That(saved.ModernBaseFare, Is.EqualTo(21.50m));
        Assert.That(saved.ModernRatePerKm, Is.EqualTo(2.65m));
        var after = await check.FareRules.OrderBy(r => r.Id).Select(r => new { r.Id, r.FareMatrixVersionEntityId }).ToListAsync();
        Assert.That(after, Is.EqualTo(before));
        Assert.That(await check.FareMatrixVersions.CountAsync(), Is.EqualTo(2));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(2655)]
    public async Task InvalidModernRateCannotPartiallySaveTraditionalEdit(int thousandths)
    {
        // Arrange
        await CreateDraft();
        var before = await StoredRows();
        await using var db = Open();
        var service = Editor(db);
        var model = await service.GetEditorAsync();
        model.TraditionalBaseFare = 25m;
        model.ModernRatePerKm = thousandths / 1000m;

        // Act
        Task Save() => service.SaveAsync(model, "editor");

        // Assert
        Assert.ThrowsAsync<ValidationException>(Save);
        Assert.That(await StoredRows(), Is.EqualTo(before));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task StaleTrackedEditorCannotChangeOrDeleteWinningRules(bool discard)
    {
        // Arrange two independent contexts tracking the same original revision.
        var original = await CreateDraft();
        await using var first = Open();
        await using var second = Open();
        var winner = await Editor(first).GetEditorAsync();
        var stale = await Editor(second).GetEditorAsync();
        Assert.That(stale.Revision, Is.EqualTo(original));
        winner.ModernRatePerKm = 3.25m;
        await Editor(first).SaveAsync(winner, "winner");
        var committed = await StoredRows();
        stale.TraditionalBaseFare = 99m;

        // Act
        Task Submit() => discard ? Editor(second).DiscardAsync(original) : Editor(second).SaveAsync(stale, "late");

        // Assert the conflict reached EF, including rollback of any pending child changes.
        var conflict = Assert.ThrowsAsync<FareDraftConflictException>(Submit);
        Assert.That(conflict!.InnerException, Is.InstanceOf<DbUpdateConcurrencyException>());
        Assert.That(await StoredRows(), Is.EqualTo(committed));
        await using var check = Open();
        var saved = await Editor(check).GetEditorAsync();
        Assert.That(saved.Revision, Is.Not.EqualTo(original));
        Assert.That(saved.ModernRatePerKm, Is.EqualTo(3.25m));
        Assert.That(saved.TraditionalBaseFare, Is.EqualTo(16m));
    }

    [Test]
    public async Task DiscardRemovesOnlyDraftAndChildrenAndRepeatIsSafe()
    {
        // Arrange
        var published = await StoredRows();
        var revision = await CreateDraft();
        await using var first = Open();

        // Act
        await Editor(first).DiscardAsync(revision);
        var afterDiscard = await StoredRows();
        await using var second = Open();
        Task Repeat() => Editor(second).DiscardAsync(revision);

        // Assert
        Assert.That(afterDiscard, Is.EqualTo(published));
        Assert.ThrowsAsync<FareDraftConflictException>(Repeat);
        Assert.That(await StoredRows(), Is.EqualTo(published));
    }

    [Test]
    public async Task SavingAnEditorWhoseDraftWasDiscardedCannotRecreateIt()
    {
        // Arrange
        var published = await StoredRows();
        var revision = await CreateDraft();
        await using var first = Open();
        var stale = await Editor(first).GetEditorAsync();
        await Editor(first).DiscardAsync(revision);
        Assert.That(await StoredRows(), Is.EqualTo(published));
        await using var request = Open();

        // Act
        Task Save() => Editor(request).SaveAsync(stale, "late");

        // Assert
        Assert.ThrowsAsync<FareDraftConflictException>(Save);
        Assert.That(await StoredRows(), Is.EqualTo(published));
    }

    [Test]
    public async Task PublishedMatrixWithoutAuditCannotBeDiscarded()
    {
        // Arrange
        var before = await StoredRows();
        await using var db = Open();
        var published = await db.FareMatrixVersions.Include(v => v.Rules).SingleAsync();
        Assert.That(published.Status, Is.EqualTo(FareMatrixStatus.Published));
        Assert.That(await db.FarePublications.AnyAsync(), Is.False);

        // Act at the repository boundary because the editor only loads open drafts.
        Task Delete() => new FareMatrixRepository(db).DiscardDraftAsync(published);

        // Assert
        Assert.ThrowsAsync<InvalidOperationException>(Delete);
        Assert.That(await StoredRows(), Is.EqualTo(before));
    }

    [Test]
    public async Task DiscardFromBeforePublicationCannotDeletePublishedRulesOrAudit()
    {
        // Arrange
        var revision = await CreateDraft();
        await using var stale = Open();
        var open = await Editor(stale).GetEditorAsync();
        await using var publisher = Open();
        await Editor(publisher).PublishAsync(revision, true, "publisher");
        var published = await StoredRows();

        // Act
        Task Delete() => Editor(stale).DiscardAsync(open.Revision!.Value);

        // Assert
        Assert.ThrowsAsync<FareDraftConflictException>(Delete);
        Assert.That(await StoredRows(), Is.EqualTo(published));
        await using var check = Open();
        Assert.That(await check.FarePublications.CountAsync(), Is.EqualTo(1));
        Assert.That(await check.FareRules.CountAsync(), Is.EqualTo(4));
        Assert.That(await check.FareMatrixVersions.AllAsync(v => v.Status == FareMatrixStatus.Published), Is.True);
    }
}
