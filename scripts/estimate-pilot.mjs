// Map estimates only. Map data © OpenStreetMap contributors via Para, ODbL 1.0.
import { createHash } from 'node:crypto';
import { pathToFileURL } from 'node:url';

const base = 'https://raw.githubusercontent.com/ParaOrg/Para/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1';
// Platform IDs in stop_sequence order from the checked BE-04 export. Cross-check
// IDs, names and coordinates against the installed view's ordered trip digest.
const pilots = [
    {
        id: 9279677,
        hash: '238278510498ec3b6923e8f78e18ab1aa926f441fa5831d4b10774571f9d9630',
        fingerprint: '0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3',
        stops: [
            'S_91CCE5D094CE', 'S_67B12B7274CB', 'S_658F4CB9E97F', 'S_070733D43E0E',
            'S_4E98E10860FD', 'S_51A20C860490', 'S_C06417AFFF28', 'S_212C371356B6',
            'S_C8E4ED8F35A6', 'S_2BB076F9D80E', 'S_4C17DDB35A58', 'S_7FE6E9F68479',
            'S_7E6207C1AD57', 'S_1ED20FFCC505'
        ]
    },
    {
        id: 9279638,
        hash: 'fb6c3c2f170d6b4d95bb12ada7a7938a99c6531c3574e4d0b4f3259ee9d1a4d2',
        fingerprint: '9f909c401d614a9de4a510da63607db38569d707c1670d80f4049c9d009a13f8',
        stops: [
            'S_20A62E9B0A1B', 'S_1D3D4D5117F7', 'S_BF58E4B0DACF', 'S_CDD5A5E66157',
            'S_3824893A988B', 'S_5623EE4E3817', 'S_7C3816431AA3', 'S_D19C00F4EE31',
            'S_40A8B8CDFFB2', 'S_9A47CC1B7A19', 'S_D4B31FE4C16A', 'S_91CCE5D094CE'
        ]
    }
];

const sha256 = value => createHash('sha256').update(value).digest('hex');
const rad = Math.PI / 180;

function metres([x, y], [lng, lat]) {
    const a = Math.sin((lat - y) * rad / 2) ** 2 +
        Math.cos(lat * rad) * Math.cos(y * rad) * Math.sin((lng - x) * rad / 2) ** 2;
    return 2 * 6371008.8 * Math.asin(Math.sqrt(a));
}

// Specific to the NCR pilot. A near tie at the same bend is harmless, but a
// loop or close parallel road at a different distance needs manual review.
export function estimate(line, platforms) {
    return project(line, platforms).map(({ cumulative_km, offset_m }) => ({ cumulative_km, offset_m }));
}

function project(line, platforms) {
    if (line.length < 2 || platforms.length < 2 ||
        [...line, ...platforms].some(([x, y]) => !Number.isFinite(x) || !Number.isFinite(y) ||
            x < 120.93 || x > 121.15 || y < 14.35 || y > 14.785))
        throw new Error('Invalid NCR geometry or platform coordinates');

    let length = 0;
    const segments = line.slice(1).map((end, i) => {
        const start = line[i];
        const size = metres(start, end);
        if (size === 0) throw new Error('Duplicate line vertex');
        const segment = { start, end, size, before: length, index: i };
        length += size;
        return segment;
    });

    let first, previous;
    return platforms.map(([x, y], i) => {
        // Local equirectangular projection for the fraction along each line
        // segment. Use spherical segment lengths for the distance travelled.
        const scale = Math.cos(y * rad);
        const candidates = segments.map(({ start: [a, b], end: [c, d], size, before, index }) => {
            const dx = (c - a) * scale, dy = d - b;
            const fraction = ((x - a) * scale * dx + (y - b) * dy) / (dx * dx + dy * dy);
            const t = Math.max(0, Math.min(1, fraction));
            const offset = metres([a + t * (c - a), b + t * dy], [x, y]);
            return { along: before + t * size, offset, index, point: [b + t * dy, a + t * (c - a)] };
        }).sort((a, b) => a.offset - b.offset);

        const best = candidates[0];
        if (best.offset > 25) throw new Error('Platform too far from line at stop ' + (i + 1));
        if (candidates.some(p => p.offset <= best.offset + 10 && Math.abs(p.along - best.along) > 25))
            throw new Error('Ambiguous projection at stop ' + (i + 1));
        if (i === 0) first = best.along;
        const m = Math.round(best.along - first);
        if (i > 0 && m <= previous) throw new Error('Non-increasing distance at stop ' + (i + 1));
        previous = m;
        return { point: best.point, index: best.index, cumulative_km: m / 1000, offset_m: Math.round(best.offset * 10) / 10 };
    });
}

// Leaflet uses [lat, lng]. Clip to each platform projection, preserving all
// intervening turns and omitting duplicate vertices at segment boundaries.
export function pathLegs(line, platforms) {
    const visits = project(line, platforms);
    return visits.slice(1).map((end, i) => {
        const start = visits[i];
        const turns = line.slice(start.index + 1, end.index + 1).map(([x, y]) => [y, x]);
        return [start.point, ...turns, end.point]
            .map(pair => pair.map(n => +n.toFixed(7)))
            .filter(([y, x], j, all) => !j || y !== all[j - 1][0] || x !== all[j - 1][1]);
    });
}

export async function loadPilotDirection(tripId) {
    const pilot = pilots.find(p => 'MJ_TR_' + p.id === tripId);
    if (!pilot) throw new Error('Unknown pilot trip');
    return loadPilot(pilot);
}

