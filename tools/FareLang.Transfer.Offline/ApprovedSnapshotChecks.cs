using System.Data;
using FareLang.Transfer;

internal static class ApprovedSnapshotChecks
{
    public static void Run(Dictionary<TransferMapping, DataTable> pilotFixture)
    {
        var tables = pilotFixture.ToDictionary(pair => pair.Key, pair => pair.Value.Copy());
        var data = tables.ToDictionary(pair => pair.Key.Target, pair => pair.Value);
        var versions = data["FareMatrixVersions"];
        var rules = data["FareRules"];
        versions.Clear();
        rules.Clear();
        data["FarePublications"].Clear();
        data["TripServiceReviews"].Clear();
        versions.Rows.Add(1, 1, new DateTime(2026, 9, 28), 1, "test", "test", null, null, null, null);
        rules.Rows.Add(1, 1, 0, 14m, 2m);
        rules.Rows.Add(2, 1, 1, 17m, 2.40m);
        var readings = data["TripDistanceReadings"];
        foreach (DataRow row in readings.Rows)
        {
            row["reviewed_by"] = row["reviewed_at"] = row["valid_until"] = DBNull.Value;
            var sequence = row.Field<int>("stop_sequence");
            row["cumulative_km"] = sequence switch
            {
                14 => 11.997m,
                12 when row.Field<string>("trip_id") == "MJ_TR_9279638" => 11.473m,
                _ => (sequence - 1) * 0.5m
            };
        }

        // Synthetic trips reproduce the aggregate visit and pair counts without a private extract.
        int[] validLengths = [6, 6, 33, 33, .. Enumerable.Repeat(6, 19), .. Enumerable.Repeat(33, 34),
            .. Enumerable.Repeat(52, 5), 42];
        int addedStops = 1152 - data["Stops"].Rows.Count;
        for (int i = 0; i < addedStops; i++)
            data["Stops"].Rows.Add($"stop{i}", "test", 14.5, 121.0);
        for (int index = 0; index < validLengths.Length; index++)
        {
            data["Routes"].Rows.Add($"route{index}", "test", null);
            data["Trips"].Rows.Add($"trip{index}", $"route{index}");
        }

        void SetVisits(int[] lengths)
        {
            var visits = data["StopTimes"];
            visits.Clear();
            visits.Merge(pilotFixture[TransferMapping.Visits]);
            int visit = 0;
            foreach (var (index, length) in lengths.Index())
                for (int sequence = 1; sequence <= length; sequence++)
                    visits.Rows.Add($"trip{index}", sequence, $"stop{visit++ % addedStops}");
        }

        SetVisits(validLengths);
        var selection = RouteSelection.Parse(data["Routes"].AsEnumerable().Select(row => row.Field<string>("route_id")!));
        void Validate()
        {
            SourceGuard.CheckCounts(tables, ImportMode.Commit);
            var current = SnapshotValidation.Validate(tables, selection, new DateOnly(2026, 12, 18));
            ApprovedSnapshot.Validate(tables, current);
        }

        var passed = 0;
        void Reject(string scenario, Action check, string? expectedMessage = null)
        {
            try { check(); }
            catch (TransferException ex) when (expectedMessage is null || ex.Message == expectedMessage)
            {
                passed++;
                return;
            }
            throw new Exception($"Approved snapshot unexpectedly accepted {scenario}.");
        }

        Validate();
        passed++;
        Reject("an unapproved 65-route list", () => SourceGuard.Validate("Database=other", selection, ImportMode.Commit));
        foreach (var table in tables.Values)
        {
            var row = table.NewRow();
            table.Rows.Add(row);
            Reject(table.TableName, () => SourceGuard.CheckCounts(tables, ImportMode.Commit));
            table.Rows.Remove(row);
        }
        void Change(DataRow row, string field, object value)
        {
            var original = row[field];
            row[field] = value;
            Reject(field, Validate);
            row[field] = original;
        }

        Change(versions.Rows[0], "EffectiveDate", new DateTime(2026, 9, 27));
        Change(rules.Rows[0], "RatePerKm", 2.01m);
        Change(rules.Rows[1], "BaseFare", 17.01m);
        Change(readings.Rows[0], "independent_source", "test");
        Change(readings.Rows[0], "trip_fingerprint", new string('a', 64));
        Change(readings.Rows[2], "cumulative_km", 0.5m);
        Change(readings.Rows[13], "cumulative_km", 12m);
        Change(data["StopTimes"].Rows[^1], "trip_id", "trip0");

        // Like [6, 6, 33, 33], each replacement has 78 visits and 1,086 pairs.
        SetVisits([2, 11, 30, 35, .. validLengths[4..]]);
        Validate();
        passed++;
        SetVisits([1, 13, 28, 36, .. validLengths[4..]]);
        Reject("a one-visit trip with unchanged totals", Validate,
            "Each approved trip must have at least two visits.");
        Console.WriteLine($"Approved snapshot checks passed: {passed}");
    }
}
