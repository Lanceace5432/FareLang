using FareLang.Data;
using FareLang.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

public sealed class SqlServerMappingNUnitTests
{
    [Test]
    public void BusinessTablesKeepTheirPrimaryKeyColumnsInOrder()
    {
        // Arrange
        var model = SqlServerModel();

        // Act
        var keys = model.Tables.Where(table => table.Schema == "farelang")
            .Select(table => (table.Name, ColumnNames(table.PrimaryKey!.Columns)));

        // Assert
        Assert.That(keys, Is.EquivalentTo(new[]
        {
            ("FareMatrixVersions", "Id"),
            ("FareRules", "Id"),
            ("FarePublications", "VersionId"),
            ("Routes", "route_id"),
            ("Trips", "trip_id"),
            ("Stops", "stop_id"),
            ("StopTimes", "trip_id, stop_sequence"),
            ("TripDistanceReadings", "route_id, trip_id, trip_fingerprint, stop_sequence"),
            ("TripServiceReviews", "route_id, trip_id, trip_fingerprint")
        }));
    }

    [Test]
    public void ForeignKeysReferenceTheExpectedParentsAndOnlyFareRulesCascade()
    {
        // Arrange
        var model = SqlServerModel();

        // Act
        var relationships = model.Tables.SelectMany(table => table.ForeignKeyConstraints)
            .Select(key => (key.Table.Name, ColumnNames(key.Columns),
                key.PrincipalTable.Name, ColumnNames(key.PrincipalColumns), key.OnDeleteAction));

        // Assert
        Assert.That(relationships, Is.EquivalentTo(new[]
        {
            ("FareRules", "FareMatrixVersionEntityId", "FareMatrixVersions", "Id", ReferentialAction.Cascade),
            ("FarePublications", "VersionId", "FareMatrixVersions", "Id", ReferentialAction.Restrict),
            ("Trips", "route_id", "Routes", "route_id", ReferentialAction.NoAction),
            ("StopTimes", "trip_id", "Trips", "trip_id", ReferentialAction.NoAction),
            ("StopTimes", "stop_id", "Stops", "stop_id", ReferentialAction.NoAction)
        }));
    }

    [TestCase("BaseFare")]
    [TestCase("RatePerKm")]
    public void FareAmountsPreserveCentavos(string columnName)
    {
        // Arrange
        var rules = SqlServerModel().FindTable("FareRules", "farelang")!;

        // Act
        var column = rules.FindColumn(columnName)!;

        // Assert
        Assert.That(column.Precision, Is.EqualTo(18));
        Assert.That(column.Scale, Is.EqualTo(2));
    }

    [Test]
    public void UniqueIndexesProtectVersionNumbersOneOpenDraftAndOneRulePerVehiclePerVersion()
    {
        // Arrange
        var model = SqlServerModel();
        var draftFilter = $"[Status] = {(int)FareMatrixStatus.Draft}";

        // Act
        var indexes = model.Tables.SelectMany(table => table.Indexes)
            .Where(index => index.IsUnique)
            .Select(index => (index.Table.Name, ColumnNames(index.Columns), index.Filter));

        // Assert
        Assert.That(indexes, Is.EquivalentTo(new (string Table, string Columns, string? Filter)[]
        {
            ("FareMatrixVersions", "VersionNumber", null),
            ("FareMatrixVersions", "Status", draftFilter),
            ("FareRules", "FareMatrixVersionEntityId, JeepneyType", null)
        }));
    }

    private static IRelationalModel SqlServerModel()
    {
        // Resolve SQL Server metadata without opening a connection or loading app settings.
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=unused;Integrated Security=True").Options;
        using var db = new ApplicationDbContext(options);
        return db.GetService<IDesignTimeModel>().Model.GetRelationalModel();
    }

    private static string ColumnNames(IEnumerable<IColumn> columns) =>
        string.Join(", ", columns.Select(column => column.Name));
}
