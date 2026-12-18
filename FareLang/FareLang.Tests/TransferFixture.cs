using System.Data;
using System.Text.Json;
using FareLang.Services;
using FareLang.Transfer;
using Map = FareLang.Transfer.TransferMapping;

namespace FareLang.Tests;

// Synthetic rows following #99's prepare-source.sql, with the same selected cardinalities.
internal sealed class TransferFixture
{
    public static readonly DateTime Start = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime Published = new DateTime(2020, 12, 31, 12, 34, 56, DateTimeKind.Utc).AddTicks(1234560);
    public readonly Dictionary<Map, DataTable> Tables = Map.Tables.ToDictionary(m => m, m => Table(m.Target, m.Columns));
    public DataTable this[string name] => Tables.Single(p => p.Key.Target == name).Value;
    public PilotComparison Pilot { get; }
    public TargetImport Writer => new(Tables, Pilot);
    private readonly RouteSelection selection;

    private static DataTable Table(string name, params string[] fields)
    {
        var table = new DataTable(name);
        foreach (var field in fields)
            table.Columns.Add(field, typeof(object));
        return table;
    }

    public FareMatrixVersion Validate() => SnapshotValidation.Validate(Tables, selection, new DateOnly(2026, 1, 1));

    public TransferFixture()
    {
        foreach (var (id, number, year) in new[] { (101, 1, 2020), (205, 2, 2021), (309, 3, 2035) })
        {
            bool draft = number == 3;
            this["FareMatrixVersions"].Rows.Add(id, number, new DateTime(year, 1, 1), draft ? 0 : 1,
                "FL99_TEST_ONLY", "fixture", null, null, null, draft ? Guid.Parse("99000000-0000-4000-8000-000000000001") : null);
            for (int kind = 0; kind < 2; kind++)
                this["FareRules"].Rows.Add(id * 10 + kind, id, kind, 11.13m + kind + number, 1.27m + kind);
        }
        this["FarePublications"].Rows.Add(205, "fixture", Published);

        var fields = "route_id trip_id vehicle stop_sequence stop_id stop_name latitude longitude cumulative_km confidence".Split(' ');
        Pilot = new(Table("base", fields), Table("reviewed", [.. fields, "fare_eligible", "observed_at"]));
        using var stream = typeof(FareRule).Assembly.GetManifestResourceStream("FareLang.PilotMap.json")!;
        using var map = JsonDocument.Parse(stream);
        var seen = new HashSet<string>();
        foreach (var direction in map.RootElement.GetProperty("trips").EnumerateArray())
        {
            var route = direction.GetProperty("routeId").GetString()!;
            var trip = direction.GetProperty("tripId").GetString()!;
            bool active = trip == "MJ_TR_9279677";
            var hash = active ? "0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3"
                              : "9f909c401d614a9de4a510da63607db38569d707c1670d80f4049c9d009a13f8";
            this["Routes"].Rows.Add(route, "Fixture pilot", null);
            this["Trips"].Rows.Add(trip, route);
            this["TripServiceReviews"].Rows.Add(route, trip, hash, "fixture", "Electric", true, true,
                "fixture", "reviewer", Start, Start.AddYears(active ? 99 : 1));
            int sequence = 0;
            foreach (var point in direction.GetProperty("stops").EnumerateArray())
            {
                var id = point.GetProperty("id").GetString()!;
                var name = point.GetProperty("name").GetString()!;
                var lat = point.GetProperty("lat").GetDouble();
                var lng = point.GetProperty("lng").GetDouble();
                if (seen.Add(id)) this["Stops"].Rows.Add(id, name, lat, lng);
                var km = sequence * 0.123456789m;
                this["StopTimes"].Rows.Add(trip, ++sequence, id);
                this["TripDistanceReadings"].Rows.Add(route, trip, hash, sequence, id, km, "Estimated", "s", "m", null,
                    active ? "reviewer" : null, active ? Start : null, active ? Start.AddYears(99) : null);
                Pilot.Base.Rows.Add(route, trip, "Modern", sequence, id, name, lat, lng, null, "Not verified");
                Pilot.Reviewed.Rows.Add(route, trip, "Modern", sequence, id, name, lat, lng,
                    active ? km : null, active ? "Estimated" : "Not verified", active, Published);
            }
        }

        for (int i = 1; i <= 63; i++)
        {
            var trip = $"FL99_TEST_T_{i:000}";
            var stop = $"FL99_TEST_S_{i:000}";
            var route = $"FL99_TEST_R_{i:000}";
            this["Routes"].Rows.Add(route, "Synthetic", null);
            this["Trips"].Rows.Add(trip, route);
            this["Stops"].Rows.Add(stop + "A", "A", 14.51, 121.01);
            this["Stops"].Rows.Add(stop + "B", "B", 14.51, 121.02);
            this["StopTimes"].Rows.Add(trip, 1, stop + "A");
            this["StopTimes"].Rows.Add(trip, 3, stop + "B");
            this["StopTimes"].Rows.Add(trip, 4, stop + "A");
        }
        this["TripDistanceReadings"].Rows.Add("FL99_TEST_R_001", "FL99_TEST_T_001", new string('a', 64), 1,
            "FL99_TEST_S_001A", 0m, "Verified", "s", "m", "second", "reviewer", Start, Start.AddYears(1));
        selection = RouteSelection.Parse(this["Routes"].AsEnumerable().Select(r => r.Field<string>("route_id")!));
    }
}
