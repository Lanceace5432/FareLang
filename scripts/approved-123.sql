-- Run on the disposable restore before publication and after draft restoration.
SET NOCOUNT ON;
SELECT (SELECT COUNT(*) FROM farelang.Routes) AS Routes,
       (SELECT COUNT(*) FROM farelang.Trips) AS Trips,
       (SELECT COUNT(*) FROM farelang.Stops) AS Stops,
       (SELECT COUNT(*) FROM farelang.StopTimes) AS Visits,
       COUNT(*) AS VisibleVisits, SUM(CONVERT(int, fare_eligible)) AS Eligible
FROM farelang.reviewed_route_stops;

SELECT COUNT(*) AS ImportedVisits,
       (SELECT COUNT(*) FROM farelang.reviewed_route_stops WHERE route_id = 'MJ_OSM_15094000') AS VisibleVisits
FROM farelang.StopTimes s JOIN farelang.Trips t ON t.trip_id = s.trip_id
WHERE t.route_id = 'MJ_OSM_15094000';
