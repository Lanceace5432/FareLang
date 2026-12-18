-- Only check-sql-123.cjs substitutes the name of its newly created LocalDB database.
-- Keep the real pilot query intact and never write to the service or distance review tables.
SET XACT_ABORT ON;
IF ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1
    OR DB_NAME() <> N'__SAMPLE_DATABASE__'
    OR DB_NAME() NOT LIKE N'FareLangSample[_]%'
    OR (SELECT COUNT(*) FROM farelang.Trips) <> 2
    OR (SELECT COUNT(*) FROM farelang.reviewed_route_stops) <> 26
    THROW 51000, 'Expected a fresh FareLang sample database with only the pilot.', 1;

BEGIN TRANSACTION;
INSERT farelang.Stops (stop_id, stop_name, stop_lat, stop_lon) VALUES
    (N'SAMPLE-MARKET',   N'Sample Market',   14.582, 120.987),
    (N'SAMPLE-CAMPUS',   N'Sample Campus',   14.557, 120.995),
    (N'SAMPLE-TERMINAL', N'Sample Terminal', 14.539, 121.004);

-- Both directions have their own ordered distances. The return takes a longer path.
CREATE TABLE dbo.SampleDirections (
    route_id nvarchar(200) COLLATE Latin1_General_100_BIN2 PRIMARY KEY,
    vehicle nvarchar(16) NOT NULL,
    first_stop nvarchar(200) NOT NULL,
    last_stop nvarchar(200) NOT NULL,
    campus_km decimal(18,9) NOT NULL,
    total_km decimal(18,9) NOT NULL CHECK (total_km > 0)
);
INSERT dbo.SampleDirections VALUES
    (N'SAMPLE-T-OUT',  N'Traditional', N'SAMPLE-MARKET',   N'SAMPLE-TERMINAL', 4, 7),
    (N'SAMPLE-T-BACK', N'Traditional', N'SAMPLE-TERMINAL', N'SAMPLE-MARKET',   3, 8),
    (N'SAMPLE-M-OUT',  N'Modern',      N'SAMPLE-MARKET',   N'SAMPLE-TERMINAL', 4, 7),
    (N'SAMPLE-M-BACK', N'Modern',      N'SAMPLE-TERMINAL', N'SAMPLE-MARKET',   3, 8);

INSERT farelang.Routes (route_id, route_long_name)
SELECT route_id, CONCAT(N'Sample ', vehicle, N' ', route_id) FROM dbo.SampleDirections;
INSERT farelang.Trips (trip_id, route_id)
SELECT route_id + N'-TRIP', route_id FROM dbo.SampleDirections;
INSERT farelang.StopTimes (trip_id, stop_sequence, stop_id)
SELECT d.route_id + N'-TRIP', v.seq, v.stop_id
FROM dbo.SampleDirections d
CROSS APPLY (VALUES (1, d.first_stop), (2, N'SAMPLE-CAMPUS'), (3, d.last_stop)) v(seq, stop_id);

-- A test-only projection. Only these synthetic directions can use the fixture distances.
EXEC sys.sp_rename N'farelang.reviewed_route_stops', N'pilot_reviewed_route_stops';
EXEC(N'CREATE VIEW farelang.reviewed_route_stops AS
    SELECT route_id, trip_id, vehicle, stop_sequence, stop_id, stop_name, latitude,
           longitude, cumulative_km, confidence, fare_eligible
    FROM farelang.pilot_reviewed_route_stops
    UNION ALL
    SELECT t.route_id, t.trip_id, d.vehicle, st.stop_sequence, s.stop_id, s.stop_name,
           s.stop_lat, s.stop_lon,
           CASE st.stop_sequence WHEN 1 THEN 0 WHEN 2 THEN d.campus_km ELSE d.total_km END,
           N''Estimated'', CAST(1 AS bit)
    FROM dbo.SampleDirections d
    JOIN farelang.Trips t ON t.route_id = d.route_id AND t.trip_id = d.route_id + N''-TRIP''
    JOIN farelang.StopTimes st ON st.trip_id = t.trip_id
    JOIN farelang.Stops s ON s.stop_id = st.stop_id
    WHERE d.route_id LIKE N''SAMPLE-%'' AND s.stop_id LIKE N''SAMPLE-%'';');
COMMIT;
