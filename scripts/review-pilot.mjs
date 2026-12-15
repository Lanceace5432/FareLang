// Prepare one owner-reviewed BE-19 or BE-20 transaction. Never connects to a DB.
import assert from 'node:assert/strict';
import { readFile, writeFile } from 'node:fs/promises';
import { pathToFileURL } from 'node:url';
import { checkEvidence } from '../FareLang/FareLang.Tests/pilot-evidence.mjs';
import { loadPilotDirection } from './estimate-pilot.mjs';

function date(value) {
    return typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value) &&
        Number.isFinite(Date.parse(value)) && new Date(value).toISOString().slice(0, 10) === value;
}

export function prepareReview(rows, sheet, scope) {
    assert.ok(scope === 'service' || scope === 'distance', 'Choose service or distance.');
    const { route_id: routeId, trip_id: tripId, trip_fingerprint: fingerprint } = rows[0];
    const stops = rows.map(r => ({ sequence: r.stop_sequence, stopId: r.stop_id, name: r.stop_name }));
    const matches = sheet.trips.filter(t => t?.tripId === tripId);
    checkEvidence([{ routeId, tripId, stops }], { trips: matches }, scope);
    const [t] = matches;
    assert.ok(typeof t.reviewedBy === 'string' && t.reviewedBy.trim(), 'Supply the reviewer.');
    assert.ok(date(t.validUntil) && Date.parse(t.validUntil + 'T00:00:00+08:00') > Date.now(),
        'Expiry must be a future Manila date (exclusive).');
    const observed = scope === 'service' ? t.serviceDatedOn : t.measuredOn;
    assert.ok(date(observed) && observed <= t.reviewedOn, 'Evidence must be dated on or before review.');
    const review = { routeId, tripId, fingerprint, reviewedBy: t.reviewedBy.trim(), reviewedOn: t.reviewedOn,
        validUntil: t.validUntil, observed };
    // Route 312 on BusMaps starts at the National Museum and has 34 stops.
    // Keep it in the variant notes, never as evidence for these exact trips.
    const otherPattern = /busmaps\.com\/(?:[a-z-]+\/)?philippines\/public_transit-line-312-237387592-3926446738\b/i;
    const sources = scope === 'service' ? [t.serviceSource] : [t.readingsSource, t.independentSource];
    assert.ok(!sources.some(source => otherPattern.test(source)),
        'The 34-stop route 312 timetable describes a different pattern. Check the pilot platforms.');
    if (scope === 'service') {
        for (const key of ['serviceActive', 'operatorAndPlatformsConfirmed', 'fareClassConfirmed',
            ...(tripId === 'MJ_TR_9279638' ? ['returnGapConfirmed'] : [])])
            assert.equal(t[key], true, 'Missing confirmation for ' + key);
        // A terminal directory or a mirror of the mapped relation alone cannot
        // attest dispatch, vehicle class or the current franchise.
        const referenceOnly = /(?:pitx\.ph\/(?:passengers-guide|routes-guide)|openstreetmap\.org\/relation|osm-routes\/v1|cualbondi\.com\/ph\/r)/i;
        assert.ok(!referenceOnly.test(t.serviceSource) && t.serviceSource.trim() !== rows[0].source,
            'Supply a dated service record. Keep general references in the reconciliation notes.');
        const evidence = {};
        for (const field of ['authorityRecord', 'operatorResolution', 'platformEvidence', 'classEvidence',
            ...(tripId === 'MJ_TR_9279638' ? ['returnGapEvidence'] : [])]) {
            assert.ok(typeof t[field] === 'string' && t[field].trim(), 'Supply ' + field);
            evidence[field] = t[field].trim();
        }
        return { ...review, operator: t.operator.trim(), vehicleClass: t.vehicleClass,
            source: t.serviceSource.trim(), evidence };
    }

    assert.equal(t.measurementsConfirmed, true, 'Check the original measurements and independent total.');
    const visits = rows.map((r, i) => ({
        seq: r.stop_sequence, id: r.stop_id, draft: r.cumulative_km, reading: t.stops[i].cumulativeKm
    }));
    // Mirrors of the two OSM relations can have different URLs and rounded
    // lengths. Neither is independent mileage. Other sources still need review.
    const mapRecord = /(?:openstreetmap\.org\/relation\/|cualbondi\.com\/ph\/r\/w|osm-routes\/v1\/r)(?:9279677|9279638)\b/i;
    assert.ok(visits.some(v => Math.abs(v.reading - visits[0].reading - v.draft) > 1e-9) &&
        ![t.readingsSource, t.independentSource].some(s => s.trim() === rows[0].source || mapRecord.test(s)) &&
        t.method.trim() !== rows[0].method, 'Map projections cannot verify measured kilometers.');
    return { ...review, visits, expectedKm: t.expectedKm, source: t.readingsSource, method: t.method,
        independent: t.independentSource, draftSource: rows[0].source, draftMethod: rows[0].method };
}