async function loadPilot({ id, hash, fingerprint, stops }, paths) {
    const source = base + '/r' + id + '.json';
    const response = await fetch(source, { signal: AbortSignal.timeout(30000) });
    if (!response.ok) throw new Error('HTTP ' + response.status + ' for ' + source);
    const bytes = await response.bytes();
    if (sha256(bytes) !== hash) throw new Error('Source hash changed for ' + id);
    const record = JSON.parse(new TextDecoder().decode(bytes));
    if (record.id !== id || record.stops.length !== stops.length) throw new Error('Unexpected trip ' + id);

    // Replicate the PostgreSQL jsonb text for these two reviewed arrays.
    const rows = record.stops.map(([role, lng, lat, name], i) => {
        const expected = i === 0 ? 'platform_entry_only' : i === stops.length - 1 ? 'platform_exit_only' : 'platform';
        if (role !== expected) throw new Error('Unexpected platform access on ' + id);
        return '[' + [i + 1, stops[i], name, lat, lng].map(v => JSON.stringify(v)).join(', ') + ']';
    });
    if (sha256('[' + rows.join(', ') + ']') !== fingerprint) throw new Error('BE-04 trip mismatch for ' + id);
    const platforms = record.stops.map(([, x, y]) => [x, y]);
    const distances = estimate(record.line, platforms);
    if (paths) paths.set('MJ_TR_' + id, pathLegs(record.line, platforms));
    return stops.map((stop_id, i) => ({
        route_id: 'MJ_OSM_' + id, trip_id: 'MJ_TR_' + id, stop_sequence: i + 1, stop_id,
        stop_name: record.stops[i][3], lat: record.stops[i][2], lng: record.stops[i][1],
        trip_fingerprint: fingerprint, ...distances[i],
        confidence: 'Estimated', source, method: 'Platform projection along Para line, Haversine segments (v1)'
    }));
}

// Generate an insert-only script from the pinned inputs. The database must match
// all 26 visits before commit. Never accept review/eligibility fields as input.
function stageSql({ attribution, readings }) {
    const data = readings.map(({ route_id, trip_id, trip_fingerprint, stop_sequence,
        stop_id, cumulative_km, source, method }) =>
        ({ route_id, trip_id, trip_fingerprint, stop_sequence, stop_id, cumulative_km, source, method }));
    return `-- ${attribution}
-- BE-18. Draft only. Stop on an existing reading or a changed pilot.
BEGIN;
SET LOCAL standard_conforming_strings = on;
DO $stage$
DECLARE
    staged integer;
BEGIN
    WITH trips AS (
        SELECT route_id, trip_id,
               encode(sha256(convert_to(jsonb_agg(jsonb_build_array(
                   stop_sequence, stop_id, stop_name, latitude::numeric, longitude::numeric
               ) ORDER BY stop_sequence)::text, 'UTF8')), 'hex') AS trip_fingerprint
        FROM farelang.route_stops GROUP BY route_id, trip_id
    ), estimates AS (
        SELECT * FROM jsonb_to_recordset('${JSON.stringify(data).replaceAll("'", "''")}'::jsonb)
            AS e(route_id text, trip_id text, trip_fingerprint text, stop_sequence integer,
                 stop_id text, cumulative_km numeric, source text, method text)
    )
    INSERT INTO farelang.trip_distance_readings
        (route_id, trip_id, trip_fingerprint, stop_sequence, stop_id, cumulative_km, confidence, source, method)
    SELECT e.route_id, e.trip_id, e.trip_fingerprint, e.stop_sequence, e.stop_id,
           e.cumulative_km, 'Estimated', e.source, e.method
    FROM estimates e
    JOIN trips t USING (route_id, trip_id, trip_fingerprint)
    JOIN farelang.route_stops p USING (route_id, trip_id, stop_sequence, stop_id);
    GET DIAGNOSTICS staged = ROW_COUNT;
    IF staged <> 26 OR (SELECT count(*) FROM farelang.reviewed_route_stops) <> 26
       OR EXISTS (SELECT FROM farelang.reviewed_route_stops
                  WHERE cumulative_km IS NOT NULL OR confidence <> 'Not verified' OR fare_eligible)
    THEN RAISE EXCEPTION 'Check pilot, service and review state before staging'; END IF;
END $stage$;
COMMIT;`;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    if (process.argv.length > 3 || (process.argv.length === 3 && !['--sql', '--map'].includes(process.argv[2])))
        throw new Error('Usage: node scripts/estimate-pilot.mjs [--sql | --map]');
    const paths = new Map();
    const trips = await Promise.all(pilots.map(p => loadPilot(p, paths)));
    const pilot = {
        attribution: '© OpenStreetMap contributors via Para, https://www.openstreetmap.org/copyright (ODbL 1.0)',
        readings: trips.flat()
    };
    // Public route geometry only. No private review data, eligibility or fares.
    if (process.argv[2] === '--map') {
        console.log(JSON.stringify({
            attribution: pilot.attribution,
            trips: trips.map(rows => ({
                routeId: rows[0].route_id, tripId: rows[0].trip_id, source: rows[0].source,
                stops: rows.map(r => ({ id: r.stop_id, name: r.stop_name, lat: r.lat, lng: r.lng,
                    km: r.cumulative_km })),
                legs: paths.get(rows[0].trip_id)
            }))
        }, null, 2).replace(/\[\s+(14\.\d+),\s+(12[01]\.\d+)\s+\]/g, '[$1, $2]'));
    } else console.log(process.argv[2] === '--sql' ? stageSql(pilot) : JSON.stringify(pilot, null, 2));
}
