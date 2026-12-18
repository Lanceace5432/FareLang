using System.Data;
using FareLang.Data;
using FareLang.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FareLang.Tests;

public sealed class SqlServerModelTests
{
    private static ApplicationDbContext Context() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=unused;Integrated Security=True",
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "farelang")).Options);

    [Fact]
    public void InitialMigrationMatchesSnapshotAndBuildsBothViewsOffline()
    {
        using var db = Context();
        var initial = db.Database.GetMigrations().First();
        var migrator = db.GetService<IMigrator>();

        var up = migrator.GenerateScript(Migration.InitialDatabase, initial);
        var down = migrator.GenerateScript(initial, Migration.InitialDatabase);

        Assert.EndsWith("_InitialSqlServer", initial);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.DoesNotContain("AdminAccounts", up);
        Assert.DoesNotContain("ReportTickets", up);
        Assert.Contains("CREATE VIEW farelang.route_stops", up);
        Assert.Contains("CREATE VIEW farelang.reviewed_route_stops", up);
        Assert.Contains("DROP VIEW farelang.reviewed_route_stops", down);
        Assert.Contains("DROP VIEW farelang.route_stops", down);
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void FareModelOmitsAdministratorRequestsAndPassengerReports()
    {
        using var db = Context();
        Assert.DoesNotContain(db.Model.GetEntityTypes(),
            entity => entity.GetTableName() is "AdminAccounts" or "ReportTickets");
    }

    [Fact]
    public void FareMappingsAllowOneDraftAndProtectPublications()
    {
        using var db = Context();
        var model = db.GetService<IDesignTimeModel>().Model;
        var version = model.FindEntityType(typeof(FareMatrixVersionEntity))!;
        var rules = model.FindEntityType(typeof(FareRuleEntity))!;
        var publication = model.FindEntityType(typeof(FarePublication))!;

        var status = version.FindProperty(nameof(FareMatrixVersionEntity.Status))!;
        var draft = Assert.Single(version.GetIndexes(), i => i.Properties.Contains(status));
        Assert.True(draft.IsUnique);
        Assert.Equal("[Status] = 0", draft.GetFilter());
        Assert.True(status.IsConcurrencyToken);
        Assert.True(version.FindProperty(nameof(FareMatrixVersionEntity.Revision))!.IsConcurrencyToken);
        Assert.Contains(rules.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name)
            .SequenceEqual(["FareMatrixVersionEntityId", "JeepneyType"]));
        Assert.Equal(DeleteBehavior.Cascade, Assert.Single(rules.GetForeignKeys()).DeleteBehavior);
        Assert.Equal(DeleteBehavior.Restrict, Assert.Single(publication.GetForeignKeys()).DeleteBehavior);
        Assert.Equal("decimal(18,2)", rules.FindProperty(nameof(FareRuleEntity.BaseFare))!.GetColumnType());
        Assert.Equal("decimal(18,2)", rules.FindProperty(nameof(FareRuleEntity.RatePerKm))!.GetColumnType());
    }

    [Fact]
    public void StopVisitsAreIdentifiedByTripAndSequenceAndKeepBothParents()
    {
        using var db = Context();
        var model = db.GetService<IDesignTimeModel>().Model;
        var visit = model.FindEntityType(typeof(StopTime))!;

        Assert.Equal(new[] { "TripId", "StopSequence" }, visit.FindPrimaryKey()!.Properties.Select(p => p.Name));
        var tripId = visit.FindProperty(nameof(StopTime.TripId))!;
        Assert.Equal(200, tripId.GetMaxLength());
        Assert.Equal("Latin1_General_100_BIN2", tripId.GetCollation());
        var parents = visit.GetForeignKeys().ToArray();
        Assert.Contains(parents, fk => fk.PrincipalEntityType.ClrType == typeof(TransitTrip));
        Assert.Contains(parents, fk => fk.PrincipalEntityType.ClrType == typeof(TransitStop));
        Assert.All(parents, fk => Assert.Equal(DeleteBehavior.NoAction, fk.DeleteBehavior));
    }

    [Fact]
    public void RawEvidenceKeepsTripRevisionsSeparateAndTheReviewedViewCanWithholdDistance()
    {
        using var db = Context();
        var model = db.GetService<IDesignTimeModel>().Model;
        var readings = model.FindEntityType(typeof(TripDistanceReading))!;
        var reviews = model.FindEntityType(typeof(TripServiceReview))!;
        var output = model.FindEntityType(typeof(RouteStop))!;

        Assert.Equal(new[] { "RouteId", "TripId", "TripFingerprint", "StopSequence" },
            readings.FindPrimaryKey()!.Properties.Select(p => p.Name));
        Assert.Equal(new[] { "RouteId", "TripId", "TripFingerprint" },
            reviews.FindPrimaryKey()!.Properties.Select(p => p.Name));
        var stored = readings.FindProperty(nameof(TripDistanceReading.CumulativeKm))!;
        Assert.Equal("decimal(18,9)", stored.GetColumnType());
        Assert.False(stored.IsNullable);
        var eligible = reviews.FindProperty(nameof(TripServiceReview.FareEligible))!;
        Assert.True(eligible.TryGetDefaultValue(out var defaultValue));
        Assert.False(Assert.IsType<bool>(defaultValue));
        Assert.Null(output.FindPrimaryKey());
        Assert.Null(output.GetTableName());
        Assert.Equal("farelang", output.GetViewSchema());
        Assert.Equal("reviewed_route_stops", output.GetViewName());
        var projected = output.FindProperty(nameof(RouteStop.CumulativeKm))!;
        Assert.Equal(stored.GetColumnType(), projected.GetColumnType());
        Assert.True(projected.IsNullable);
    }
}
