#:project ../FareLang/FareLang/FareLang.csproj
#:package Npgsql.EntityFrameworkCore.PostgreSQL@10.0.4
#:property PublishAot=false
// Owner-only offline report. Never register this query in the public application.
using System.Data;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using FareLang.Data;
using FareLang.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

if (args is not [_, "--check", _] && args.Length != 1 ||
    !args[0].EndsWith(".pilot-preview.html", StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Supply a new file.pilot-preview.html [--check backend-origin].");

var settings = new ConfigurationBuilder().AddUserSecrets<FareLang.Program>().AddEnvironmentVariables().Build();
var connection = settings.GetConnectionString("FareLangDb") ?? throw new InvalidOperationException("Set FareLangDb.");
await using var db = new FareLangDbContext(new DbContextOptionsBuilder<FareLangDbContext>()
    .UseNpgsql(connection).Options);
await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY");
var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
var matrix = await new FareMatrixRepository(db).GetVersionInEffectAsync(today)
    ?? throw new FareMatrixUnavailableException();

// Only the two BE-04 fingerprints. Never fill a missing, expired or invalid
// review with individual draft readings from a different evidence series.
var rows = await db.Database.SqlQuery<Visit>($"""
    WITH trips AS (
        SELECT route_id, trip_id,
               encode(sha256(convert_to(jsonb_agg(jsonb_build_array(
                   stop_sequence, stop_id, stop_name, latitude::numeric, longitude::numeric
               ) ORDER BY stop_sequence)::text, 'UTF8')), 'hex') AS trip_fingerprint
        FROM farelang.route_stops GROUP BY route_id, trip_id
    )
    SELECT p.route_id AS "Route", p.trip_id AS "Trip", p.stop_sequence AS "Sequence",
           p.stop_id AS "Id", p.stop_name AS "Name", p.latitude AS "Lat", p.longitude AS "Lng",
           p.cumulative_km AS "Reviewed", p.confidence AS "Confidence", p.fare_eligible AS "Eligible",
           CASE WHEN d.reviewed_at IS NULL AND d.confidence = 'Estimated'
                THEN d.cumulative_km END AS "Draft"
    FROM farelang.reviewed_route_stops p
    JOIN trips USING (route_id, trip_id)
    LEFT JOIN farelang.trip_distance_readings d USING (route_id, trip_id, trip_fingerprint, stop_sequence, stop_id)
    WHERE p.vehicle = 'Modern' AND p.trip_id IN ('MJ_TR_9279677','MJ_TR_9279638')
    ORDER BY p.trip_id DESC, p.stop_sequence
    """).ToListAsync();
await transaction.RollbackAsync();

var rule = matrix.Rules[JeepneyType.Modern];
var directions = rows.GroupBy(v => v.Trip).Select(group =>
{
    var visits = group.ToArray();
    var draft = visits.All(v => v.Reviewed == null && v.Draft != null);
    var stops = visits.Select(v => new RouteStop(v.Route, v.Trip, "Modern", v.Sequence, v.Id, v.Name,
        v.Lat, v.Lng, draft ? v.Draft : v.Reviewed, draft ? "Estimated" : v.Confidence, v.Eligible)).ToArray();
    if (stops.Length != (group.Key == "MJ_TR_9279677" ? 14 : 12) || stops[0].CumulativeKm != 0 ||
        stops.Where((s, i) => s.Sequence != i + 1 || s.CumulativeKm == null ||
            (i > 0 && s.CumulativeKm <= stops[i - 1].CumulativeKm)).Any())
        throw new InvalidDataException($"Check the complete reading series for {group.Key}.");
    var snapshot = RouteSnapshot.Build("preview", matrix, stops);
    var pairs = snapshot.Journeys.Select(j => new
    {
        from = j.OriginId, to = j.DestinationId, j.DistanceKm, j.Confidence, j.IsMatrixFare,
        // A preview is conditional. Never change the service review to obtain a quote.
        regular = j.DistanceKm is decimal km ? FareCalculationService.CalculateRouteFare(rule, km) : (decimal?)null,
        discounted = j.DistanceKm is decimal d ? FareCalculationService.CalculateRouteFare(
            rule, d, FareCalculationService.PassengerDiscountRate) : (decimal?)null
    }).ToArray();
    Console.WriteLine($"{group.Key} · {pairs.Count(p => p.DistanceKm != null)}/{pairs.Length} supported · " +
        $"{(draft ? "draft" : "reviewed")} · eligible {stops.All(s => s.FareEligible)}");
    return new { route = stops[0].RouteId, trip = group.Key, draft, eligible = stops.All(s => s.FareEligible),
        stops = stops.Select(s => new { id = s.StopId, s.Name, km = s.CumulativeKm }), pairs };
}).ToArray();
if (directions.Length != 2) throw new InvalidDataException("Missing pilot direction.");

// Only GET the public feed. No platform selections or private readings leave the machine.
if (args.Length == 3)
{
    using var client = new HttpClient();
    var api = await client.GetFromJsonAsync<RouteSnapshot>(new Uri(new Uri(args[2]), "/api/routes"));
    if (api?.Source != "database" || api.Version != matrix.VersionNumber || api.EffectiveDate != matrix.EffectiveDate ||
        api.Stops.Count != 25 || api.Journeys.Count != 157)
        throw new InvalidDataException("Check the pilot and effective matrix on this backend.");
    var actual = api.Journeys.ToDictionary(j => (j.OriginId, j.DestinationId));
    foreach (var direction in directions)
    foreach (var pair in direction.pairs)
    {
        var expected = new PublicJourney(pair.from, pair.to, "Modern", direction.route,
            direction.draft ? "Not verified" : pair.Confidence,
            direction.draft ? null : pair.DistanceKm,
            !direction.draft && direction.eligible ? pair.regular : null,
            !direction.draft && direction.eligible ? pair.discounted : null, direction.eligible)
        {
            MapEstimate = direction.draft && pair.DistanceKm is decimal km
                ? new MapEstimate(km, pair.regular!.Value, pair.discounted!.Value) : null
        };
        if (actual.GetValueOrDefault((pair.from, pair.to)) != expected)
            throw new InvalidDataException($"Check journey {pair.from} to {pair.to}.");
    }
    Console.WriteLine("All 157 API journeys match the distance, service and matrix checks.");
}

var json = JsonSerializer.Serialize(new { today, matrix.VersionNumber, matrix.EffectiveDate, directions },
    JsonSerializerOptions.Web);
var html = await File.ReadAllTextAsync(Path.ChangeExtension(ScriptPath(), "html"));
await using var file = new FileStream(args[0], FileMode.CreateNew, FileAccess.Write);
await using var writer = new StreamWriter(file);
await writer.WriteAsync(html.Replace("/*PILOT_DATA*/", json));

static string ScriptPath([CallerFilePath] string path = "") => path;

record Visit(string Route, string Trip, int Sequence, string Id, string Name, double Lat, double Lng,
    decimal? Reviewed, string Confidence, bool Eligible, decimal? Draft);
