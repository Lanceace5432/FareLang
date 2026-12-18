using System.Data;
using FareLang.Transfer;
using Map = FareLang.Transfer.TransferMapping;

internal static class ValidationChecks
{
    public static void Run()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddDays(2);
        var today = new DateOnly(2026, 1, 1);
        var passed = 0; var failed = 0;
        void Case(string label, Action act, bool reject = false)
        {
            try { act(); if (reject) { Console.WriteLine("FAIL accepted " + label); failed++; } else passed++; }
            catch (TransferException e) when (reject) { if (e.Message.Contains("secret-test-value")) throw new Exception("leak"); passed++; }
            catch (Exception e) { Console.WriteLine($"FAIL {label} {e}"); failed++; }
        }
        DataTable Table(string name, params string[] names)
        {
            var t = new DataTable(name);
            foreach (var c in names) t.Columns.Add(c, typeof(object));
            return t;
        }
        var data = Map.Tables.ToDictionary(m => m, m => Table(m.Target, m.Columns));
        var t = data.ToDictionary(p => p.Key.Target, p => p.Value);
        var selected = RouteSelection.Parse(["R"]);
        string fp = new string('a', 64);
        t["Routes"].Rows.Add("R", "route", DBNull.Value);
        t["Trips"].Rows.Add("T", "R");
        t["Stops"].Rows.Add("x", "X", 14.5, 121.0);
        t["Stops"].Rows.Add("X", "Upper", 14.51, 121.1);
        t["StopTimes"].Rows.Add("T", 1, "x");
        t["StopTimes"].Rows.Add("T", 3, "X");
        t["StopTimes"].Rows.Add("T", 4, "x");
        t["FareMatrixVersions"].Rows.Add(1, 1, start.Date, 1, "public", "note", null, null, null, null);
        t["FareRules"].Rows.Add(10, 1, 0, 14m, 2m);
        t["FareRules"].Rows.Add(11, 1, 1, 17m, 2.40m);
        t["TripDistanceReadings"].Rows.Add("R", "T", fp, 1, "x", 0m, "Estimated", "s", "m", null, null, null, null);
        t["TripDistanceReadings"].Rows.Add("R", "T", fp, 3, "X", 2.345678901m, "Verified", "s", "m", "s2", "test", start, end);
        t["TripServiceReviews"].Rows.Add("R", "T", fp, "operator", "Electric", true, true, "s", "test", start, end);
        void Validate() => SnapshotValidation.Validate(data, selected, today);
        Case("gap, repeats, ordinal IDs, audit gap, nullable", Validate);
        t["FarePublications"].Rows.Add(1, "test", start);
        Case("valid audit", Validate);
        foreach (var (name, table) in t)
        {
            var extra = table.Rows.Add(table.Rows[0].ItemArray);
            Case("duplicate " + name, Validate, true);
            table.Rows.Remove(extra);
        }
        void Edit(string tab, string col, object val, int i = 0, bool reject = true)
        {
            var row = t[tab].Rows[i]; var before = row[col]; row[col] = val;
            Case($"{tab}.{col} {val}", Validate, reject);
            row[col] = before;
        }
        var d = "TripDistanceReadings"; var s = "TripServiceReviews";
        Edit("FareRules", "FareMatrixVersionEntityId", 99);
        Edit("FarePublications", "VersionId", 99);
        Edit("Trips", "route_id", "unknown");
        Edit("StopTimes", "trip_id", "orphan");
        Edit("StopTimes", "stop_id", "orphan");
        Edit("StopTimes", "stop_sequence", 0);
        Edit("StopTimes", "stop_sequence", 1, 1);
        Edit("Stops", "stop_lat", double.NaN);
        Edit("Stops", "stop_lon", double.PositiveInfinity);
        Edit("Stops", "stop_lat", 90.1);
        Edit("Stops", "stop_lon", -181d);
        Edit("Stops", "stop_id", "x ");
        Edit("Stops", "stop_name", DBNull.Value);
        Edit("FareRules", "BaseFare", 0m);
        Edit("FareRules", "RatePerKm", 2.405m);
        Edit("FareRules", "BaseFare", 10000000000000000m);
        Edit("FareRules", "BaseFare", 9999999999999999.99m, 0, false);
        Edit("FareRules", "JeepneyType", 1);
        Edit("FareRules", "JeepneyType", 42);
        Edit("FareMatrixVersions", "Status", 7);
        Edit("FareMatrixVersions", "Revision", Guid.NewGuid());
        Edit("FareMatrixVersions", "EffectiveDate", start.AddHours(1));
        Edit("FarePublications", "PublishedAtUtc", start.AddTicks(1));
        Edit("FarePublications", "PublishedAtUtc", start.ToLocalTime());
        Edit("FarePublications", "PublishedAtUtc", DateTime.SpecifyKind(start, DateTimeKind.Unspecified));
        Edit("FarePublications", "PublishedAtUtc", start.AddTicks(10), 0, false);
        Edit(d, "route_id", "other");
        Edit(s, "route_id", "other");
        Edit(d, "cumulative_km", 1000000000m, 1);
        Edit(d, "cumulative_km", 1.0000000001m, 1);
        Edit(d, "cumulative_km", 999999999.999999999m, 1, false);
        Edit(d, "cumulative_km", 0m, 1);
        Edit(d, "cumulative_km", 0.2m);
        Edit(d, "stop_sequence", -1);
        Edit(d, "confidence", "verified");
        Edit(d, "confidence", "Verified");
        Edit(d, "source", " ");
        Edit(d, "method", "\t");
        Edit(d, "independent_source", " s ", 1);
        Edit(d, "reviewed_at", start);
        Edit(d, "valid_until", start, 1);
        Edit(d, "reviewed_by", " ", 1);
        Edit(d, "trip_fingerprint", fp.ToUpperInvariant());
        Edit(s, "trip_fingerprint", "short");
        Edit(s, "vehicle_class", "Electric ");
        Edit(s, "service_active", false);
        Edit(s, "reviewed_at", end);
        Edit(s, "reviewed_by", DBNull.Value);
        Edit(s, "valid_until", end.AddYears(-2));
        Edit(s, "trip_id", "historical-trip", 0, false);
        Edit(s, "fare_eligible", false, 0, false);
        var rr = t["FareRules"].Rows[1].ItemArray; t["FareRules"].Rows.RemoveAt(1); Case("missing rule", Validate, true); t["FareRules"].Rows.Add(rr);
        Case("missing manifest", () => RouteSelection.FromFile(null), true);
        foreach (var ids in new string[][] { [], [""], ["foo", "foo"], [" R"], ["R "], ["R\tS"], [new string('x', 201)], ["\uFEFFx"] })
            Case("manifest", () => RouteSelection.Parse(ids), true);
        Case("ordinal", () => RouteSelection.Parse(["R", "r"]).RequireExactMatch(["r", "R"]));
        Case("unmatched", () => selected.RequireExactMatch(["r"]), true);
        Case("duplicate returned", () => selected.RequireExactMatch(["R", "R"]), true);
        foreach (var bad in new[] { "NaN", "Infinity", "-Infinity", "0.0000000000000000000000000000000000001", "10000000000000000.00" })
            Case("numeric", () => SourceValues.ParseNumeric(bad, 2), true);
        Case("zeros", () => { if (SourceValues.ParseNumeric("9999999999999999.990000000000000000000", 2) != 9999999999999999.99m) throw new Exception(); });
        var draft = t["FareMatrixVersions"].Rows.Add(2, 2, start.Date, 0, "draft", "note", null, null, null, Guid.NewGuid());
        t["FareRules"].Rows.Add(12, 2, 0, 14m, 2m);
        t["FareRules"].Rows.Add(13, 2, 1, 17m, 2.4m);
        Case("valid draft", Validate);
        Edit("FareMatrixVersions", "Revision", DBNull.Value, 1);
        Edit("FareMatrixVersions", "Revision", Guid.Empty, 1);
        Edit("FareMatrixVersions", "VersionNumber", 1, 1);
        Edit("FarePublications", "VersionId", 2);
        var dup = t["FareMatrixVersions"].Rows.Add(3, 3, start.Date, 0, "draft", "note", null, null, null, Guid.NewGuid());
        t["FareRules"].Rows.Add(14, 3, 0, 14m, 2m);
        t["FareRules"].Rows.Add(15, 3, 1, 17m, 2.4m);
        Case("two drafts", Validate, true);
        t["FareRules"].Rows.RemoveAt(5); t["FareRules"].Rows.RemoveAt(4);
        t["FareMatrixVersions"].Rows.Remove(dup);
        var mf = Path.GetTempFileName();
        Case("manifest absent", () => RouteSelection.FromFile(mf + ".absent"), true);
        try
        {
            File.WriteAllBytes(mf, [0xc3, 0x28]);
            Case("invalid encoding", () => RouteSelection.FromFile(mf), true);
            foreach (var size in new[] { 0, 64, 65, 66 })
            {
                File.WriteAllLines(mf, Enumerable.Range(0, size).Select(i => "OFFLINE-TEST-" + i));
                Case("offline fixture file " + size, () => RouteSelection.FromFile(mf), size != 65);
            }
        }
        finally { File.Delete(mf); }
        Case("length 200", () => RouteSelection.Parse([new string('a', 200)]));
        Case("bad surrogate", () => RouteSelection.Parse(["\udc00"]), true);
        Case("extra route", () => selected.RequireExactMatch(["R", "X"]), true);
        Case("blank line", () => RouteSelection.Parse(["R", " "]), true);
        Case("unmatched evidence", () => { var prev = t[s].Rows[0]["trip_id"]; t[s].Rows[0]["trip_id"] = "old"; Validate(); t[s].Rows[0]["trip_id"] = prev; });
        Case("timestamp UTC flag", () => SourceValues.RequireUtc(DateTime.SpecifyKind(start, DateTimeKind.Unspecified)), true);
        Case("exact tiny distance", () => SourceValues.ParseNumeric("0.000000001", 9));
        Case("lossy tiny distance", () => SourceValues.ParseNumeric("0.0000000001", 9), true);
        Case("distance upper bound", () => SourceValues.ParseNumeric("1000000000", 9), true);
        Console.WriteLine($"Physical and selection checks: {passed} passed, {failed} failed");
        var count = passed;
        var fields = "route_id trip_id vehicle stop_sequence stop_id stop_name latitude longitude cumulative_km confidence".Split(' ');
        var b = Table("base", fields);
        var output = Table("reviewed", [.. fields, "fare_eligible", "observed_at"]);
        var pilot = new PilotComparison(b, output);
        foreach (var name in new[] { "Routes", "Trips", "Stops", "StopTimes", d, s }) t[name].Clear();
        var pins = new[] { ("MJ_OSM_9279677", "MJ_TR_9279677", "0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3", 14), ("MJ_OSM_9279638", "MJ_TR_9279638", "9f909c401d614a9de4a510da63607db38569d707c1670d80f4049c9d009a13f8", 12) };
        selected = RouteSelection.Parse(pins.Select(p => p.Item1));
        var map = System.Text.Json.JsonDocument.Parse(File.ReadAllText("FareLang/FareLang/Data/PilotMap.json")).RootElement.GetProperty("trips");
        var used = new HashSet<string>();
        foreach (var (route, trip, hash, length) in pins)
        {
            var points = map.EnumerateArray().Single(x => x.GetProperty("tripId").GetString() == trip).GetProperty("stops");
            t["Routes"].Rows.Add(route, "mock", null);
            t["Trips"].Rows.Add(trip, route);
            t[s].Rows.Add(route, trip, hash, "test", "Electric", true, true, "s", "test", start, end.AddDays(1));
            for (int i = 1; i <= length; i++)
            {
                var point = points[i - 1];
                var stop = point.GetProperty("id").GetString()!;
                var name = point.GetProperty("name").GetString()!;
                var lat = point.GetProperty("lat").GetDouble();
                var lon = point.GetProperty("lng").GetDouble();
                if (used.Add(stop)) t["Stops"].Rows.Add(stop, name, lat, lon);
                t["StopTimes"].Rows.Add(trip, i, stop);
                t[d].Rows.Add(route, trip, hash, i, stop, (decimal)i - 1, "Estimated", "s", "m", null, "test", start, end);
                b.Rows.Add(route, trip, "Modern", i, stop, name, lat, lon, null, "Not verified");
                output.Rows.Add(route, trip, "Modern", i, stop, name, lat, lon, (decimal)i - 1, "Estimated", true, start);
            }
        }
        Case("full pinned shape", () => pilot.Validate(SnapshotValidation.Validate(data, selected, today), data));
        ApprovedSnapshotChecks.Run(data);
        Edit(d, "stop_id", "wrong");
        void Verify() => pilot.CheckOutput(output, data);
        foreach (DataRow r in output.Rows) r["observed_at"] = end;
        Case("stale distance", Verify, true);
        foreach (DataRow r in output.Rows) { r["cumulative_km"] = DBNull.Value; r["confidence"] = "Not verified"; }
        Case("distance expired, service current", Verify);
        foreach (DataRow r in output.Rows) r["observed_at"] = end.AddDays(1);
        Case("stale eligibility", Verify, true);
        foreach (DataRow r in output.Rows) r["fare_eligible"] = false;
        Case("service expired", Verify);
        foreach (DataRow r in output.Rows) r["observed_at"] = start.AddSeconds(-1);
        Case("future evidence", Verify);
        output.Rows[0]["confidence"] = "Verified"; Case("false confidence", Verify, true); output.Rows[0]["confidence"] = "Not verified";
        output.Rows[0]["stop_id"] = "wrong"; Case("metadata", Verify, true); output.Rows[0]["stop_id"] = b.Rows[0]["stop_id"];
        foreach (DataRow r in output.Rows) { r["observed_at"] = start; r["fare_eligible"] = true; }
        t[d].Rows[2]["cumulative_km"] = 1m;
        t[d].Rows[15]["trip_fingerprint"] = fp;
        Case("nonincreasing and historical series withheld", Verify);
        output.Rows[0]["observed_at"] = end; Case("mixed observation", Verify, true);
        Console.WriteLine($"Pilot checks: {passed - count} passed. Total: {passed} passed, {failed} failed");

        if (passed != 113 || failed != 0) throw new Exception("ValidationChecks count mismatch");
    }
}
