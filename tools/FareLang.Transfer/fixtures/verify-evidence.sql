\set ON_ERROR_STOP on
BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;
SET LOCAL search_path = pg_catalog;
SELECT current_database(), current_user, current_setting('default_transaction_read_only') AS default_ro,
       current_setting('transaction_read_only') AS active_ro, current_setting('transaction_isolation') AS isolation;
DO $check$
DECLARE
    pilot_ok integer;
BEGIN
    IF current_database() <> 'farelang99_fixture' OR session_user <> 'farelang99_reader'
       OR current_user <> session_user OR inet_server_addr() IS DISTINCT FROM inet '127.0.0.1'
       OR inet_client_addr() IS DISTINCT FROM inet '127.0.0.1' OR inet_server_port() IS DISTINCT FROM 5432
       OR current_setting('default_transaction_read_only') <> 'on'
       OR current_setting('transaction_read_only') <> 'on'
       OR current_setting('transaction_isolation') <> 'repeatable read'
       OR current_setting('server_encoding') <> 'UTF8' THEN
        RAISE EXCEPTION 'Unexpected session';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname=current_user AND rolcanlogin AND NOT rolinherit)
       OR EXISTS (SELECT FROM pg_database WHERE datname=current_database() AND datdba=current_user::regrole)
       OR EXISTS (SELECT FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
                  WHERE n.nspname IN ('public','farelang') AND
                  (c.relowner=current_user::regrole OR
                   (c.relkind='S' AND has_sequence_privilege(c.oid,'UPDATE,USAGE'))))
       OR (SELECT count(*) FROM pg_class c WHERE c.oid IN
          ('farelang.trip_distance_readings'::regclass,'farelang.trip_service_reviews'::regclass)
          AND row_security_active(c.oid)) <> 2 THEN
        RAISE EXCEPTION 'Unexpected ownership, sequence rights, role attributes or RLS';
    END IF;
    IF (SELECT array_agg(route_id) FROM public.routes
        WHERE route_id NOT IN ('MJ_OSM_9279677','MJ_OSM_9279638')
        AND route_id NOT IN (SELECT 'FL99_TEST_R_' || lpad(i::text,3,'0') FROM generate_series(1,63) g(i)))
        IS DISTINCT FROM ARRAY['FL99_TEST_R_064']
       OR (SELECT array_agg(trip_id) FROM public.trips WHERE route_id='FL99_TEST_R_064')
          IS DISTINCT FROM ARRAY['FL99_TEST_T_064']
       OR (SELECT array_agg(stop_id ORDER BY stop_sequence) FROM public.stop_times WHERE trip_id='FL99_TEST_T_064')
          IS DISTINCT FROM ARRAY['FL99_TEST_S_064A','FL99_TEST_S_064B','FL99_TEST_S_064A']
       OR EXISTS (SELECT FROM public.stop_times WHERE trip_id <> 'FL99_TEST_T_064'
                  AND stop_id IN ('FL99_TEST_S_064A','FL99_TEST_S_064B'))
       OR (SELECT count(*) FROM farelang.trip_distance_readings WHERE route_id='FL99_TEST_R_064'
           AND trip_id='FL99_TEST_T_064' AND stop_id='FL99_TEST_S_064A') <> 1
       OR (SELECT count(*) FROM farelang.trip_service_reviews WHERE route_id='FL99_TEST_R_064'
           AND trip_id='FL99_TEST_T_064') <> 1 THEN
        RAISE EXCEPTION 'Unexpected control records';
    END IF;
    WITH pins(r,t,n,h,eligible) AS (VALUES
       ('MJ_OSM_9279677','MJ_TR_9279677',14,'0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3',true),
       ('MJ_OSM_9279638','MJ_TR_9279638',12,'9f909c401d614a9de4a510da63607db38569d707c1670d80f4049c9d009a13f8',false)
    ), raw AS (
       SELECT t.route_id,t.trip_id,count(*) AS visits,
         encode(sha256(convert_to(jsonb_agg(jsonb_build_array(
           v.stop_sequence,v.stop_id,s.stop_name,s.stop_lat::numeric,s.stop_lon::numeric)
           ORDER BY v.stop_sequence)::text,'UTF8')),'hex') AS digest
       FROM public.trips t JOIN public.stop_times v USING(trip_id) JOIN public.stops s USING(stop_id)
       GROUP BY t.route_id,t.trip_id
    )
    SELECT count(*) INTO pilot_ok FROM pins p JOIN raw a ON a.route_id=p.r AND a.trip_id=p.t
    JOIN farelang.trip_service_reviews b ON b.route_id=p.r AND b.trip_id=p.t AND b.trip_fingerprint=p.h
    WHERE a.visits=p.n AND a.digest=p.h AND b.service_active AND b.fare_eligible AND b.vehicle_class='Electric'
      AND b.reviewed_at <= statement_timestamp() AND (b.valid_until > statement_timestamp())=p.eligible
      AND p.n=(SELECT count(*) FROM farelang.trip_distance_readings d
          JOIN farelang.reviewed_route_stops v USING(route_id,trip_id,stop_sequence,stop_id)
          WHERE d.route_id=p.r AND d.trip_id=p.t AND d.trip_fingerprint=p.h
            AND d.confidence='Estimated' AND d.cumulative_km=(d.stop_sequence-1)*0.123456789
            AND v.fare_eligible=p.eligible AND
            CASE WHEN p.eligible THEN d.reviewed_by='fixture' AND d.reviewed_at<=statement_timestamp()
              AND d.valid_until>statement_timestamp() AND v.cumulative_km=d.cumulative_km AND v.confidence='Estimated'
            ELSE d.reviewed_by IS NULL AND d.reviewed_at IS NULL AND d.valid_until IS NULL
              AND v.cumulative_km IS NULL AND v.confidence='Not verified' END);
    IF pilot_ok <> 2 THEN RAISE EXCEPTION 'Pilot fingerprint or review evidence mismatch'; END IF;
    IF NOT EXISTS (SELECT FROM farelang.trip_distance_readings WHERE route_id='FL99_TEST_R_001'
       AND trip_id='FL99_TEST_T_001' AND confidence='Verified' AND valid_until<=statement_timestamp())
       THEN RAISE EXCEPTION 'Missing expired evidence'; END IF;
    RAISE NOTICE 'PASS: reader, RLS, control 064, both raw fingerprints and review evidence';
END;
$check$;
ROLLBACK;
