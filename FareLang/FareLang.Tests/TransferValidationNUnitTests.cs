using System.Data;
using System.Globalization;
using FareLang.Services;
using FareLang.Transfer;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

public sealed class TransferValidationNUnitTests
{
    [Test]
    public async Task SourceReaderPreservesIdsDatesDecimalsAndMissingDistance()
    {
        // Arrange a reader with the same projected field types as the PostgreSQL query.
        using var source = new DataTable();
        source.Columns.Add("Id", typeof(int));
        source.Columns.Add("EffectiveDate", typeof(DateTime)).DateTimeMode = DataSetDateTime.Unspecified;
        source.Columns.Add("PublishedAtUtc", typeof(DateTime)).DateTimeMode = DataSetDateTime.Utc;
        source.Columns.Add("BaseFare", typeof(string));
        source.Columns.Add("cumulative_km", typeof(string));
        var date = new DateTime(2024, 2, 29);
        source.Rows.Add(205, date, TransferFixture.Published, "13.1300", null);
        source.Rows.Add(309, date, TransferFixture.Published, "9999999999999999.99000000000000000000", "0.000000001");
        using var reader = source.CreateDataReader();

        // Act
        var rows = await SourceValues.ReadAsync("projection", reader);

        // Assert
        Assert.That(rows.AsEnumerable().Select(r => r.Field<int>("Id")), Is.EqualTo(new[] { 205, 309 }));
        Assert.That(rows.Rows[0]["EffectiveDate"], Is.EqualTo(date));
        Assert.That(rows.Rows[0].Field<DateTime>("EffectiveDate").Kind, Is.EqualTo(DateTimeKind.Unspecified));
        Assert.That(rows.Rows[0]["PublishedAtUtc"], Is.EqualTo(TransferFixture.Published));
        Assert.That(rows.Rows[0].Field<DateTime>("PublishedAtUtc").Kind, Is.EqualTo(DateTimeKind.Utc));
        Assert.That(rows.Rows[0]["BaseFare"], Is.EqualTo(13.13m));
        Assert.That(rows.Rows[0].IsNull("cumulative_km"), Is.True);
        Assert.That(rows.Rows[1]["BaseFare"], Is.EqualTo(9999999999999999.99m));
        Assert.That(rows.Rows[1]["cumulative_km"], Is.EqualTo(0.000000001m));
    }

    [TestCase("NaN", 2)]
    [TestCase("Infinity", 9)]
    [TestCase("-Infinity", 2)]
    [TestCase("2.405", 2)]
    [TestCase("0.0000000000000000000000000000000000001", 2)]
    [TestCase("10000000000000000.00", 2)]
    [TestCase("-10000000000000000", 2)]
    [TestCase("0.0000000001", 9)]
    [TestCase("1000000000", 9)]
    [TestCase("-1000000000", 9)]
    public void RejectsNonFiniteLossyOrOverflowingNumerics(string text, int scale)
    {
        // Arrange / Act
        void ConvertValue() => SourceValues.ParseNumeric(text, scale);

        // Assert
        Assert.Throws<TransferException>(ConvertValue);
    }

    [Test]
    public void AcceptsLegacyAuditGapWithTwoPublishedVersionsAndOneDraft()
    {
        // Arrange
        var fixture = new TransferFixture();

        // Act
        var current = fixture.Validate();
        fixture.Pilot.Validate(current, fixture.Tables);

        // Assert
        Assert.That(current.VersionNumber, Is.EqualTo(2));
        Assert.That(current.EffectiveDate, Is.EqualTo(new DateOnly(2021, 1, 1)));
        Assert.That(current.Rules[JeepneyType.Modern], Is.EqualTo(new FareRule(14.13m, 2.27m)));
        Assert.That(fixture.Pilot.Reviewed.AsEnumerable().Count(r => r.IsNull("cumulative_km")), Is.EqualTo(12));
    }

    private static IEnumerable<string> Targets => TransferMapping.Tables.Select(m => m.Target);

