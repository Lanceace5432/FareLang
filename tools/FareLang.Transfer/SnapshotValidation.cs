using System.Data;
using FareLang.Services;

namespace FareLang.Transfer;

internal static class SnapshotValidation
{
    public static FareMatrixVersion Validate(IReadOnlyDictionary<TransferMapping, DataTable> tables,
        RouteSelection selection, DateOnly today)
    {
        foreach (var map in TransferMapping.Tables)
        {
            if (!tables.TryGetValue(map, out var table) ||
                !map.Columns.SequenceEqual(table.Columns.Cast<DataColumn>().Select(c => c.ColumnName)))
                throw new TransferException($"Missing or unexpected columns in {map.Target}.");
            foreach (DataRow row in table.Rows)
                CheckFields(map.Target, row);
        }

        var data = tables.ToDictionary(pair => pair.Key.Target, pair => pair.Value.AsEnumerable());
        var routes = Index(data["Routes"], r => r.Field<string>("route_id")!);
        selection.RequireExactMatch(routes.Keys);
        var trips = Index(data["Trips"], r => r.Field<string>("trip_id")!);
        var stops = Index(data["Stops"], r => r.Field<string>("stop_id")!);
        var visits = Index(data["StopTimes"], VisitKey);
        foreach (var stop in stops.Values)
        {
            var lat = stop.Field<double>("stop_lat");
            var lon = stop.Field<double>("stop_lon");
            if (!double.IsFinite(lat) || !double.IsFinite(lon) ||
                lat is < -90 or > 90 || lon is < -180 or > 180)
                throw new TransferException("Invalid stop coordinates.");
        }

        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var trip in trips.Values)
        {
            var route = trip.Field<string>("route_id")!;
            if (!routes.ContainsKey(route))
                throw new TransferException("Trip references a missing route.");
            covered.Add(route);
        }
        if (!covered.SetEquals(routes.Keys))
            throw new TransferException("Selected route has no trips.");

