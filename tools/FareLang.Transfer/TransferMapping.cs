namespace FareLang.Transfer;

// Only these fixed projections can be copied. Source and target column names
// coincide in REV-02.02. The order here also defines parent-first loading.
internal sealed record TransferMapping(string Source, string Target, string[] Columns, string? Filter = null)
{
    private const string SelectedRoutes = "route_id = ANY (@routes)";
    private const string SelectedVisits = """
        trip_id IN (SELECT trip_id FROM public.trips WHERE route_id = ANY (@routes))
        """;

    public static readonly TransferMapping Routes = new("public.routes", "Routes",
        ["route_id", "route_long_name", "route_desc"], SelectedRoutes);

    public static readonly TransferMapping Versions = new("farelang.\"FareMatrixVersions\"", "FareMatrixVersions",
        ["Id", "VersionNumber", "EffectiveDate", "Status", "Source", "ChangeNote",
         "CreatedBy", "CreatedAtUtc", "UpdatedAtUtc", "Revision"]);

    public static readonly TransferMapping Rules = new("farelang.\"FareRules\"", "FareRules",
        ["Id", "FareMatrixVersionEntityId", "JeepneyType", "BaseFare", "RatePerKm"]);

    public static readonly TransferMapping Publications = new("farelang.\"FarePublications\"", "FarePublications",
        ["VersionId", "PublishedBy", "PublishedAtUtc"]);

    // Historical fingerprints can predate the current trip or stop layout.
    // Select evidence by route, without joining it to a current approval or view.
    public static readonly TransferMapping Distances = new("farelang.trip_distance_readings", "TripDistanceReadings",
        ["route_id", "trip_id", "trip_fingerprint", "stop_sequence", "stop_id", "cumulative_km",
         "confidence", "source", "method", "independent_source", "reviewed_by", "reviewed_at", "valid_until"],
        SelectedRoutes);
    public static readonly TransferMapping Services = new("farelang.trip_service_reviews", "TripServiceReviews",
        ["route_id", "trip_id", "trip_fingerprint", "operator_name", "vehicle_class", "service_active",
         "fare_eligible", "source", "reviewed_by", "reviewed_at", "valid_until"], SelectedRoutes);

    public static readonly TransferMapping Visits = new("public.stop_times", "StopTimes",
        ["trip_id", "stop_sequence", "stop_id"], SelectedVisits);

    public static readonly IReadOnlyList<TransferMapping> Tables =
    [
        Versions, Rules, Publications, Routes,
        new("public.trips", "Trips", ["trip_id", "route_id"], SelectedRoutes),
        new("public.stops", "Stops", ["stop_id", "stop_name", "stop_lat", "stop_lon"],
            $"stop_id IN (SELECT stop_id FROM public.stop_times WHERE {SelectedVisits})"),
        Visits, Distances, Services
    ];

    public string SourceQuery
    {
        get
        {
            var fields = string.Join(", ", Columns.Select(SourceField));
            return $"SELECT {fields} FROM {Source}" + (Filter == null ? "" : $" WHERE {Filter}");
        }
    }

    // Npgsql reads timestamptz as UTC. Keep calendar dates separate and
    // request arbitrary-precision numeric as text for lossless validation.
    private static string SourceField(string name) => name switch
    {
        "EffectiveDate" => "\"EffectiveDate\"::timestamp AS \"EffectiveDate\"",
        "BaseFare" or "RatePerKm" or "cumulative_km" => $"\"{name}\"::text AS \"{name}\"",
        _ => $"\"{name}\""
    };
}
