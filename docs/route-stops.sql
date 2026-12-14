-- BE-05. Example PostgreSQL view for the backend owner to adapt after import.
-- This file is documentation. The application never creates or updates this view.
-- Replace the example source relation and column names with your reviewed dataset.
-- Expose only curated NCR jeepney trips. The runtime role needs SELECT on the view.
--
-- One row per ordered stop. Keep vehicle constant on each (route_id, trip_id).
-- Use exact vehicle values 'Modern' or 'Traditional' from the dataset.
-- Use unique nonnegative sequence numbers per trip. IDs and names are required
-- and at most 128 characters. Reuse a stop ID only for the same name and location.
-- Coordinates are WGS84 decimal degrees within the map envelope
-- (14.350..14.785 latitude and 120.930..121.150 longitude).
--
-- cumulative_km is the nonnegative running distance along the trip in kilometers.
-- Set confidence explicitly to 'Verified' for a checked reading, 'Estimated' for
-- a documented estimate, or 'Not verified' for missing or unsupported readings.
-- Keep the supporting source and review history in the private dataset.
-- No verification is inferred from stop order, vehicle names or coordinates.
-- The weakest reading from boarding to alighting determines the displayed status.
-- Missing, non-increasing, unknown or unsupported (outside 1..50 km) distances
-- return 'Not verified' and no price. A return journey needs a matching trip.
--
-- Limit this offline snapshot to 2,000 readings and 5,000 candidate pairs
-- (sum of n * (n - 1) / 2 for n readings on each trip, before deduplication).
-- Select complete trips, never LIMIT individual stops. Larger feeds need partitioning.

CREATE VIEW farelang.route_stops AS
SELECT
    route_id::text             AS route_id,
    trip_id::text              AS trip_id,
    jeepney_type::text         AS vehicle,
    stop_sequence::integer     AS stop_sequence,
    stop_id::text              AS stop_id,
    stop_name::text            AS stop_name,
    stop_lat::double precision AS latitude,
    stop_lon::double precision AS longitude,
    cumulative_km::numeric     AS cumulative_km,
    distance_confidence::text  AS confidence
FROM transit.reviewed_jeepney_stops;

-- Check the snapshot size before enabling it on the backend.
WITH trips AS (
    SELECT route_id, trip_id, count(*) AS n
    FROM farelang.route_stops
    GROUP BY route_id, trip_id
)
SELECT sum(n) AS stop_readings, sum(n * (n - 1) / 2) AS candidate_pairs
FROM trips;
