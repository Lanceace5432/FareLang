-- Apply once as the owner of the installed BE-04 pilot. No raw transit rows,
-- source view, or existing grants change. Older backends keep their null fares.
BEGIN;
SET LOCAL search_path = pg_catalog, farelang;

CREATE TABLE farelang.trip_distance_readings (
    route_id text NOT NULL,
    trip_id text NOT NULL,
    trip_fingerprint text NOT NULL CHECK (trip_fingerprint ~ '^[0-9a-f]{64}$'),
    stop_sequence integer NOT NULL CHECK (stop_sequence >= 1),
    stop_id text NOT NULL CHECK (stop_id ~ '[^[:space:]]'),
    cumulative_km numeric NOT NULL CHECK (
        CASE WHEN stop_sequence = 1 THEN cumulative_km = 0
             ELSE cumulative_km > 0 AND cumulative_km < 'Infinity'::numeric END
    ),
    confidence text NOT NULL CHECK (confidence IN ('Estimated', 'Verified')),
    source text NOT NULL CHECK (source ~ '[^[:space:]]'),
    method text NOT NULL CHECK (method ~ '[^[:space:]]'),
    independent_source text,
    reviewed_by text,
    reviewed_at timestamptz,
    valid_until timestamptz,
    PRIMARY KEY (route_id, trip_id, trip_fingerprint, stop_sequence),
    -- Map estimates alone never qualify as independent evidence.
    CHECK (confidence <> 'Verified' OR (
        independent_source IS NOT NULL AND independent_source ~ '[^[:space:]]'
        AND btrim(independent_source) <> btrim(source)
    )),
    -- A candidate omits all three review fields. The view checks currency at read time.
    CHECK (num_nonnulls(reviewed_by, reviewed_at, valid_until) = 0 OR (
        num_nonnulls(reviewed_by, reviewed_at, valid_until) = 3
        AND reviewed_by ~ '[^[:space:]]' AND isfinite(reviewed_at)
        AND isfinite(valid_until) AND valid_until > reviewed_at
    ))
);

CREATE TABLE farelang.trip_service_reviews (
    route_id text NOT NULL,
    trip_id text NOT NULL,
    trip_fingerprint text NOT NULL CHECK (trip_fingerprint ~ '^[0-9a-f]{64}$'),
    operator_name text NOT NULL CHECK (operator_name ~ '[^[:space:]]'),
    vehicle_class text NOT NULL CHECK (vehicle_class ~ '[^[:space:]]'),
    service_active boolean NOT NULL,
    fare_eligible boolean NOT NULL DEFAULT false,
    source text NOT NULL CHECK (source ~ '[^[:space:]]'),
    reviewed_by text NOT NULL CHECK (reviewed_by ~ '[^[:space:]]'),
    reviewed_at timestamptz NOT NULL CHECK (isfinite(reviewed_at)),
    valid_until timestamptz NOT NULL CHECK (isfinite(valid_until) AND valid_until > reviewed_at),
    PRIMARY KEY (route_id, trip_id, trip_fingerprint),
    CHECK (NOT fare_eligible OR (
        service_active AND vehicle_class IN ('Air-conditioned Modern', 'Electric')
    ))
);

ALTER TABLE farelang.trip_distance_readings ENABLE ROW LEVEL SECURITY;
ALTER TABLE farelang.trip_service_reviews ENABLE ROW LEVEL SECURITY;

