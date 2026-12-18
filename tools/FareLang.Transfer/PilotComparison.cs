using System.Data;
using FareLang.Services;
using static FareLang.Transfer.SnapshotValidation;

namespace FareLang.Transfer;

// Both pinned directions and fingerprints come from docs/route-stops.sql.
// These pins scope view comparisons only. They never select import rows.
internal sealed record PilotComparison(DataTable Base, DataTable Reviewed)
{
    private static readonly Dictionary<(string Route, string Trip), (string Hash, int Visits)> Pins = new()
    {
        [("MJ_OSM_9279677", "MJ_TR_9279677")] =
            ("0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3", 14),
        [("MJ_OSM_9279638", "MJ_TR_9279638")] =
            ("9f909c401d614a9de4a510da63607db38569d707c1670d80f4049c9d009a13f8", 12)
    };

    private const string Fields = "route_id, trip_id, vehicle, stop_sequence, stop_id, stop_name, latitude, longitude";
    private static readonly string[] StaticFields = Fields.Split(", ");
    internal const string BaseQuery = $"SELECT {Fields}, cumulative_km, confidence FROM farelang.route_stops";
    internal const string SourceQuery = $"SELECT {Fields}, cumulative_km::text AS cumulative_km, confidence, " +
        "fare_eligible, statement_timestamp() AS observed_at FROM farelang.reviewed_route_stops";
    internal const string TargetQuery = $"SELECT {Fields}, cumulative_km, confidence, " +
        "fare_eligible, SYSUTCDATETIME() AS observed_at FROM farelang.reviewed_route_stops";

    internal static bool IsPinned(string route, string trip, string fingerprint) =>
        Pins.TryGetValue((route, trip), out var pin) && pin.Hash == fingerprint;

    public void Validate(FareMatrixVersion current, IReadOnlyDictionary<TransferMapping, DataTable> tables)
    {
        var raw = tables.ToDictionary(p => p.Key.Target, p => p.Value);
        var stops = Index(raw["Stops"].AsEnumerable(), r => r.Field<string>("stop_id")!);
        var visits = Index(raw["StopTimes"].AsEnumerable(), VisitKey);
        var trips = Index(raw["Trips"].AsEnumerable(), r => r.Field<string>("trip_id")!);
        Index(Base.AsEnumerable(), VisitKey);
        if (Base.Rows.Count != Pins.Values.Sum(p => p.Visits))
            throw new TransferException("Missing or extra pilot visits.");
        foreach (var ((route, trip), pin) in Pins)
        {
            if (!trips.TryGetValue(trip, out var parent) || parent.Field<string>("route_id") != route ||
                visits.Keys.Count(key => key.Trip == trip) != pin.Visits ||
                Base.AsEnumerable().Count(r => r.Field<string>("trip_id") == trip &&
                    r.Field<string>("route_id") == route) != pin.Visits)
                throw new TransferException("Missing or changed pilot direction.");
        }
        foreach (DataRow row in Base.Rows)
        {
            if (!visits.TryGetValue(VisitKey(row), out var visit) ||
                visit.Field<string>("stop_id") != row.Field<string>("stop_id") ||
                row.Field<string>("vehicle") != "Modern" || !row.IsNull("cumulative_km") ||
                row.Field<string>("confidence") != "Not verified")
                throw new TransferException("Unexpected base pilot visit.");
            var stop = stops[visit.Field<string>("stop_id")!];
            if (!Equals(row["stop_name"], stop["stop_name"]) || !Equals(row["latitude"], stop["stop_lat"]) ||
                !Equals(row["longitude"], stop["stop_lon"]))
                throw new TransferException("Pilot stop metadata differs from the raw stop.");
        }

        foreach (DataRow row in Reviewed.Rows)
            SourceValues.RequireUtc(row.Field<DateTime>("observed_at"));
        CheckOutput(Reviewed, tables);
        var rows = Reviewed.AsEnumerable().Select(s => new RouteStop(
            s.Field<string>("route_id")!, s.Field<string>("trip_id")!, s.Field<string>("vehicle")!,
            s.Field<int>("stop_sequence"), s.Field<string>("stop_id")!, s.Field<string>("stop_name")!,
            s.Field<double>("latitude"), s.Field<double>("longitude"), s.Field<decimal?>("cumulative_km"),
            s.Field<string>("confidence"), s.Field<bool>("fare_eligible"))).ToArray();
        var pilot = RouteSnapshot.Build("database", current, rows);
        if (pilot.Paths.Count != 2 || pilot.Journeys.Count != 157)
            throw new TransferException("Unexpected pilot paths or journey count.");
    }

    // Reconstruct each observation independently. An expiry or activation between
    // reads can change dynamic fields, but never visit keys, order or metadata.
    public void CheckOutput(DataTable output, IReadOnlyDictionary<TransferMapping, DataTable> tables)
    {
        var actual = Index(output.AsEnumerable(), VisitKey);
        if (actual.Count == 0 || actual.Count != Base.Rows.Count)
            throw new TransferException("Reviewed visit count differs from the base view.");
        // SQL Server SYSUTCDATETIME returns a UTC datetime2 without a Kind flag.
        var observed = output.Rows[0].Field<DateTime>("observed_at");
        if (observed.Kind == DateTimeKind.Local || output.AsEnumerable().Any(r => r.Field<DateTime>("observed_at") != observed))
            throw new TransferException("Inconsistent view observation clock.");

        bool Current(DataRow row) => row.Field<DateTime?>("reviewed_at") <= observed &&
            observed < row.Field<DateTime?>("valid_until") &&
            IsPinned(row.Field<string>("route_id")!, row.Field<string>("trip_id")!, row.Field<string>("trip_fingerprint")!);

        var distances = Index(tables[TransferMapping.Distances].AsEnumerable().Where(Current), VisitKey);
        var services = Index(tables[TransferMapping.Services].AsEnumerable().Where(Current), r => r.Field<string>("trip_id")!);
        foreach (var direction in Base.AsEnumerable().GroupBy(r => r.Field<string>("trip_id")!))
        {
            bool eligible = services.TryGetValue(direction.Key, out var service) && service.Field<bool>("fare_eligible");
            decimal? previous = null;
            bool complete = true;
            foreach (var visit in direction.OrderBy(r => r.Field<int>("stop_sequence")))
            {
                var key = VisitKey(visit);
                if (!actual.TryGetValue(key, out var row) || StaticFields.Any(c => !Equals(row[c], visit[c])) ||
                    row.Field<bool>("fare_eligible") != eligible)
                    throw new TransferException("Pilot visit or service eligibility mismatch.");
                if (!distances.TryGetValue(key, out var reading) || reading.Field<string>("stop_id") != visit.Field<string>("stop_id"))
                {
                    complete = false;
                    continue;
                }
                var km = reading.Field<decimal>("cumulative_km");
                if (key.Sequence != 1 && !(km > previous))
                    complete = false;
                previous = km;
            }
            foreach (var visit in direction)
            {
                var key = VisitKey(visit);
                decimal? km = complete ? distances[key].Field<decimal>("cumulative_km") : null;
                var confidence = complete ? distances[key].Field<string>("confidence") : "Not verified";
                if (actual[key].Field<decimal?>("cumulative_km") != km || actual[key].Field<string>("confidence") != confidence)
                    throw new TransferException("Pilot distance or confidence disagrees with review evidence.");
            }
        }
    }
}