    [TestCaseSource(nameof(Targets))]
    public void DuplicatePrimaryKeyIsRejected(string name)
    {
        // Arrange
        var fixture = new TransferFixture();
        var rows = fixture[name].Rows;
        rows.Add(rows[0].ItemArray);

        // Act
        void Validate() => fixture.Validate();

        // Assert
        Assert.That(Validate, Throws.TypeOf<TransferException>().With.Message.EqualTo($"Duplicate key in {name}."));
    }

    [TestCase("Trips", "route_id", "missing", "missing route")]
    [TestCase("StopTimes", "trip_id", "missing", "missing trip")]
    [TestCase("StopTimes", "stop_id", "missing", "missing trip or stop")]
    [TestCase("StopTimes", "stop_sequence", 0, "Invalid visit sequence")]
    [TestCase("Stops", "stop_lat", double.NaN, "coordinates")]
    [TestCase("Stops", "stop_lon", double.PositiveInfinity, "coordinates")]
    [TestCase("Stops", "stop_lat", 90.1, "coordinates")]
    [TestCase("Stops", "stop_id", "padded ", "identifier")]
    [TestCase("Stops", "stop_name", null, "Missing required")]
    [TestCase("FareRules", "FareMatrixVersionEntityId", 99, "version reference")]
    [TestCase("FareRules", "JeepneyType", 1, "Duplicate vehicle")]
    [TestCase("FareRules", "JeepneyType", 42, "vehicle type")]
    [TestCase("FarePublications", "VersionId", 99, "missing or unpublished")]
    [TestCase("FarePublications", "VersionId", 309, "missing or unpublished")]
    [TestCase("TripDistanceReadings", "route_id", "missing", "outside its route")]
    [TestCase("TripDistanceReadings", "stop_id", "wrong", "ordered visit")]
    [TestCase("TripDistanceReadings", "confidence", "Verified", "independent evidence")]
    [TestCase("TripServiceReviews", "trip_fingerprint", "short", "fingerprint")]
    [TestCase("TripServiceReviews", "service_active", false, "Ineligible")]
    public void RejectsMalformedFieldsAndBrokenRelationships(string table, string column, object? value, string reason)
    {
        // Arrange
        var fixture = new TransferFixture();
        fixture[table].Rows[0][column] = value ?? DBNull.Value;

        // Act
        void Validate() => fixture.Validate();

        // Assert
        Assert.That(Validate, Throws.TypeOf<TransferException>().With.Message.Contains(reason));
    }

    [TestCase("FareRules", "BaseFare", "10000000000000000")]
    [TestCase("FareRules", "RatePerKm", "2.405")]
    [TestCase("TripDistanceReadings", "cumulative_km", "1000000000")]
    [TestCase("TripDistanceReadings", "cumulative_km", "1.0000000001")]
    public void RejectsOutOfRangeSnapshotDecimals(string table, string column, string amount)
    {
        // Arrange
        var fixture = new TransferFixture();
        fixture[table].Rows[1][column] = decimal.Parse(amount, CultureInfo.InvariantCulture);

        // Act
        void Validate() => fixture.Validate();

        // Assert
        Assert.That(Validate, Throws.TypeOf<TransferException>().With.Message.Contains("does not fit decimal"));
    }

    [TestCase(DateTimeKind.Unspecified, 0)]
    [TestCase(DateTimeKind.Local, 0)]
    [TestCase(DateTimeKind.Utc, 1)]
    public void PublicationMustBeUtcAndMicrosecondExact(DateTimeKind kind, int extraTicks)
    {
        // Arrange
        var fixture = new TransferFixture();
        fixture["FarePublications"].Rows[0]["PublishedAtUtc"] = DateTime.SpecifyKind(TransferFixture.Published, kind).AddTicks(extraTicks);

        // Act
        void Validate() => fixture.Validate();

        // Assert
        Assert.That(Validate, Throws.TypeOf<TransferException>().With.Message.Contains("datetime2(6)"));
    }
}