// The database rechecks the pinned trip, currency, complete draft and resulting
// public view at execution time. No overwrite of existing reviews or partial commit.
export function reviewSql(review) {
    const distance = !!review.visits;
    const action = distance ? `
    UPDATE farelang.trip_distance_readings d
       SET cumulative_km = v.reading - (r->'visits'->0->>'reading')::numeric,
           confidence = 'Verified', source = r->>'source',
           method = (r->>'method') || ' (measured ' || (r->>'observed') || ')',
           independent_source = r->>'independent', reviewed_by = r->>'reviewedBy',
           reviewed_at = reviewed, valid_until = expiry
      FROM jsonb_to_recordset(r->'visits') AS v(seq int, id text, draft numeric, reading numeric)
     WHERE (d.route_id, d.trip_id, d.trip_fingerprint) = (rid, tid, fp)
       AND (d.stop_sequence, d.stop_id, d.cumulative_km) = (v.seq, v.id, v.draft)
       AND d.confidence = 'Estimated' AND d.reviewed_at IS NULL AND d.independent_source IS NULL
       AND d.source = r->>'draftSource' AND d.method = r->>'draftMethod';
    GET DIAGNOSTICS changed = ROW_COUNT;
    IF changed <> n OR (SELECT count(*) FROM farelang.reviewed_route_stops
         WHERE route_id = rid AND trip_id = tid AND confidence = 'Verified') <> n
       OR (SELECT max(cumulative_km) FROM farelang.reviewed_route_stops
           WHERE route_id = rid AND trip_id = tid) IS DISTINCT FROM (r->>'expectedKm')::numeric
    THEN RAISE EXCEPTION 'Check original draft, readings and independent total'; END IF;` : `
    INSERT INTO farelang.trip_service_reviews
        (route_id, trip_id, trip_fingerprint, operator_name, vehicle_class, service_active,
         fare_eligible, source, reviewed_by, reviewed_at, valid_until)
    VALUES (rid, tid, fp, r->>'operator', r->>'vehicleClass', true, true,
            (r->>'source') || ' (dated ' || (r->>'observed') || ') ' || (r->'evidence')::text,
            r->>'reviewedBy', reviewed, expiry);
    IF (SELECT count(*) FROM farelang.reviewed_route_stops
        WHERE route_id = rid AND trip_id = tid AND fare_eligible) <> n
    THEN RAISE EXCEPTION 'Service eligibility check failed'; END IF;`;

    // Keep the owner-readable JSON literal safe inside both SQL delimiters.
    const payload = JSON.stringify(review, null, 2).replaceAll("'", '\\u0027').replaceAll('$', '\\u0024');
    return `-- Private ${distance ? 'distance' : 'service'} review. Keep with the signed worksheet.
-- Map data © OpenStreetMap contributors via Para (ODbL 1.0).
BEGIN ISOLATION LEVEL REPEATABLE READ;
SET LOCAL search_path = pg_catalog;
SET LOCAL TIME ZONE 'Asia/Manila';
SET LOCAL standard_conforming_strings = on;
DO $review$
DECLARE
    r constant jsonb := '${payload}'::jsonb;
    rid constant text := r->>'routeId';
    tid constant text := r->>'tripId';
    fp constant text := r->>'fingerprint';
    reviewed constant timestamptz := (r->>'reviewedOn')::date;
    expiry constant timestamptz := (r->>'validUntil')::date;
    n int;
    changed int;
    actual text;
BEGIN
    SELECT count(*), encode(sha256(convert_to(jsonb_agg(jsonb_build_array(
        stop_sequence, stop_id, stop_name, latitude::numeric, longitude::numeric
    ) ORDER BY stop_sequence)::text, 'UTF8')), 'hex') INTO n, actual
    FROM farelang.route_stops WHERE route_id = rid AND trip_id = tid AND vehicle = 'Modern';
    IF actual IS DISTINCT FROM fp OR reviewed > statement_timestamp() OR expiry <= statement_timestamp()
    THEN RAISE EXCEPTION 'Pilot changed or review is not current'; END IF;
${action}
END $review$;
COMMIT;
`;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    const [file, tripId, scope, option, out, ...extra] = process.argv.slice(2);
    assert.ok(file && tripId && ['distance','service'].includes(scope) && !extra.length &&
        (!option || (option === '--sql' && out?.endsWith('.pilot-review.sql'))),
        'Usage: node scripts/review-pilot.mjs worksheet tripId service|distance [--sql new.pilot-review.sql]');
    const sheet = JSON.parse(await readFile(file, 'utf8'));
    const review = prepareReview(await loadPilotDirection(tripId), sheet, scope);
    if (review.visits) {
        console.table(review.visits.map(({seq, id, draft, reading}) => ({
            seq, id, draft, reading, deltaKm: +(reading - review.visits[0].reading - draft).toFixed(9)
        })));
    }
    console.log(tripId, scope, 'checks passed. Expires', review.validUntil, 'Manila time.');
    if (out) await writeFile(out, reviewSql(review), { flag: 'wx', mode: 0o600 });
}
