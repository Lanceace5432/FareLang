-- Isolated copy only. Run after route-stops.sql and pilot-distance-review.sql
-- on the BE-04 test import. Distances and service records below are fictional.
BEGIN;
SET LOCAL search_path = pg_catalog, farelang;
DO $$
DECLARE
    outbound constant text := 'MJ_TR_9279677';
    fingerprint constant text := '0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3';
    checked_at constant timestamptz := statement_timestamp() - interval '1 hour';
    expires constant timestamptz := statement_timestamp() + interval '1 day';
BEGIN
    IF EXISTS (SELECT FROM trip_distance_readings) OR EXISTS (SELECT FROM trip_service_reviews)
       OR (SELECT count(*) FROM reviewed_route_stops) <> 26 THEN
        RAISE EXCEPTION 'Start with the isolated BE-04 import and empty review tables';
    END IF;

    INSERT INTO trip_distance_readings
        (route_id, trip_id, trip_fingerprint, stop_sequence, stop_id,
         cumulative_km, confidence, source, method)
    SELECT route_id, trip_id, fingerprint, stop_sequence, stop_id,
           stop_sequence - 1, 'Estimated', 'Test only', 'Synthetic numbers'
    FROM route_stops WHERE trip_id = outbound;

    IF EXISTS (SELECT FROM reviewed_route_stops
               WHERE cumulative_km IS NOT NULL OR confidence <> 'Not verified' OR fare_eligible) THEN
        RAISE EXCEPTION 'Unreviewed estimates leaked';
    END IF;
    BEGIN
        UPDATE trip_distance_readings SET confidence = 'Verified';
        RAISE EXCEPTION 'Verified readings without independent evidence were accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    BEGIN
        UPDATE trip_distance_readings SET reviewed_by = 'Test';
        RAISE EXCEPTION 'Partial review was accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    UPDATE trip_distance_readings
    SET reviewed_by = 'Test', reviewed_at = checked_at, valid_until = expires;
    IF (SELECT count(*) FROM reviewed_route_stops WHERE trip_id = outbound
        AND cumulative_km = stop_sequence - 1 AND confidence = 'Estimated' AND NOT fare_eligible) <> 14
    THEN RAISE EXCEPTION 'Reviewed estimates should be visible without fare eligibility'; END IF;

    -- Each trial changes one field in isolation and then rolls it back.
    FOR i IN 1..5 LOOP
        BEGIN
            CASE i
                WHEN 1 THEN UPDATE trip_distance_readings SET stop_id = 'other' WHERE stop_sequence = 4;
                WHEN 2 THEN UPDATE trip_distance_readings SET trip_fingerprint = repeat('0',64) WHERE stop_sequence = 4;
                WHEN 3 THEN UPDATE trip_distance_readings SET valid_until = statement_timestamp() WHERE stop_sequence = 4;
                WHEN 4 THEN UPDATE trip_distance_readings SET cumulative_km = 2 WHERE stop_sequence = 4;
                WHEN 5 THEN DELETE FROM trip_distance_readings WHERE stop_sequence = 4;
            END CASE;
            IF (SELECT count(*) FROM reviewed_route_stops
                WHERE cumulative_km IS NULL AND confidence = 'Not verified') <> 26
            THEN RAISE EXCEPTION 'Invalid reading published for case %', i; END IF;
            RAISE SQLSTATE 'P8888';
        EXCEPTION WHEN SQLSTATE 'P8888' THEN NULL;
        END;
    END LOOP;

    UPDATE trip_distance_readings SET confidence = 'Verified', independent_source = 'Second fixture';
    INSERT INTO trip_service_reviews
        (route_id, trip_id, trip_fingerprint, operator_name, vehicle_class,
         service_active, fare_eligible, source, reviewed_by, reviewed_at, valid_until)
    VALUES ('MJ_OSM_9279677', outbound, fingerprint, 'Test', 'Electric',
            true, true, 'Test', 'Test', checked_at, expires);
    IF (SELECT count(*) FROM reviewed_route_stops WHERE trip_id = outbound AND fare_eligible
        AND confidence = 'Verified' AND cumulative_km = stop_sequence - 1) <> 14
       OR (SELECT count(*) FROM reviewed_route_stops WHERE trip_id <> outbound AND NOT fare_eligible
           AND confidence = 'Not verified' AND cumulative_km IS NULL) <> 12
       OR EXISTS (SELECT FROM route_stops WHERE cumulative_km IS NOT NULL OR confidence <> 'Not verified')
    THEN RAISE EXCEPTION 'Approval must apply only to the matching direction and new view'; END IF;
    BEGIN
        UPDATE trip_service_reviews SET service_active = false;
        RAISE EXCEPTION 'An inactive service retained fare eligibility';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    UPDATE trip_service_reviews SET valid_until = statement_timestamp();
    IF EXISTS (SELECT FROM reviewed_route_stops WHERE fare_eligible) THEN
        RAISE EXCEPTION 'Expired service retained fare eligibility';
    END IF;
END $$;
ROLLBACK;
