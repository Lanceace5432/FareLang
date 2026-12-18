-- Read-only evidence for #123. Select the isolated acceptance copy in SSMS.
-- These four counts are a scope check. They do not replace #103 reconciliation.
SET NOCOUNT ON;
SELECT (SELECT COUNT_BIG(*) FROM farelang.Routes) AS Routes,
       (SELECT COUNT_BIG(*) FROM farelang.Trips) AS Trips,
       (SELECT COUNT_BIG(*) FROM farelang.Stops) AS Stops,
       (SELECT COUNT_BIG(*) FROM farelang.StopTimes) AS OrderedVisits,
       (SELECT COUNT(DISTINCT route_id) FROM farelang.reviewed_route_stops) AS ReviewedDirections;

-- Show what was imported separately from what the calculator's SQL view exposes.
-- The second direction is the return service. The third is outside the pilot.
WITH targets AS (
    SELECT * FROM (VALUES (1,N'MJ_OSM_9279677'),(2,N'MJ_OSM_9279638'),(3,N'MJ_OSM_15094000'))
        AS requested(display_order, route_id)
), visits AS (
    SELECT t.route_id, t.trip_id, st.stop_sequence, s.stop_name,
        ROW_NUMBER() OVER (PARTITION BY t.trip_id ORDER BY st.stop_sequence) AS first_pos,
        ROW_NUMBER() OVER (PARTITION BY t.trip_id ORDER BY st.stop_sequence DESC) AS last_pos
    FROM farelang.Trips AS t
    JOIN farelang.StopTimes AS st ON st.trip_id = t.trip_id
    JOIN farelang.Stops AS s ON s.stop_id = st.stop_id
    JOIN targets AS r ON r.route_id = t.route_id
), visible AS (
    SELECT route_id, trip_id, COUNT_BIG(*) AS reviewed_visits
    FROM farelang.reviewed_route_stops GROUP BY route_id, trip_id
)
SELECT r.route_id AS Direction, v.trip_id AS Trip,
       MAX(CASE WHEN v.first_pos=1 THEN v.stop_name END) AS FromStop,
       MAX(CASE WHEN v.last_pos=1 THEN v.stop_name END) AS ToStop,
       COUNT_BIG(v.stop_sequence) AS ImportedVisits,
       COALESCE(w.reviewed_visits,0) AS ReviewedVisits
FROM targets AS r
LEFT JOIN visits AS v ON v.route_id=r.route_id
LEFT JOIN visible AS w ON w.route_id=v.route_id AND w.trip_id=v.trip_id
GROUP BY r.display_order,r.route_id,v.trip_id,w.reviewed_visits
ORDER BY r.display_order,v.trip_id;
