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

public sealed class TransferApprovedSnapshotTests
{
    [Test]
    public void CorrectSizeManifestFromDiskStillRequiresApprovedBytes()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(path, Enumerable.Range(1, 65).Select(i => $"synthetic-{i}"));
            var selection = RouteSelection.FromFile(path);

            void Check() => SourceGuard.Validate("Database=synthetic", selection, ImportMode.Commit);

            Assert.That(Check, Throws.TypeOf<TransferException>().With.Message.Contains("manifest"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void CommitAcceptsUnreviewedEstimatesInVisitOrderEvenWhenRowsAreReversed()
    {
        var fixture = ApprovedFixture();
        var readings = fixture["TripDistanceReadings"];
        var reversed = readings.AsEnumerable().Reverse().CopyToDataTable();
        fixture.Tables[TransferMapping.Distances] = reversed;

        void Check() => Validate(fixture);

        Assert.That(Check, Throws.Nothing);
    }

    [TestCase("FareMatrixVersions")]
    [TestCase("FareRules")]
    [TestCase("Routes")]
    [TestCase("Trips")]
    [TestCase("Stops")]
    [TestCase("StopTimes")]
    [TestCase("TripDistanceReadings")]
    public void CommitRejectsShortTable(string table)
    {
        var fixture = ApprovedFixture();
        fixture[table].Rows.RemoveAt(0);

        void Check() => SourceGuard.CheckCounts(fixture.Tables, ImportMode.Commit);

        Assert.That(Check, Throws.TypeOf<TransferException>().With.Message.EndsWith($"rows in {table}."));
    }

    [TestCase("VersionNumber")]
    [TestCase("CreatedBy")]
    [TestCase("CreatedAtUtc")]
    [TestCase("UpdatedAtUtc")]
    public void RejectsChangedVersionMetadata(string field)
    {
        var fixture = ApprovedFixture();
        fixture["FareMatrixVersions"].Rows[0][field] = field switch
        {
            "VersionNumber" => 2,
            "CreatedBy" => "synthetic",
            _ => TransferFixture.Published
        };

        void Check() => Validate(fixture);

        Assert.That(Check, Throws.TypeOf<TransferException>().With.Message.Contains("approved version 1"));
    }

    [Test]
    public void RejectsCompleteReviewWindowEvenWhenEstimateIsOtherwiseValid()
    {
        var fixture = ApprovedFixture();
        var reading = fixture["TripDistanceReadings"].Rows[0];
        reading["reviewed_by"] = "synthetic";
        reading["reviewed_at"] = TransferFixture.Start;
        reading["valid_until"] = TransferFixture.Start.AddDays(1);

        void Check() => Validate(fixture);

        Assert.That(Check, Throws.TypeOf<TransferException>().With.Message.Contains("unreviewed"));
    }

    [Test]
    public void RejectsOneUnitOfDriftAtReturnEndpoint()
    {
        var fixture = ApprovedFixture();
        var endpoint = fixture["TripDistanceReadings"].AsEnumerable()
            .Single(r => r.Field<string>("trip_id") == "MJ_TR_9279638" && r.Field<int>("stop_sequence") == 12);
        endpoint["cumulative_km"] = 11.473000001m;

        void Check() => Validate(fixture);

        Assert.That(Check, Throws.TypeOf<TransferException>().With.Message.Contains("endpoint"));
    }

    [Test]
    public void RejectsDifferentPairCoverageWithSameVisitCountAndValidKeys()
    {
        var fixture = ApprovedFixture();
        // Move the last visit to a new sequence on a shorter trip without losing a stop.
        var visit = fixture["StopTimes"].Rows[^1];
        visit["trip_id"] = fixture["Trips"].Rows[2]["trip_id"];
        visit["stop_sequence"] = 7;

        void Check() => Validate(fixture);

        Assert.That(Check, Throws.TypeOf<TransferException>().With.Message.Contains("Forward visit pairs"));
    }

    private static void Validate(TransferFixture fixture)
    {
        SourceGuard.CheckCounts(fixture.Tables, ImportMode.Commit);
        var routes = RouteSelection.Parse(fixture["Routes"].AsEnumerable().Select(r => r.Field<string>("route_id")!));
        var current = SnapshotValidation.Validate(fixture.Tables, routes, new DateOnly(2026, 12, 18));
        ApprovedSnapshot.Validate(fixture.Tables, current);
    }

    // Reuse the NUnit pilot and synthetic trip IDs. Only the in-memory shape is approved.
    private static TransferFixture ApprovedFixture()
    {
        var fixture = new TransferFixture();
        foreach (var table in new[] { "FareMatrixVersions", "FareRules", "FarePublications", "TripServiceReviews" })
            fixture[table].Clear();
        fixture["FareMatrixVersions"].Rows.Add(1, 1, new DateTime(2026, 9, 28), 1, "test", "test");
        fixture["FareRules"].Rows.Add(1, 1, 0, 14m, 2m);
        fixture["FareRules"].Rows.Add(2, 1, 1, 17m, 2.40m);

        var readings = fixture["TripDistanceReadings"];
        readings.Rows.Remove(readings.Rows[^1]); // Remove the non-pilot fixture reading.
        foreach (DataRow row in readings.Rows)
        {
            row["reviewed_by"] = row["reviewed_at"] = row["valid_until"] = DBNull.Value;
            if (row.Field<int>("stop_sequence") == 14)
                row["cumulative_km"] = 11.997m;
            if (row.Field<string>("trip_id") == "MJ_TR_9279638" && row.Field<int>("stop_sequence") == 12)
                row["cumulative_km"] = 11.473m;
        }

        // Same synthetic trip lengths as #173's offline control for 26,971 forward pairs.
        var stops = fixture["Stops"];
        var visits = fixture["StopTimes"];
        var extra = 1152 - stops.Rows.Count;
        for (int i = 0; i < extra; i++)
            stops.Rows.Add($"extra-{i}", "synthetic", 14.5, 121.0);
        int next = 0;
        foreach (var (index, trip) in fixture["Trips"].AsEnumerable().Skip(2).Index())
        {
            int length = index switch { < 21 => 6, < 57 => 33, < 62 => 52, _ => 42 };
            // Existing fixture visits have sequences 1, 3 and 4.
            visits.Rows.Add(trip["trip_id"], 2, $"extra-{next++ % extra}");
            for (int sequence = 5; sequence <= length; sequence++)
                visits.Rows.Add(trip["trip_id"], sequence, $"extra-{next++ % extra}");
        }
        return fixture;
    }
}
