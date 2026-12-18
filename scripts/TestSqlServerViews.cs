#:project ../FareLang/FareLang/FareLang.csproj
#:property PublishAot=false
// Local integration check after --schema-only. No web host, secrets or Supabase access.
using System.Data;
using System.Text.RegularExpressions;
using FareLang.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

if (args.Length != 1 || !Regex.IsMatch(args[0], @"\AFareLang97_[a-zA-Z0-9_]+\z"))
    throw new ArgumentException("Supply a disposable local FareLang97_ database name.");

var connection = new SqlConnectionStringBuilder
{
    DataSource = @".\SQLEXPRESS",
    InitialCatalog = args[0],
    IntegratedSecurity = true,
    Encrypt = true,
    TrustServerCertificate = true,
    ConnectTimeout = 30
};

await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
    .UseSqlServer(connection.ConnectionString).Options);
using var pilot = new StreamReader(typeof(ApplicationDbContext).Assembly
    .GetManifestResourceStream("FareLang.PilotMap.json")!);
var map = new SqlParameter("@map", SqlDbType.NVarChar, -1) { Value = await pilot.ReadToEndAsync() };

// Load just the stop identifiers, names, order and coordinates. All evidence is synthetic.
// Disposing the transaction also rolls it back if an assertion fails.
await using var transaction = await db.Database.BeginTransactionAsync();
await db.Database.ExecuteSqlRawAsync("""
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM farelang.Routes)
        OR EXISTS (SELECT 1 FROM farelang.Stops)
        OR EXISTS (SELECT 1 FROM farelang.TripDistanceReadings)
        OR EXISTS (SELECT 1 FROM farelang.TripServiceReviews)
        THROW 51000, 'Use a disposable database with empty transit and evidence tables.', 1;

    SELECT t.routeId, t.tripId, CONVERT(int, j.[key]) + 1 AS seq, s.id, s.name, s.lat, s.lng
    INTO #visits
    FROM OPENJSON(@map, '$.trips')
        WITH (routeId nvarchar(200), tripId nvarchar(200), stops nvarchar(max) AS JSON) AS t
    CROSS APPLY OPENJSON(t.stops) AS j
    CROSS APPLY OPENJSON(j.value) WITH (id nvarchar(200), name nvarchar(max), lat float, lng float) AS s;

    INSERT farelang.Routes (route_id, route_long_name) SELECT DISTINCT routeId, N'Test' FROM #visits;
    INSERT farelang.Trips (trip_id, route_id) SELECT DISTINCT tripId, routeId FROM #visits;
    INSERT farelang.Stops (stop_id, stop_name, stop_lat, stop_lon) SELECT DISTINCT id, name, lat, lng FROM #visits;
    INSERT farelang.StopTimes (trip_id, stop_sequence, stop_id) SELECT tripId, seq, id FROM #visits;

    DECLARE @trip nvarchar(200) = N'MJ_TR_9279677',
            @hash varchar(64) = '0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3',
            @now datetime2(6) = SYSUTCDATETIME();
    DECLARE @start datetime2(6) = DATEADD(day, -1, @now), @end datetime2(6) = DATEADD(day, 1, @now);
    IF (SELECT COUNT(*) FROM farelang.route_stops WHERE trip_id = @trip) <> 14
        OR (SELECT COUNT(*) FROM farelang.route_stops WHERE trip_id = N'MJ_TR_9279638') <> 12
        OR (SELECT COUNT(*) FROM farelang.reviewed_route_stops) <> 26
        OR EXISTS (SELECT 1 FROM farelang.reviewed_route_stops
                   WHERE cumulative_km IS NOT NULL OR fare_eligible <> 0 OR confidence <> N'Not verified')
        THROW 51001, 'Expected both pinned directions without distance or eligibility.', 1;

    INSERT farelang.TripDistanceReadings
        (route_id, trip_id, trip_fingerprint, stop_sequence, stop_id, cumulative_km, confidence,
         source, method, reviewed_by, reviewed_at, valid_until)
    SELECT route_id, trip_id, @hash, stop_sequence, stop_id, (stop_sequence - 1) * 0.123456789,
           N'Estimated', N'Test', N'Synthetic', N'Tester', @start, @end
    FROM farelang.route_stops WHERE trip_id = @trip;

    INSERT farelang.TripServiceReviews
        (route_id, trip_id, trip_fingerprint, operator_name, vehicle_class, service_active,
         source, reviewed_by, reviewed_at, valid_until)
    VALUES (N'MJ_OSM_9279677', @trip, @hash, N'Test', N'Electric', 1, N'Test', N'Tester', @start, @end);
    IF (SELECT COUNT(*) FROM farelang.reviewed_route_stops
        WHERE trip_id = @trip AND cumulative_km = (stop_sequence - 1) * 0.123456789
        AND confidence = N'Estimated' AND fare_eligible = 0) <> 14
        THROW 51002, 'Failed decimal precision, confidence or default eligibility.', 1;

    UPDATE farelang.TripServiceReviews SET fare_eligible = 1 WHERE trip_id = @trip;
    UPDATE farelang.TripDistanceReadings SET valid_until = @now WHERE trip_id = @trip AND stop_sequence = 3;
    IF (SELECT COUNT(*) FROM farelang.reviewed_route_stops WHERE trip_id = @trip AND cumulative_km IS NULL
        AND confidence = N'Not verified' AND fare_eligible = 1) <> 14
        THROW 51003, 'One expired reading must withhold distance for the whole direction.', 1;

    UPDATE farelang.TripDistanceReadings SET valid_until = @end, cumulative_km = 0.1
    WHERE trip_id = @trip AND stop_sequence = 3;
    IF EXISTS (SELECT 1 FROM farelang.reviewed_route_stops WHERE cumulative_km IS NOT NULL)
        THROW 51004, 'A backward reading exposed distance.', 1;

    UPDATE farelang.TripDistanceReadings SET cumulative_km = 0.246913578 WHERE trip_id = @trip AND stop_sequence = 3;
    UPDATE farelang.TripServiceReviews SET valid_until = @now WHERE trip_id = @trip;
    IF (SELECT COUNT(*) FROM farelang.reviewed_route_stops
        WHERE trip_id = @trip AND cumulative_km IS NOT NULL AND fare_eligible = 0) <> 14
        THROW 51005, 'Service expiry must remove eligibility independently of distance.', 1;
    """, map);