        var usedStops = new HashSet<string>(StringComparer.Ordinal);
        var visitedTrips = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ((trip, sequence), visit) in visits)
        {
            var stop = visit.Field<string>("stop_id")!;
            if (sequence < 1 || !trips.ContainsKey(trip) || !stops.ContainsKey(stop))
                throw new TransferException("Invalid visit sequence or missing trip or stop.");
            usedStops.Add(stop);
            visitedTrips.Add(trip);
        }
        if (!visitedTrips.SetEquals(trips.Keys) || !usedStops.SetEquals(stops.Keys))
            throw new TransferException("Trip without visits or stop outside the selected visits.");

        var distances = Index(data["TripDistanceReadings"], r => (EvidenceKey(r), r.Field<int>("stop_sequence")));
        var services = Index(data["TripServiceReviews"], EvidenceKey);
        var unmatched = 0;
        foreach (var row in distances.Values.Concat(services.Values))
        {
            CheckEvidence(row, routes, trips, visits);
            if (!trips.ContainsKey(row.Field<string>("trip_id")!) ||
                (row.Table.Columns.Contains("stop_sequence") && !MatchesVisit(row, visits)))
                unmatched++;
        }
        if (unmatched > 0)
            Console.WriteLine($"Evidence rows without a present-day trip or visit match: {unmatched}. Retained by revision.");
        return CheckFares(data, today);
    }

    internal static Dictionary<TKey, DataRow> Index<TKey>(IEnumerable<DataRow> rows, Func<DataRow, TKey> key)
        where TKey : notnull
    {
        var result = new Dictionary<TKey, DataRow>();
        foreach (var row in rows)
            if (!result.TryAdd(key(row), row))
                throw new TransferException($"Duplicate key in {row.Table.TableName}.");
        return result;
    }

    internal static (string Trip, int Sequence) VisitKey(DataRow row) =>
        (row.Field<string>("trip_id")!, row.Field<int>("stop_sequence"));

    private static (string Route, string Trip, string Fingerprint) EvidenceKey(DataRow row) =>
        (row.Field<string>("route_id")!, row.Field<string>("trip_id")!, row.Field<string>("trip_fingerprint")!);

    private static void CheckFields(string table, DataRow row)
    {
        foreach (DataColumn column in row.Table.Columns)
        {
            var name = column.ColumnName;
            if (row.IsNull(column))
            {
                if ((table, name) is ("FareMatrixVersions", "CreatedBy" or "CreatedAtUtc" or "UpdatedAtUtc" or "Revision")
                    or ("Routes", "route_desc")
                    or ("TripDistanceReadings", "independent_source" or "reviewed_by" or "reviewed_at" or "valid_until"))
                    continue;
                throw new TransferException($"Missing required value in {table}.{name}.");
            }

            if ((name is "trip_id" or "route_id" or "stop_id") && !SourceValues.ValidId(row.Field<string>(name)))
                throw new TransferException($"Invalid or oversized identifier in {table}.{name}.");
            if (name is "CreatedAtUtc" or "UpdatedAtUtc" or "PublishedAtUtc" or "reviewed_at" or "valid_until")
                SourceValues.RequireUtc(row.Field<DateTime>(name));
            if ((name is "source" or "method" or "reviewed_by" or "operator_name" or "vehicle_class") &&
                string.IsNullOrWhiteSpace(row.Field<string>(name)))
                throw new TransferException($"Missing review information in {table}.{name}.");
        }
    }

    private static FareMatrixVersion CheckFares(Dictionary<string, EnumerableRowCollection<DataRow>> data, DateOnly today)
    {
        var versions = Index(data["FareMatrixVersions"], r => r.Field<int>("Id"));
        Index(versions.Values, r => r.Field<int>("VersionNumber"));
        var rules = Index(data["FareRules"], r => r.Field<int>("Id"));
        var audits = Index(data["FarePublications"], r => r.Field<int>("VersionId"));
        var rates = new Dictionary<int, Dictionary<JeepneyType, FareRule>>();
        foreach (var rule in rules.Values)
        {
            var id = rule.Field<int>("FareMatrixVersionEntityId");
            var vehicle = (JeepneyType)rule.Field<int>("JeepneyType");
            var amount = rule.Field<decimal>("BaseFare");
            var rate = rule.Field<decimal>("RatePerKm");
            SourceValues.RequirePrecision(amount, 2);
            SourceValues.RequirePrecision(rate, 2);
            if (!versions.ContainsKey(id) || !Enum.IsDefined(vehicle) || amount <= 0 || rate <= 0)
                throw new TransferException("Invalid fare amount, vehicle type or version reference.");
            if (!rates.TryGetValue(id, out var group))
                rates.Add(id, group = []);
            if (!group.TryAdd(vehicle, new FareRule(amount, rate)))
                throw new TransferException("Duplicate vehicle rule for a version.");
        }

        // Legacy seeded versions can legitimately have no publication row.
        foreach (var id in audits.Keys)
            if (!versions.TryGetValue(id, out var version) ||
                version.Field<int>("Status") != (int)FareMatrixStatus.Published)
                throw new TransferException("Publication references a missing or unpublished version.");

        FareMatrixVersion? current = null;
        var draftFound = false;
        foreach (var (id, row) in versions)
        {
            var status = (FareMatrixStatus)row.Field<int>("Status");
            var draft = status == FareMatrixStatus.Draft;
            var revision = row.Field<Guid?>("Revision");
            if (!Enum.IsDefined(status) || (draft && draftFound) || draft != revision.HasValue ||
                revision == Guid.Empty || !rates.TryGetValue(id, out var fares) || fares.Count != 2)
                throw new TransferException("Invalid version status, draft revision or incomplete fare rules.");
            draftFound |= draft;
            var effective = row.Field<DateTime>("EffectiveDate");
            if (effective.TimeOfDay != TimeSpan.Zero)
                throw new TransferException("Effective date would lose a time component.");
            var date = DateOnly.FromDateTime(effective);
            var number = row.Field<int>("VersionNumber");
            if (!draft && date <= today && (current == null || date > current.EffectiveDate ||
                (date == current.EffectiveDate && number > current.VersionNumber)))
                current = new(number, date, status, row.Field<string>("Source")!, row.Field<string>("ChangeNote")!, fares);
        }
        return current ?? throw new TransferException("No published fare matrix is in effect today in Manila.");
    }

    private static bool MatchesVisit(DataRow row, Dictionary<(string Trip, int Sequence), DataRow> visits) =>
        visits.TryGetValue(VisitKey(row), out var visit) && visit.Field<string>("stop_id") == row.Field<string>("stop_id");

    private static void CheckEvidence(DataRow row, Dictionary<string, DataRow> routes,
        Dictionary<string, DataRow> trips, Dictionary<(string Trip, int Sequence), DataRow> visits)
    {
        var (route, trip, fingerprint) = EvidenceKey(row);
        if (fingerprint.Length != 64 || fingerprint.Any(c => !char.IsAsciiHexDigitLower(c)))
            throw new TransferException("Invalid trip fingerprint.");
        // Evidence has no live trip/stop FK. Retain earlier revisions without
        // granting them a match against a different itinerary.
        if (!routes.ContainsKey(route) || (trips.TryGetValue(trip, out var owner) && owner.Field<string>("route_id") != route))
            throw new TransferException("Review evidence is outside its route.");

        var distance = row.Table.Columns.Contains("cumulative_km");
        var reviewer = !row.IsNull("reviewed_by");
        var start = row.Field<DateTime?>("reviewed_at");
        var end = row.Field<DateTime?>("valid_until");
        if (reviewer != start.HasValue || reviewer != end.HasValue || (reviewer && end <= start))
            throw new TransferException("Incomplete review or invalid review window.");

        if (!distance)
        {
            if (row.Field<bool>("fare_eligible") && (!row.Field<bool>("service_active") ||
                row.Field<string>("vehicle_class") is not ("Air-conditioned Modern" or "Electric")))
                throw new TransferException("Ineligible service marked fare eligible.");
            return;
        }

        var sequence = row.Field<int>("stop_sequence");
        var km = row.Field<decimal>("cumulative_km");
        SourceValues.RequirePrecision(km, 9);
        if (sequence < 1 || (sequence == 1 ? km != 0 : km <= 0))
            throw new TransferException("Distance is invalid for its visit position.");
        var label = row.Field<string>("confidence");
        var independent = row.Field<string>("independent_source");
        if (label is not ("Verified" or "Estimated") ||
            (label == "Verified" && (string.IsNullOrWhiteSpace(independent) ||
                independent.Trim(' ') == row.Field<string>("source")!.Trim(' '))))
            throw new TransferException("Invalid confidence or missing independent evidence.");
        if (PilotComparison.IsPinned(route, trip, fingerprint) && !MatchesVisit(row, visits))
            throw new TransferException("Pinned evidence does not match the ordered visit.");
    }
}
