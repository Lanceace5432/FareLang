-- BE-04 development pilot. See BE-04.md for evidence and setup.
-- Run once after the farelang schema and the owner's public tables exist.
-- Existing views are deliberately left alone. No raw transit rows are written.
BEGIN;

CREATE VIEW farelang.route_stops AS
WITH reviewed(route_id, trip_id, fingerprint) AS (
    -- SHA-256 of each complete ordered trip in the reviewed 2026-12-14 export.
    VALUES
        ('MJ_OSM_9279677', 'MJ_TR_9279677', -- Plaza Lawton to PITX
         '0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3'),
        ('MJ_OSM_9279638', 'MJ_TR_9279638', -- PITX to Plaza Lawton
         '9f909c401d614a9de4a510da63607db38569d707c1670d80f4049c9d009a13f8')
), readings AS (
    SELECT p.route_id, p.trip_id, st.stop_sequence, st.stop_id,
           s.stop_name, s.stop_lat, s.stop_lon
    FROM reviewed p
    JOIN public.routes r ON r.route_id = p.route_id
    JOIN public.trips t ON t.route_id = r.route_id AND t.trip_id = p.trip_id
    JOIN public.stop_times st ON st.trip_id = t.trip_id
    LEFT JOIN public.stops s ON s.stop_id = st.stop_id
), actual AS (
    -- Include broken joins in the digest. A missing, changed or extra reading
    -- excludes its entire direction, even if it changes after installation.
    SELECT route_id, trip_id,
           encode(sha256(convert_to(jsonb_agg(jsonb_build_array(
               stop_sequence, stop_id, stop_name, stop_lat::numeric, stop_lon::numeric
           ) ORDER BY stop_sequence)::text, 'UTF8')), 'hex') AS fingerprint
    FROM readings
    GROUP BY route_id, trip_id
)
SELECT route_id, trip_id, 'Modern'::text AS vehicle, stop_sequence, stop_id,
       stop_name, stop_lat AS latitude, stop_lon AS longitude,
       -- This import has no fare-distance readings or confirmed fare class.
       NULL::numeric AS cumulative_km, 'Not verified'::text AS confidence
FROM readings
JOIN actual USING (route_id, trip_id)
JOIN reviewed USING (route_id, trip_id, fingerprint);

REVOKE ALL ON farelang.route_stops FROM PUBLIC;

-- Require both directions on installation. Count pairs before deduplication,
-- using the same 2,000 reading and 5,000 pair limits as RouteSnapshot.Build.
DO $$
DECLARE
    readings bigint;
    pairs bigint;
BEGIN
    SELECT coalesce(sum(n), 0), coalesce(sum(n * (n - 1) / 2), 0)
    INTO readings, pairs
    FROM (
        SELECT count(*) AS n FROM farelang.route_stops GROUP BY route_id, trip_id
    ) trips;

    IF readings > 2000 OR pairs > 5000 THEN
        RAISE EXCEPTION 'Route snapshot exceeds limits (% readings, % pairs)', readings, pairs;
    END IF;
    IF readings <> 26 OR pairs <> 157 THEN
        RAISE EXCEPTION 'Check the BE-04 import. Expected 26 readings and 157 pairs, got % and %', readings, pairs;
    END IF;
END $$;

COMMIT;
