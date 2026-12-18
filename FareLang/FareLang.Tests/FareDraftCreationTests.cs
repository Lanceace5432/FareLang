using System.ComponentModel.DataAnnotations;
using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

public sealed class FareDraftCreationTests
{
    [Test]
    public void FareAmountHonorsTheSqlColumnBoundary()
    {
        var amount = new FareAmountAttribute();
        const decimal largest = 9_999_999_999_999_999.99m;

        Assert.That(amount.IsValid(largest), Is.True);
        Assert.That(amount.IsValid(largest + 0.01m), Is.False);
    }

    [TestCase(nameof(FareMatrixDraftModel.TraditionalBaseFare))]
    [TestCase(nameof(FareMatrixDraftModel.TraditionalRatePerKm))]
    [TestCase(nameof(FareMatrixDraftModel.ModernBaseFare))]
    [TestCase(nameof(FareMatrixDraftModel.ModernRatePerKm))]
    public async Task OversizedAmountRejectsPreviewAndCreationWithoutWritingRules(string field)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(connection).Options;
        await using var db = new FareLangDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var service = new FareMatrixService(new FareMatrixRepository(db));
        var proposal = Proposal();
        typeof(FareMatrixDraftModel).GetProperty(field)!.SetValue(proposal, 10_000_000_000_000_000m);

        var preview = Assert.ThrowsAsync<ValidationException>(() => service.PreviewAsync(proposal));
        var save = Assert.ThrowsAsync<ValidationException>(() => service.SaveAsync(proposal, "test"));

        Assert.That(preview!.ValidationResult.MemberNames, Does.Contain(field));
        Assert.That(save!.ValidationResult.MemberNames, Does.Contain(field));
        Assert.That(proposal.Preview, Is.Empty);
        await using var reader = new FareLangDbContext(options);
        Assert.That(await reader.FareMatrixVersions.AnyAsync(), Is.False);
        Assert.That(await reader.FareRules.AnyAsync(), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MissingOrEmptyRevisionCannotAuthorizeOverwritingAnOpenDraft(bool emptyGuid)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(connection).Options;
        await using var db = new FareLangDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var service = new FareMatrixService(new FareMatrixRepository(db));
        await service.SaveAsync(Proposal(), "original");
        var existing = await db.FareMatrixVersions.SingleAsync();
        existing.Revision = emptyGuid ? Guid.Empty : null;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var second = Proposal();
        second.Revision = existing.Revision;
        second.ModernBaseFare = 22m;
        Assert.ThrowsAsync<FareDraftConflictException>(() => service.SaveAsync(second, "second"));

        await using var reader = new FareLangDbContext(options);
        var stored = await reader.FareMatrixVersions.Include(v => v.Rules).SingleAsync();
        Assert.That(stored.Revision, Is.EqualTo(existing.Revision));
        Assert.That(stored.Rules, Has.Count.EqualTo(2));
        Assert.That(stored.Rules.Single(r => r.JeepneyType == JeepneyType.Modern).BaseFare, Is.EqualTo(17m));
    }

    private static FareMatrixDraftModel Proposal() => new()
    {
        EffectiveDate = new DateOnly(2030, 3, 1),
        Source = "Test guide", ChangeNote = "Test proposal",
        TraditionalBaseFare = 14m, TraditionalRatePerKm = 2m,
        ModernBaseFare = 17m, ModernRatePerKm = 2.40m
    };
}