var visits = await db.ReviewedRouteStops.OrderBy(v => v.TripId).ThenBy(v => v.Sequence).ToListAsync();
if (visits.Count != 26 || visits.Count(v => v.CumulativeKm.HasValue) != 14 ||
    visits.Any(v => v.FareEligible) || visits.Single(v => v.TripId == "MJ_TR_9279677" && v.Sequence == 2)
        .CumulativeKm != 0.123456789m)
    throw new InvalidOperationException("The EF route projection did not preserve the SQL results.");

await db.Database.ExecuteSqlRawAsync("""
    DECLARE @trip nvarchar(200) = N'MJ_TR_9279677';
    UPDATE farelang.Stops SET stop_name = N'Changed'
    WHERE stop_id = (SELECT stop_id FROM farelang.StopTimes WHERE trip_id = @trip AND stop_sequence = 2);
    IF EXISTS (SELECT 1 FROM farelang.reviewed_route_stops WHERE trip_id = @trip)
        OR (SELECT COUNT(*) FROM farelang.reviewed_route_stops) <> 12
        THROW 51006, 'A changed trip must invalidate only its own direction.', 1;
    """);
await transaction.RollbackAsync();
Console.WriteLine("PASS. Both pilot directions, EF projection, decimal precision, review expiry, eligibility and changed stops. Test data rolled back.");
