using FareLang.Data;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Tests;

public sealed class PostgresModelTests
{
    [Fact]
    public void PostgresModelMatchesSnapshotAndOmitsPassengerReports()
    {
        var options = new DbContextOptionsBuilder<FareLangDbContext>()
            .UseNpgsql("Host=localhost;Database=unused").Options;
        using var db = new FareLangDbContext(options);

        Assert.False(db.Database.HasPendingModelChanges());
        Assert.DoesNotContain(db.Model.GetEntityTypes(), entity => entity.GetTableName() == "ReportTickets");
    }
}
