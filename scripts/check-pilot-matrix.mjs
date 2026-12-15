// BE-04 baseline. No credentials, local worksheets, database writes or approvals.
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { validSnapshot, matchJourney } from '../FareLang/FareLang/wwwroot/js/calculator-data.js';
import { guideEntry } from '../FareLang/FareLang/wwwroot/js/route-guide.js';

const root = new URL(process.argv[2] ?? 'http://localhost:5020');
async function get(path) {
    const response = await fetch(new URL(path, root), { signal: AbortSignal.timeout(60000) });
    assert.equal(response.status, 200);
    assert.match(response.headers.get('cache-control') ?? '', /no-store/);
    return response;
}

// Integer arithmetic. Apply the discount before rounding to the nearest 25 centavos.
function prices(metres, baseCents, extraCents) {
    const cost = baseCents * 1000 + Math.max(0, metres - 4000) * extraCents;
    return [100, 80].map(percent => Math.floor((cost * percent + 1250000) / 2500000) / 4);
}

const data = await (await get('/api/routes')).json();
assert.ok(validSnapshot(data, 'database'));
assert.equal(data.version, 1, 'Re-audit the guides before changing this v1 baseline');
assert.equal(data.effectiveDate, '2026-09-28');
for (const [guide, base, extra] of [['Traditional', 1400, 200], ['EJeep', 1700, 240]]) {
    const html = await (await get('/FareMatrix/' + guide)).text();
    const rows = [...html.replace(/&#(?:x20b1|8369);/gi, "₱").matchAll(/<th scope="row">(\d+)<\/th><td>₱([\d.]+)<\/td><td>₱([\d.]+)<\/td>/g)];
    assert.equal(rows.length, 50);
    rows.forEach(([, km, regular, discounted], i) => {
        assert.equal(Number(km), i + 1);
        assert.deepEqual([Number(regular), Number(discounted)], prices(1000 * (i + 1), base, extra));
    });
}

const file = new URL('../FareLang/FareLang/Data/PilotMap.json', import.meta.url);
const { trips } = JSON.parse(await readFile(file, 'utf8'));
assert.equal(data.stops.length, 25);
assert.equal(data.journeys.length, 157);
let pairs = 0;
for (const { routeId, stops } of trips) {
    for (const [i, from] of stops.entries()) {
        assert.ok(data.stops.some(s => s.id === from.id && s.name === from.name &&
            s.lat === from.lat && s.lng === from.lng));
        for (const to of stops.slice(i + 1)) {
            const journey = matchJourney(data, from.id, to.id, 'Modern');
            assert.equal(journey.routeId, routeId);
            assert.equal(journey.confidence, 'Not verified');
            assert.equal(journey.fareEligible, false);
            assert.deepEqual([journey.distanceKm, journey.regularFare, journey.discountedFare], [null, null, null]);
            const row = guideEntry(journey, 'database');
            const metres = Math.round(1000 * to.km) - Math.round(1000 * from.km);
            assert.equal(row.confidence, 'Estimated');
            assert.equal(row.distance, metres / 1000);
            assert.equal(row.matrix, false);
            assert.deepEqual([row.regular, row.discounted], prices(metres, 1700, 240));
            pairs++;
        }
    }
}
assert.equal(pairs, 157);
console.log(root.origin, '· v1 · 200 guide amounts, 157 mapped intervals and 314 estimated fares matched.');
