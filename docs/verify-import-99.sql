-- #99. Run this batch in a fresh SSMS window as a read-only verifier on the
-- frozen, committed target before CRUD. Compare private source rows under #103.
SET NOCOUNT ON;
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) <> 0
BEGIN
    RAISERROR('Use a fresh session with implicit transactions off.', 16, 1);
    RETURN;
END;

IF (SELECT COUNT(*) FROM farelang.__EFMigrationsHistory) <> 1
    OR NOT EXISTS (SELECT 1 FROM farelang.__EFMigrationsHistory
                   WHERE MigrationId = N'20261217190243_InitialSqlServer')
    THROW 51990, 'Unexpected database migration.', 1;

-- Views are derived. Only the nine tables contribute to the 2,953 rows.
DECLARE @counts TABLE (Dataset sysname, Expected bigint, Actual bigint);
INSERT INTO @counts VALUES
    ('FareMatrixVersions', 1, (SELECT COUNT_BIG(*) FROM farelang.FareMatrixVersions)),
    ('FareRules', 2, (SELECT COUNT_BIG(*) FROM farelang.FareRules)),
    ('FarePublications', 0, (SELECT COUNT_BIG(*) FROM farelang.FarePublications)),
    ('Routes', 65, (SELECT COUNT_BIG(*) FROM farelang.Routes)),
    ('Trips', 65, (SELECT COUNT_BIG(*) FROM farelang.Trips)),
    ('Stops', 1152, (SELECT COUNT_BIG(*) FROM farelang.Stops)),
    ('StopTimes', 1642, (SELECT COUNT_BIG(*) FROM farelang.StopTimes)),
    ('TripDistanceReadings', 26, (SELECT COUNT_BIG(*) FROM farelang.TripDistanceReadings)),
    ('TripServiceReviews', 0, (SELECT COUNT_BIG(*) FROM farelang.TripServiceReviews)),
    ('route_stops', 26, (SELECT COUNT_BIG(*) FROM farelang.route_stops)),
    ('reviewed_route_stops', 26, (SELECT COUNT_BIG(*) FROM farelang.reviewed_route_stops));
SELECT Dataset, Expected, Actual FROM @counts ORDER BY Dataset;
IF EXISTS (SELECT 1 FROM @counts WHERE Actual <> Expected)
    THROW 51991, 'Table or view counts differ from the approved snapshot.', 1;

IF EXISTS (
    SELECT * FROM (VALUES (0, 14.00, 2.00), (1, 17.00, 2.40)) AS expected(Vehicle, BaseFare, RatePerKm)
    EXCEPT
    SELECT r.JeepneyType, r.BaseFare, r.RatePerKm
    FROM farelang.FareRules AS r
    JOIN farelang.FareMatrixVersions AS v ON v.Id = r.FareMatrixVersionEntityId
    WHERE v.VersionNumber = 1 AND v.Status = 1 AND v.EffectiveDate = '20260928'
      AND v.Revision IS NULL AND v.CreatedBy IS NULL
      AND v.CreatedAtUtc IS NULL AND v.UpdatedAtUtc IS NULL
)
    THROW 51992, 'Expected published v1 with the original metadata and rates for both vehicles.', 1;

-- Count visits, including revisits. A gap in the source sequence is valid.
IF (SELECT COUNT(DISTINCT r.route_id) FROM farelang.Routes AS r
    JOIN farelang.Trips AS t ON t.route_id = r.route_id) <> 65
    OR (SELECT COUNT(DISTINCT s.stop_id) FROM farelang.Stops AS s
        JOIN farelang.StopTimes AS v ON v.stop_id = s.stop_id) <> 1152
    OR EXISTS (SELECT 1 FROM farelang.Trips AS t
               LEFT JOIN farelang.StopTimes AS v ON v.trip_id = t.trip_id
               GROUP BY t.trip_id HAVING COUNT(v.stop_id) < 2)
    OR (SELECT SUM(n * (n - 1) / 2)
        FROM (SELECT COUNT_BIG(*) AS n FROM farelang.StopTimes GROUP BY trip_id) AS visits) <> 26971
    THROW 51993, 'Route coverage or the number of forward stop pairs changed.', 1;

-- The view verifies stop order. Each reading must also carry the same fingerprint
-- as its direction in the InitialSqlServer migration, even while estimates are withheld.
IF EXISTS (
    SELECT route_id, trip_id, stop_sequence, stop_id FROM farelang.route_stops
    EXCEPT
    SELECT d.route_id, d.trip_id, d.stop_sequence, d.stop_id
    FROM farelang.TripDistanceReadings AS d
    JOIN (VALUES
        (N'MJ_OSM_9279677', N'MJ_TR_9279677', '0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3'),
        (N'MJ_OSM_9279638', N'MJ_TR_9279638', '9f909c401d614a9de4a510da63607db38569d707c1670d80f4049c9d009a13f8')
    ) AS p(route_id, trip_id, fingerprint)
      ON p.route_id = d.route_id AND p.trip_id = d.trip_id AND p.fingerprint = d.trip_fingerprint
    WHERE d.confidence = N'Estimated' AND d.independent_source IS NULL
      AND d.reviewed_by IS NULL AND d.reviewed_at IS NULL AND d.valid_until IS NULL
)
    THROW 51994, 'A pilot reading is missing, mismatched or reviewed.', 1;

IF EXISTS (
    SELECT * FROM (VALUES (N'MJ_TR_9279677', 14, 11.997), (N'MJ_TR_9279638', 12, 11.473))
        AS expected(Trip, Visits, LastKm)
    EXCEPT
    SELECT trip_id, COUNT(*), MAX(cumulative_km)
    FROM (
        SELECT trip_id, stop_sequence, cumulative_km,
               LAG(cumulative_km) OVER (PARTITION BY trip_id ORDER BY stop_sequence) AS previous_km
        FROM farelang.TripDistanceReadings
    ) AS readings
    WHERE (stop_sequence = 1 AND cumulative_km = 0) OR cumulative_km > previous_km
    GROUP BY trip_id
)
    THROW 51995, 'Unexpected pilot sequence, distance progression or endpoint.', 1;

IF (SELECT COUNT(*) FROM farelang.reviewed_route_stops
    WHERE fare_eligible = 0 AND confidence = N'Not verified' AND cumulative_km IS NULL) <> 26
    THROW 51996, 'All 26 pilot estimates must remain withheld.', 1;

SELECT 'PASS' AS SnapshotChecks, 2953 AS PhysicalRows, 26 AS WithheldPilotVisits;
