-- Run only inside the seed transaction on the new local test database.
-- Leave all 65 directions in the transit tables and expose just one extra example.
IF ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1
    OR DB_NAME() <> N'__SAMPLE_DATABASE__'
    OR DB_NAME() NOT LIKE N'FareLangFullSample[_]%'
    OR @@TRANCOUNT <> 1
    OR (SELECT COUNT(*) FROM farelang.reviewed_route_stops) <> 26
    THROW 51000, 'A fresh coverage sample with both original pilots is required.', 1;

SELECT seq, id, metres INTO dbo.SampleDistances
FROM #visits WHERE routeId = N'MJ_OSM_15094000';
IF (SELECT COUNT(*) FROM dbo.SampleDistances) <> 38
   OR EXISTS (SELECT 1 FROM dbo.SampleDistances WHERE metres IS NULL)
    THROW 51001, 'Expected 38 measured sample visits.', 1;

EXEC sys.sp_rename N'farelang.reviewed_route_stops', N'pilot_reviewed_route_stops';
EXEC(N'CREATE VIEW farelang.reviewed_route_stops AS
    SELECT route_id, trip_id, vehicle, stop_sequence, stop_id, stop_name, latitude,
           longitude, cumulative_km, confidence, fare_eligible
    FROM farelang.pilot_reviewed_route_stops
    UNION ALL
    SELECT t.route_id, t.trip_id, N''Modern'', st.stop_sequence, s.stop_id,
           CONCAT(N''Sample '', s.stop_name), s.stop_lat, s.stop_lon,
           CAST(d.metres / 1000.0 AS decimal(18,9)), N''Estimated'', CAST(0 AS bit)
    FROM farelang.Trips t
    JOIN farelang.StopTimes st ON st.trip_id = t.trip_id
    JOIN farelang.Stops s ON s.stop_id = st.stop_id
    JOIN dbo.SampleDistances d ON d.seq = st.stop_sequence
        AND d.id COLLATE Latin1_General_100_BIN2 = st.stop_id
    WHERE t.route_id = N''MJ_OSM_15094000'' AND t.trip_id = N''MJ_TR_15094000'';');
