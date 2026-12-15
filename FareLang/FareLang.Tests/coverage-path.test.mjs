import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { batches } from '../FareLang/wwwroot/js/coverage-index.js';
import { exits } from '../FareLang/wwwroot/js/coverage.js';
import { segmentLine } from '../FareLang/wwwroot/js/coverage-path.js';

const trips = batches.flatMap(({ path }) =>
    JSON.parse(readFileSync(new URL('../FareLang/wwwroot' + path, import.meta.url))).trips);

// Check the returned Leaflet points independently of the projection algorithm.
function metres([lat1, lon1], [lat2, lon2]) {
    const rad = Math.PI / 180;
    const dot = Math.sin(lat1 * rad) * Math.sin(lat2 * rad)
        + Math.cos(lat1 * rad) * Math.cos(lat2 * rad) * Math.cos((lon1 - lon2) * rad);
    return 6371008.8 * Math.acos(Math.min(1, dot));
}

test('all selectable paths align with their platforms and mapped distances', () => {
    let mapped = 0, unavailable = 0;
    for (const trip of trips) {
        for (const [i, from] of trip.visits.entries()) {
            for (const j of exits(trip.visits, i)) {
                const line = segmentLine(trip, i, j);
                if (!trip.line) {
                    assert.equal(line, null);
                    unavailable++;
                    continue;
                }
                const to = trip.visits[j];
                assert.ok(line.length >= 2);
                assert.ok(metres(line[0], [from.lat, from.lng]) < 25.01);
                assert.ok(metres(line.at(-1), [to.lat, to.lng]) < 25.01);
                let length = 0;
                for (let k = 1; k < line.length; k++) length += metres(line[k - 1], line[k]);
                assert.ok(Math.abs(length - (to.metres - from.metres)) < 2, trip.id + ' ' + i + ' → ' + j);
                mapped++;
            }
        }
    }
    assert.deepEqual([mapped, unavailable], [21424, 5459]);
});

test('the two pilot directions match the paths shipped with the calculator', () => {
    const pilot = JSON.parse(readFileSync(new URL('../FareLang/Data/PilotMap.json', import.meta.url)));
    for (const { tripId, legs } of pilot.trips) {
        const trip = trips.find(t => 'MJ_TR_' + t.id === tripId);
        for (const [i, leg] of legs.entries()) assert.deepEqual(segmentLine(trip, i, i + 1), leg);
        assert.deepEqual(segmentLine(trip, 0, legs.length), legs.flatMap((leg, i) => i ? leg.slice(1) : leg));
    }
});

test('invalid visits and rejected geometry never produce connecting lines', () => {
    const trip = trips.find(t => t.line);
    for (const [i, j] of [[1, 0], [0, 0], [-1, 2], [0, trip.visits.length], [0, 1.5]])
        assert.equal(segmentLine(trip, i, j), null);
    assert.equal(segmentLine({ ...trip, line: [trip.line[0], trip.line[0]] }, 0, 1), null);
});