-- The original view already checks each complete direction against the pinned
-- BE-04 export. Bind both reviews to that same digest. A newly reviewed export
-- must never inherit old measurements simply because its IDs were reused.
CREATE VIEW farelang.reviewed_route_stops AS
WITH trips AS (
    SELECT route_id, trip_id,
           encode(sha256(convert_to(jsonb_agg(jsonb_build_array(
               stop_sequence, stop_id, stop_name, latitude::numeric, longitude::numeric
           ) ORDER BY stop_sequence)::text, 'UTF8')), 'hex') AS trip_fingerprint
    FROM farelang.route_stops
    GROUP BY route_id, trip_id
), readings AS (
    SELECT p.route_id, p.trip_id, t.trip_fingerprint, p.vehicle, p.stop_sequence,
           p.stop_id, p.stop_name, p.latitude, p.longitude, d.cumulative_km, d.confidence,
           lag(d.cumulative_km) OVER (
               PARTITION BY p.route_id, p.trip_id ORDER BY p.stop_sequence
           ) AS previous_km
    FROM farelang.route_stops p
    JOIN trips t USING (route_id, trip_id)
    LEFT JOIN farelang.trip_distance_readings d
        ON (d.route_id, d.trip_id, d.trip_fingerprint, d.stop_sequence, d.stop_id)
         = (p.route_id, p.trip_id, t.trip_fingerprint, p.stop_sequence, p.stop_id)
       AND d.reviewed_at <= statement_timestamp() AND statement_timestamp() < d.valid_until
), checked AS (
    -- Keep all original stops. Publish distances only for a completely reviewed,
    -- strictly increasing direction. The backend still checks each interval.
    SELECT r.*, bool_and(
        cumulative_km IS NOT NULL AND
        (stop_sequence = 1 OR cumulative_km > previous_km)
    ) OVER (PARTITION BY route_id, trip_id) AS complete
    FROM readings r
)
SELECT c.route_id, c.trip_id, c.vehicle, c.stop_sequence, c.stop_id,
       c.stop_name, c.latitude, c.longitude,
       CASE WHEN c.complete THEN c.cumulative_km END AS cumulative_km,
       CASE WHEN c.complete THEN c.confidence ELSE 'Not verified' END AS confidence,
       coalesce(s.fare_eligible, false) AS fare_eligible
FROM checked c
LEFT JOIN farelang.trip_service_reviews s
    ON (s.route_id, s.trip_id, s.trip_fingerprint) = (c.route_id, c.trip_id, c.trip_fingerprint)
   AND s.reviewed_at <= statement_timestamp() AND statement_timestamp() < s.valid_until;

-- Clear inherited default grants on these three new objects, including any
-- Supabase defaults. Copy only explicit backend SELECT grants on the old view.
REVOKE ALL ON farelang.trip_distance_readings, farelang.trip_service_reviews,
    farelang.reviewed_route_stops FROM PUBLIC;
DO $$
DECLARE
    grantee_name text;
BEGIN
    FOR grantee_name IN
        SELECT DISTINCT r.rolname
        FROM pg_class c CROSS JOIN LATERAL aclexplode(c.relacl) a
        JOIN pg_roles r ON r.oid = a.grantee
        WHERE c.oid IN ('farelang.trip_distance_readings'::regclass,
                        'farelang.trip_service_reviews'::regclass,
                        'farelang.reviewed_route_stops'::regclass)
          AND a.grantee <> c.relowner
    LOOP
        EXECUTE format('REVOKE ALL ON farelang.trip_distance_readings,
            farelang.trip_service_reviews, farelang.reviewed_route_stops FROM %I', grantee_name);
    END LOOP;
    FOR grantee_name IN
        SELECT r.rolname
        FROM pg_class c CROSS JOIN LATERAL aclexplode(c.relacl) a
        JOIN pg_roles r ON r.oid = a.grantee
        WHERE c.oid = 'farelang.route_stops'::regclass AND a.privilege_type = 'SELECT'
          AND a.grantee <> c.relowner AND r.rolname NOT IN ('anon', 'authenticated')
    LOOP
        EXECUTE format('GRANT SELECT ON farelang.reviewed_route_stops TO %I', grantee_name);
    END LOOP;

    IF (SELECT count(*) FROM farelang.reviewed_route_stops) <> 26 OR
       (SELECT sum(n * (n - 1) / 2) FROM (
          SELECT count(*) n FROM farelang.reviewed_route_stops GROUP BY route_id, trip_id
       ) trips) <> 157 OR EXISTS (
           SELECT FROM farelang.reviewed_route_stops
           WHERE fare_eligible OR cumulative_km IS NOT NULL OR confidence <> 'Not verified'
       ) THEN
        RAISE EXCEPTION 'Expected the unpriced BE-04 pilot with 26 readings and 157 pairs';
    END IF;
END $$;
COMMIT;
