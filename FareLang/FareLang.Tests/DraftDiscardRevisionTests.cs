using FareLang.Data;
using FareLang.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

public sealed class DraftDiscardRevisionTests
{
    [Test]
    public async Task EmptyTokenCannotAuthorizeDiscardEvenWhenTheStoredRevisionIsEmpty()
    {
        // Arrange an isolated malformed draft that cannot prove ownership of a revision.
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(connection).Options;
        await using var db = new FareLangDbContext(options);
        await db.Database.EnsureCreatedAsync();
        db.FareMatrixVersions.Add(new FareMatrixVersionEntity
        {
            VersionNumber = 1, Status = FareMatrixStatus.Draft, Revision = Guid.Empty,
            EffectiveDate = new DateOnly(2030, 1, 1),
            Rules =
            [
                new() { JeepneyType = JeepneyType.Traditional, BaseFare = 15m, RatePerKm = 2m },
                new() { JeepneyType = JeepneyType.Modern, BaseFare = 19m, RatePerKm = 3m }
            ]
        });
        await db.SaveChangesAsync();
        var service = new FareMatrixService(new FareMatrixRepository(db));

        // Act
        Task Discard() => service.DiscardAsync(Guid.Empty);

        // Assert
        Assert.ThrowsAsync<FareDraftConflictException>(Discard);
        await using var check = new FareLangDbContext(options);
        var draft = await new FareMatrixRepository(check).GetDraftAsync();
        Assert.That(draft?.Revision, Is.EqualTo(Guid.Empty));
        Assert.That(draft!.Rules, Has.Count.EqualTo(2));
    }
}
