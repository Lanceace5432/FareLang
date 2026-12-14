import assert from 'node:assert/strict';
import test from 'node:test';
import { checkEvidence, createWorksheet } from './pilot-evidence.mjs';

// Synthetic readings. The two platforms have the same name but different IDs.
const trips = [
    { routeId: 'out', tripId: 'A', stops: [
        { sequence: 1, stopId: 'a', name: 'Start' },
        { sequence: 2, stopId: 'b', name: 'Middle' },
        { sequence: 3, stopId: 'c', name: 'Terminal' }
    ] },
    { routeId: 'back', tripId: 'B', stops: [
        { sequence: 1, stopId: 'd', name: 'Terminal' },
        { sequence: 2, stopId: 'a', name: 'Start' }
    ] }
];

function sample() {
    const sheet = createWorksheet(trips);
    for (const [i, trip] of sheet.trips.entries()) {
        Object.assign(trip, {
            reviewedOn: '2026-01-02', operator: 'Test operator', vehicleClass: 'Electric',
            serviceSource: 'Service record', readingsSource: 'First run', method: 'Odometer',
            independentSource: 'Second run', expectedKm: [4.2, 3.8][i]
        });
        const readings = [[1.1, 3.6, 5.3], [0, 3.8]][i];
        for (const [j, stop] of trip.stops.entries()) stop.cumulativeKm = readings[j];
    }
    return sheet;
}

test('blank worksheet preserves platform order and never supplies distances', () => {
    const sheet = createWorksheet(trips);
    for (const trip of sheet.trips) {
        assert.equal(trip.expectedKm, null);
        for (const stop of trip.stops) assert.equal(stop.cumulativeKm, null);
    }
    assert.throws(() => checkEvidence(trips, sheet), /operator/);
});

test('subtracts each boarding reading and checks the two totals independently', () => {
    const sheet = sample();
    sheet.trips.reverse();
    assert.deepEqual(checkEvidence(trips, sheet), [{ tripId: 'A', km: 4.2 }, { tripId: 'B', km: 3.8 }]);
    sheet.trips[0].expectedKm = 4.2;
    assert.throws(() => checkEvidence(trips, sheet), /total for B/);
});

test('rejects absent or repeated directions, wrong routes and substituted platforms', () => {
    for (const change of [
        rows => rows.pop(),
        rows => rows[1] = rows[0],
        rows => rows[1].routeId = 'out',
        rows => rows[1].stops[0].stopId = 'c',
        rows => rows[0].stops[0].sequence = 2,
        rows => rows[0].stops.splice(1, 1)
    ]) {
        const sheet = sample();
        change(sheet.trips);
        assert.throws(() => checkEvidence(trips, sheet), /direction|platform|stops/);
    }
});

test('rejects missing, negative, repeated or decreasing readings even with a matching total', () => {
    for (const km of [null, '2', NaN, Infinity, -1, 1.1, 0, 5.3, 6]) {
        const sheet = sample();
        sheet.trips[0].stops[1].cumulativeKm = km;
        assert.throws(() => checkEvidence(trips, sheet), /cumulative kilometers/);
    }
});

test('rejects matching totals outside the supported fare range', () => {
    for (const km of [0.99, 50.01]) {
        const sheet = sample();
        sheet.trips[1].expectedKm = km;
        sheet.trips[1].stops[1].cumulativeKm = km;
        assert.throws(() => checkEvidence(trips, sheet), /total for B/);
    }
});

test('requires documented service, eligible class, dated readings and a separate cross-check', () => {
    for (const invalid of [
        { operator: ' ' }, { serviceSource: '' }, { vehicleClass: 'Modern' }, { method: '' },
        { reviewedOn: '2026-02-30' }, { reviewedOn: '2999-01-01' }, { readingsSource: null },
        { independentSource: 'First run ' }, { independentSource: '' }, { expectedKm: null }
    ]) {
        const sheet = sample();
        Object.assign(sheet.trips[1], invalid);
        assert.throws(() => checkEvidence(trips, sheet), /B\b/);
    }
});
