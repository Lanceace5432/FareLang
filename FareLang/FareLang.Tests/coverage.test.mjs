import test from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { batches } from '../FareLang/wwwroot/js/coverage-index.js';
import { exits, intervalKm, stopChoices, tripFare, visitStops } from '../FareLang/wwwroot/js/coverage.js';
import { estimate } from '../../scripts/estimate-pilot.mjs';

const held = [2474641, 2474642, 17787403, 17787404, 12244962, 9298951, 9298952,
    11483660, 10153665, 12244930, 9266696, 8226182];
const trips = new Map();
const totals = batches.map(({ path, integrity, routes }, i) => {
    const bytes = readFileSync(new URL('../FareLang/wwwroot' + path, import.meta.url));
    assert.equal('sha256-' + createHash('sha256').update(bytes).digest('base64'), integrity);
    assert.ok(bytes.byteLength < 50000);
    assert.equal(path, '/coverage/osm-20261206-' + (i + 1) + '.json');
    const data = JSON.parse(bytes);
    assert.deepEqual(data.trips.map(t => t.id), routes.map(t => t.id));
    let readings = 0, pairs = 0;
    for (const trip of data.trips) {
        assert.ok(!trips.has(trip.id) && !held.includes(trip.id));
        trips.set(trip.id, trip);
        readings += trip.visits.length;
        pairs += trip.visits.length * (trip.visits.length - 1) / 2;
    }
    return [data.trips.length, readings, pairs];
});

test('complete, unique, bounded trips match the reviewed six-batch plan', () => {
    assert.deepEqual(totals, [
        [10, 267, 4505], [9, 259, 4499], [15, 284, 4489],
        [11, 277, 4488], [10, 277, 4494], [10, 278, 4496]
    ]);
    assert.equal(trips.size, 65);
    for (const id of [9279677, 9279638]) assert.ok(batches[0].routes.some(r => r.id === id));
});

test('each map file has legal forward options and unpriced, in-bounds, named visits', () => {
    let estimated = 0;
    for (const trip of trips.values()) {
        const { visits, line } = trip;
        assert.ok(exits(visits, 0).length);
        for (const [i, visit] of visits.entries()) {
            assert.ok(visit.name.trim() && visit.lat >= 14.35 && visit.lat <= 14.785 &&
                visit.lng >= 120.93 && visit.lng <= 121.15);
            assert.match(visit.role, /^(platform|stop)(_(entry|exit)_only)?$/);
            assert.deepEqual(Object.keys(visit).sort(), ['lat', 'lng', 'metres', 'name', 'role']);
            for (const j of exits(visits, i)) {
                assert.ok(j > i && !visit.role.endsWith('exit_only') && !visits[j].role.endsWith('entry_only'));
                const km = intervalKm(trip, i, j);
                if (line) assert.ok(km > 0 && km <= 50);
                else assert.equal(km, null);
            }
        }
        if (line) {
            const km = estimate(line, visits.map(v => [v.lng, v.lat])).map(r => r.cumulative_km);
            assert.deepEqual(visits.map(v => v.metres / 1000), km);
            estimated++;
        } else assert.ok(trip.reason && visits.every(v => v.metres === null));
    }
    assert.equal(estimated, 46);
});

test('access restrictions, loops, pilot direction and unavailable geometry', () => {
    const out = trips.get(9279677), back = trips.get(9279638);
    assert.equal(intervalKm(out, 0, 13), 11.997);
    assert.equal(intervalKm(back, 0, 11), 11.473);
    assert.equal(intervalKm(out, 13, 0), null);
    assert.deepEqual(exits(trips.get(11381594).visits, 6), []);
    assert.ok(!exits(trips.get(14885771).visits, 0).includes(35));
    const loop = trips.get(21273269);
    assert.ok(!exits(loop.visits, 0).includes(loop.visits.length - 1));
    assert.equal(intervalKm(trips.get(15021438), 0, 15), null);
});

const published = { source: 'database', modernMapRates: { baseCents: 1700, extraCents: 240 } };

test('Details offers only boardable visits and reachable exits on all 65 directions', () => {
    for (const trip of trips.values()) {
        const stops = visitStops(trip);
        const choices = stopChoices(stops, [], trip);
        assert.equal(new Set(stops.map(s => s.label.toLowerCase())).size, stops.length);
        const origins = choices('origin');
        for (const stop of stops) {
            const allowed = exits(trip.visits, stop.index);
            assert.equal(origins.includes(stop), allowed.length > 0);
            assert.deepEqual(choices('destination', stop).map(s => s.index), allowed);
        }
    }
});

test('default stop menus respect directed SQL platform IDs, including destination-first selection', () => {
    const stops = [{ id: 'Dampa' }, { id: 'Ayala' }, { id: 'Aseana' }, { id: 'PITX' }];
    const choices = stopChoices(stops, [
        { originId: 'Dampa', destinationId: 'Ayala' },
        { originId: 'Ayala', destinationId: 'Aseana' },
        { originId: 'Ayala', destinationId: 'PITX' }
    ]);
    assert.deepEqual(choices('origin'), stops.slice(0, 2));
    assert.deepEqual(choices('destination'), stops.slice(1));
    assert.deepEqual(choices('destination', stops[1]), stops.slice(2));
    assert.equal(intervalKm(trips.get(9279677), 6, 11), 2.455);
});

test('the 44 additional directions use the published Modern rate at metre precision', () => {
    let directions = 0, priced = 0, held = 0;
    for (const trip of trips.values()) {
        if ([9279677, 9279638].includes(trip.id)) continue;
        if (trip.line) directions++;
        for (const [i, from] of trip.visits.entries()) {
            for (const j of exits(trip.visits, i)) {
                const { journey, quote } = tripFare(published, trip, i, j);
                if (!trip.line) {
                    assert.equal(quote, undefined);
                    held++;
                    continue;
                }
                const metres = trip.visits[j].metres - from.metres;
                const amount = 1700000 + Math.max(0, metres - 4000) * 240;
                const expected = pct => Math.floor((amount * pct + 1250000) / 2500000) / 4;
                assert.equal(journey.fareEligible, false);
                assert.equal(journey.routeId, 'MJ_OSM_' + trip.id);
                assert.equal(quote.confidence, 'Estimated');
                assert.equal(quote.mappedKm, metres / 1000);
                assert.equal(quote.regularFare, expected(100));
                assert.equal(quote.discountedFare, expected(80));
                priced++;
            }
        }
    }
    assert.deepEqual([directions, priced, held], [44, 21267, 5459]);
});

test('new rates replace both amounts and no fallback can price invalid trips', () => {
    const trip = trips.get(15094000);
    const quote = data => tripFare(data, trip, 0, 37).quote;
    assert.deepEqual(quote(published), { confidence: 'Estimated', mappedKm: 13.316,
        regularFare: 39.25, discountedFare: 31.50 });
    assert.deepEqual(quote({ ...published, modernMapRates: { baseCents: 2000, extraCents: 300 } }),
        { confidence: 'Estimated', mappedKm: 13.316, regularFare: 48, discountedFare: 38.25 });
    for (const data of [null, { source: 'database' }, { ...published, source: 'demo' },
        { ...published, modernMapRates: { baseCents: 1700, extraCents: -240 } }])
        assert.equal(quote(data), undefined);
    for (const [id, a, b] of [[15094000, 37, 0], [15094000, 1, 1], [11381594, 6, 7],
        [14885771, 0, 35], [9279677, 0, 13], [9279638, 0, 11]])
        assert.equal(tripFare(published, trips.get(id), a, b).quote, undefined);
});
