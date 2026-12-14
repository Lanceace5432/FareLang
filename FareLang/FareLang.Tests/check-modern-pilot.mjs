// Opt-in BE-04 check against a running pilot and the two pinned Para records.
// Source data © OpenStreetMap contributors, ODbL 1.0. See docs/BE-04.md.
import assert from 'node:assert/strict';
import { readFile, writeFile } from 'node:fs/promises';
import { matchJourney, validSnapshot } from '../FareLang/wwwroot/js/calculator-data.js';
import { createWorksheet, checkEvidence } from './pilot-evidence.mjs';

const [origin, mode, file, ...extra] = process.argv.slice(2);
assert.ok(origin && !extra.length && (mode === undefined ||
    (['--template', '--field-sheet', '--evidence'].includes(mode) && file)),
    'Usage: node check-modern-pilot.mjs <backend-origin> [--template file | --field-sheet file.html | --evidence file]');
const source = 'https://raw.githubusercontent.com/ParaOrg/Para/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1';

async function readJson(url) {
    const response = await fetch(url, { signal: AbortSignal.timeout(30000) });
    assert.equal(response.status, 200, `HTTP ${response.status} from ${url}`);
    return response.json();
}

// Map diagnostic only. Never feed the line length into the fare calculator.
function lineLengthKm(line) {
    const rad = Math.PI / 180;
    let km = 0;
    for (let i = 1; i < line.length; i++) {
        const [lng, lat] = line[i];
        const [prevLng, prevLat] = line[i - 1];
        const a = Math.sin((lat - prevLat) * rad / 2) ** 2 +
            Math.cos(lat * rad) * Math.cos(prevLat * rad) * Math.sin((lng - prevLng) * rad / 2) ** 2;
        km += 2 * 6371.0088 * Math.asin(Math.sqrt(a));
    }
    return km;
}

const data = await readJson(new URL('/api/routes', origin));
assert.ok(validSnapshot(data, 'database'), 'Expected a valid backend snapshot');
assert.equal(data.stops.length, 25);
assert.equal(data.journeys.length, 157);

const lawton = 'S_91CCE5D094CE';
const pitxArrival = 'S_1ED20FFCC505';
const pitxDeparture = 'S_20A62E9B0A1B';
const trips = [];
for (const [id, start, end, count] of [
    [9279677, lawton, pitxArrival, 14],
    [9279638, pitxDeparture, lawton, 12]
]) {
    const record = await readJson(`${source}/r${id}.json`);
    assert.equal(record.id, id);
    assert.equal(record.stops.length, count);
    const ids = record.stops.map(([role, lng, lat, name], index) => {
        const expectedRole = index === 0 ? 'platform_entry_only'
            : index === count - 1 ? 'platform_exit_only' : 'platform';
        assert.equal(role, expectedRole);
        const matches = data.stops.filter(s => s.name === name && s.lat === lat && s.lng === lng);
        assert.equal(matches.length, 1, `Check stop ${index + 1} on ${id}`);
        return matches[0].id;
    });
    assert.equal(ids[0], start);
    assert.equal(ids.at(-1), end);
    assert.equal(new Set(ids).size, count);

    for (const [i, from] of ids.entries()) {
        for (const to of ids.slice(i + 1)) {
            const journey = matchJourney(data, from, to, 'Modern');
            assert.equal(journey?.routeId, `MJ_OSM_${id}`, `${from} to ${to}`);
            assert.equal(journey.confidence, 'Not verified');
            assert.equal(journey.distanceKm, null);
            assert.equal(journey.regularFare, null);
            assert.equal(journey.discountedFare, null);
        }
    }
    assert.equal(matchJourney(data, end, start, 'Modern'), undefined);
    trips.push({
        routeId: `MJ_OSM_${id}`,
        tripId: `MJ_TR_${id}`,
        stops: ids.map((stopId, i) => ({ sequence: i + 1, stopId, name: record.stops[i][3] }))
    });
    console.log(`Matched ${count} stops and ${count * (count - 1) / 2} unpriced journeys on ${id}.`);
    console.log(`Map geometry only · ${lineLengthKm(record.line).toFixed(3)} km`);
}

// Keep the private evidence local and separate from the unpriced API snapshot.
if (mode === '--field-sheet') {
    const template = await readFile(new URL('../../scripts/PilotFieldSheet.html', import.meta.url), 'utf8');
    const worksheet = JSON.stringify(createWorksheet(trips)).replaceAll('<', '\\u003c');
    await writeFile(file, template.replace('/*WORKSHEET*/', () => worksheet), { flag: 'wx' });
    console.log('Created a printable field sheet. Export any entries before closing it.');
} else if (mode === '--template') {
    await writeFile(file, JSON.stringify(createWorksheet(trips), null, 2) + '\n', { flag: 'wx' });
    console.log('Created a blank worksheet for both directions. Keep it outside Git.');
} else if (mode === '--evidence') {
    const evidence = JSON.parse(await readFile(file, 'utf8'));
    const results = checkEvidence(trips, evidence);
    for (const { tripId, km } of results) console.log(`${tripId} · candidate BE-05 distance ${km} km`);
    console.log('Consistency checks passed. Review the original sources before approving any fare.');
}
