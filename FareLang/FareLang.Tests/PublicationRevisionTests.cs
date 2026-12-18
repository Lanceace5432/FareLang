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
public sealed class PublicationRevisionTests
{
    private SqliteConnection _connection = null!;
    private FareLangDbContext Context() =>
        new(new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(_connection).Options);

    [SetUp]
    public async Task CreateDraft()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        await using var db = Context();
        await db.Database.EnsureCreatedAsync();
        await FareMatrixSeeder.SeedAsync(db);
        await new FareMatrixService(new FareMatrixRepository(db)).SaveAsync(new FareMatrixDraftModel
        {
            TraditionalBaseFare = 16m, TraditionalRatePerKm = 2.50m,
            ModernBaseFare = 20m, ModernRatePerKm = 3m,
            EffectiveDate = new DateOnly(2030, 1, 1), Source = "Test rates", ChangeNote = "Saved rates"
        }, "Editor");
    }

    [TearDown]
    public async Task CloseDatabase() => await _connection.DisposeAsync();

    [TestCase(true)]
    [TestCase(false)]
    public async Task ConfirmationCannotPublishUnsavedChanges(bool changeChild)
    {
        await using var db = Context();
        var repository = new FareMatrixRepository(db);
        var draft = (await repository.GetDraftAsync())!;
        var revision = draft.Revision!.Value;
        if (changeChild)
            draft.Rules.Single(r => r.JeepneyType == JeepneyType.Modern).BaseFare = 99m;
        else
            draft.Source = "Unconfirmed change";

        var service = new FareMatrixService(repository);
        Assert.ThrowsAsync<FareDraftConflictException>(() => service.PublishAsync(revision, true, "Publisher"));
        await AssertSavedDraft(revision);
    }

    [Test]
    public async Task RepositoryRejectsASavedEmptyRevision()
    {
        await using var db = Context();
        var repository = new FareMatrixRepository(db);
        var draft = (await repository.GetDraftAsync())!;
        draft.Revision = Guid.Empty;
        await db.SaveChangesAsync();

        Assert.ThrowsAsync<FareDraftConflictException>(() =>
            repository.PublishAsync(draft, "Publisher", DateTime.UtcNow));
        await AssertSavedDraft(Guid.Empty);
    }

    [Test]
    public async Task ConcurrentEditBetweenReadAndPublishRollsBackTheAudit()
    {
        await using var first = Context();
        var repository = new FareMatrixRepository(first);
        var stale = (await repository.GetDraftAsync())!;
        await using var second = Context();
        var service = new FareMatrixService(new FareMatrixRepository(second));
        var winner = await service.GetEditorAsync();
        winner.ModernBaseFare = 22m;
        await service.SaveAsync(winner, "Editor");
        var revision = (await service.GetEditorAsync()).Revision!.Value;
        Assert.That(revision, Is.Not.EqualTo(stale.Revision));

        Assert.ThrowsAsync<FareDraftConflictException>(() =>
            repository.PublishAsync(stale, "Publisher", DateTime.UtcNow));
        await AssertSavedDraft(revision, 22m);
    }

    [Test]
    public async Task RestoreRejectsAnUnpublishedVersionAndAnOccupiedDraftSlot()
    {
        await using var db = Context();
        var service = new FareMatrixService(new FareMatrixRepository(db));
        var revision = (await service.GetEditorAsync()).Revision!.Value;
        var date = new DateOnly(2030, 2, 1);
        Assert.ThrowsAsync<ValidationException>(() => service.RestoreAsync(2, date, "Draft", "Editor"));
        Assert.ThrowsAsync<FareDraftConflictException>(() => service.RestoreAsync(1, date, "Prior rates", "Editor"));
        await AssertSavedDraft(revision);
    }

    private async Task AssertSavedDraft(Guid revision, decimal modernBase = 20m)
    {
        await using var reader = Context();
        var draft = (await new FareMatrixRepository(reader).GetDraftAsync())!;
        Assert.That(draft.Revision, Is.EqualTo(revision));
        Assert.That(draft.Source, Is.EqualTo("Test rates"));
        Assert.That(draft.Rules.Single(r => r.JeepneyType == JeepneyType.Modern).BaseFare, Is.EqualTo(modernBase));
        Assert.That(await reader.FarePublications.AnyAsync(), Is.False);
    }
}
