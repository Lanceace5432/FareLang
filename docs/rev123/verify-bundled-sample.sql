-- Read-only. Select the isolated database printed by --full-sample before running.
IF DB_NAME() NOT LIKE N'FareLangFullSample[_]%' OR OBJECT_ID('dbo.SampleDistances') IS NULL
    THROW 51001, 'Select the bundled sample database.', 1;

SET NOCOUNT ON;
SELECT 'Bundled sample' AS Dataset,
    (SELECT COUNT(*) FROM farelang.Routes) AS Routes,
    (SELECT COUNT(*) FROM farelang.Trips) AS Trips,
    (SELECT COUNT(*) FROM farelang.Stops) AS Stops,
    (SELECT COUNT(*) FROM farelang.StopTimes) AS Visits,
    (SELECT COUNT(*) FROM farelang.TripServiceReviews) AS ServiceReviews,
    (SELECT COUNT(*) FROM farelang.TripDistanceReadings) AS DistanceReviews;

SELECT route_id AS Direction, COUNT(*) AS Visits,
    MAX(CASE WHEN stop_sequence = 1 THEN stop_name END) AS Origin,
    MAX(CASE WHEN stop_sequence = 38 THEN stop_name END) AS Destination,
    CAST(MAX(cumulative_km) AS decimal(8,3)) AS Km,
    MIN(confidence) AS Confidence,
    MAX(CAST(fare_eligible AS int)) AS Eligible
FROM farelang.reviewed_route_stops
WHERE route_id = N'MJ_OSM_15094000'
GROUP BY route_id;

SELECT 'Bundled sample' AS Dataset, Step, ActionName AS [Action],
       Published, Drafts, LiveBase, DraftBase, Audits
FROM dbo.Check123
ORDER BY Step;
