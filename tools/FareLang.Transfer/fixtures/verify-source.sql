\set ON_ERROR_STOP on
-- Run as the reader, independently of the importer. No temp objects or writes.
BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;
DO $guard$
DECLARE
    visible integer[];
    selected integer[];
BEGIN
    IF current_database() <> 'farelang99_fixture' OR current_user <> 'farelang99_reader'
       OR session_user <> current_user OR inet_server_addr() IS DISTINCT FROM inet '127.0.0.1'
       OR inet_client_addr() IS DISTINCT FROM inet '127.0.0.1' OR inet_server_port() IS DISTINCT FROM 5432 THEN
        RAISE EXCEPTION 'Wrong fixture session';
    END IF;
    IF (SELECT array_agg(tag) FROM farelang.fixture_99) IS DISTINCT FROM ARRAY['farelang99-synthetic-v1']
       OR current_setting('default_transaction_read_only') <> 'on'
       OR has_database_privilege(current_database(), 'CREATE,TEMP')
       OR EXISTS (SELECT FROM pg_roles r WHERE r.rolname = current_user AND
           (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls OR
            EXISTS (SELECT FROM pg_auth_members WHERE member = r.oid)))
       OR EXISTS (SELECT FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
           WHERE n.nspname IN ('public','farelang') AND c.relkind IN ('r','v') AND
           (has_schema_privilege(n.oid,'CREATE') OR
            has_table_privilege(c.oid,'INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES') OR
            has_any_column_privilege(c.oid,'INSERT,UPDATE,REFERENCES'))) THEN
        RAISE EXCEPTION 'Wrong fixture marker or reader privileges';
    END IF;

    SELECT ARRAY[(SELECT count(*) FROM farelang."FareMatrixVersions"),
                  (SELECT count(*) FROM farelang."FareRules"),
                  (SELECT count(*) FROM farelang."FarePublications"),
                  (SELECT count(*) FROM public.routes), (SELECT count(*) FROM public.trips),
                  (SELECT count(*) FROM public.stops), (SELECT count(*) FROM public.stop_times),
                  (SELECT count(*) FROM farelang.trip_distance_readings),
                  (SELECT count(*) FROM farelang.trip_service_reviews)]::integer[] INTO visible;
    IF visible <> ARRAY[3,6,1,66,66,153,218,28,3] THEN
        RAISE EXCEPTION 'Unexpected source totals or incomplete reader visibility';
    END IF;
    WITH ids(route_id) AS (
        VALUES ('MJ_OSM_9279677'),('MJ_OSM_9279638')
        UNION ALL SELECT 'FL99_TEST_R_' || lpad(i::text,3,'0') FROM generate_series(1,63) AS i
    ), trips AS (SELECT trip_id FROM public.trips JOIN ids USING (route_id)),
    visits AS (SELECT stop_id FROM public.stop_times JOIN trips USING (trip_id))
    SELECT ARRAY[(SELECT count(*) FROM public.routes JOIN ids USING (route_id)),
                  (SELECT count(*) FROM trips), (SELECT count(DISTINCT stop_id) FROM visits),
                  (SELECT count(*) FROM visits),
                  (SELECT count(*) FROM farelang.trip_distance_readings JOIN ids USING (route_id)),
                  (SELECT count(*) FROM farelang.trip_service_reviews JOIN ids USING (route_id))]::integer[] INTO selected;
    IF selected <> ARRAY[65,65,151,215,27,2] THEN
        RAISE EXCEPTION 'Unexpected selected fixture counts';
    END IF;
    IF (SELECT count(*) FROM farelang.route_stops) <> 26 OR
       (SELECT count(*) FROM farelang.reviewed_route_stops) <> 26 OR
       (SELECT count(*) FROM farelang.reviewed_route_stops WHERE cumulative_km IS NOT NULL
          AND confidence = 'Estimated' AND fare_eligible AND trip_id = 'MJ_TR_9279677') <> 14 OR
       (SELECT count(*) FROM farelang.reviewed_route_stops WHERE cumulative_km IS NULL
          AND confidence = 'Not verified' AND NOT fare_eligible AND trip_id = 'MJ_TR_9279638') <> 12 THEN
        RAISE EXCEPTION 'Unexpected fixture pilot output';
    END IF;
    RAISE NOTICE 'Visible versions/rules/publications/routes/trips/stops/visits/distances/services %', visible;
    RAISE NOTICE 'Selected routes/trips/stops/visits/distances/services %', selected;
END;
$guard$;
ROLLBACK;
