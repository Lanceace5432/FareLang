import test from 'node:test';
import assert from 'node:assert/strict';
import { validSnapshot, savedRoutes, fetchRoutes, matchJourney, labelStops, canShowFare } from '../FareLang/wwwroot/js/calculator-data.js';

const journey = {
    vehicle: 'Modern', originId: 'a', destinationId: 'b', routeId: 'M',
    confidence: 'Estimated', distanceKm: 10, regularFare: 31.50, discountedFare: 25
};
const snapshot = {
    source: 'database', version: 1, effectiveDate: '2026-09-28',
    stops: [
        { id: 'a', name: 'Stop A', lat: 14.618, lng: 121.04 },
        { id: 'b', name: 'Stop B', lat: 14.620, lng: 121.05 }
    ],
    journeys: [journey]
};

test('only an exact directed pair and vehicle can return a fare', () => {
    assert.equal(matchJourney(snapshot, 'a', 'b', 'Modern'), journey);
    assert.equal(matchJourney(snapshot, 'b', 'a', 'Modern'), undefined);
    assert.equal(matchJourney(snapshot, 'a', 'b', 'Traditional'), undefined);
});

test('same-name platforms keep their direction even when fares are unavailable', () => {
    const stops = [
        { id: 'a', name: 'Plaza Lawton' },
        { id: 'b', name: 'Museum' }, { id: 'c', name: 'PITX' },
        { id: 'd', name: 'PITX' }, { id: 'e', name: 'Museum' }
    ];
    const leg = (originId, destinationId, routeId) => ({
        originId, destinationId, routeId, vehicle: 'Modern',
        confidence: 'Not verified', distanceKm: null, regularFare: null, discountedFare: null
    });
    const journeys = [
        leg('a', 'b', 'out'), leg('a', 'c', 'out'), leg('b', 'c', 'out'),
        leg('d', 'e', 'back'), leg('d', 'a', 'back'), leg('e', 'a', 'back')
    ];
    const options = labelStops({ stops, journeys });
    assert.deepEqual(options.map(s => s.label), [
        'Plaza Lawton', 'Museum (toward PITX)', 'PITX (arrival)',
        'PITX (departure)', 'Museum (toward Plaza Lawton)'
    ]);
    assert.deepEqual(options.map(s => s.id), stops.map(s => s.id));
    assert.equal(matchJourney({ journeys }, options[2].id, 'a', 'Modern'), undefined);
    assert.equal(matchJourney({ journeys }, options[3].id, 'a', 'Modern').routeId, 'back');
});

test('platforms with the same role remain distinguishable regardless of stop order', () => {
    const stops = [{ id: 'b', name: 'End' }, { id: 'a', name: 'End' }, { id: 'c', name: 'Start' }];
    const journeys = ['a', 'b'].map(destinationId => ({ ...journey, originId: 'c', destinationId }));
    const options = labelStops({ stops, journeys });
    assert.deepEqual(options.map(s => s.label), ['End (arrival) (b)', 'End (arrival) (a)', 'Start']);
    assert.equal(stops[0].label, undefined);
});

test('distance confidence and fares must agree before displaying or saving', () => {
    const valid = changes => validSnapshot({ ...snapshot, journeys: [{ ...journey, ...changes }] }, 'database');
    assert.ok(valid({ confidence: 'Verified' }));
    assert.ok(valid({ confidence: 'Estimated' }));
    assert.ok(valid({ confidence: 'Not verified', distanceKm: null, regularFare: null, discountedFare: null }));
    for (const changes of [
        { confidence: 'Not verified' }, { confidence: 'unknown' }, { distanceKm: null },
        { distanceKm: 51 }, { regularFare: null }, { discountedFare: -1 }, { originId: 'missing' }
    ]) assert.equal(valid(changes), false);
    assert.equal(validSnapshot({ ...snapshot, effectiveDate: '2026-02-31' }, 'database'), false);
    assert.equal(validSnapshot({ ...snapshot, stops: [...snapshot.stops, ...snapshot.stops] }, 'database'), false);
});

test('a matched distance can be displayed without authorizing a fare', () => {
    const valid = row => validSnapshot({ ...snapshot, journeys: [row] }, 'database');
    const pending = { ...journey, fareEligible: false, regularFare: null, discountedFare: null };
    for (const confidence of ['Estimated', 'Verified']) {
        const row = { ...pending, confidence };
        assert.ok(valid(row));
        assert.equal(canShowFare(row, 'database'), false);
        assert.equal(valid({ ...row, regularFare: 31.50 }), false);
        assert.equal(valid({ ...row, fareEligible: true }), false);
    }
    const noReading = { ...pending, confidence: 'Not verified', distanceKm: null, fareEligible: true };
    assert.ok(valid(noReading));
    assert.equal(canShowFare(noReading, 'database'), false);
    for (const fareEligible of [false, 'true', 1, null]) {
        const row = { ...journey, fareEligible };
        assert.equal(valid(row), false);
        assert.equal(canShowFare(row, 'database'), false);
    }
    assert.ok(valid({ ...journey, fareEligible: true }));
    assert.ok(canShowFare({ ...journey, fareEligible: true }, 'database'));
});

test('legacy cached trips retain stop matching without implying fare eligibility', () => {
    assert.ok(validSnapshot(snapshot, 'database'));
    assert.equal(canShowFare(journey, 'database'), false);
    assert.equal(canShowFare(journey, 'demo'), true);
    assert.equal(canShowFare({ ...journey, fareEligible: false }, 'demo'), false);
    assert.equal(canShowFare(undefined, 'demo'), false);
});

test('network and validation failures preserve the last valid snapshot, isolated by source', async t => {
    const records = new Map();
    const previous = Object.getOwnPropertyDescriptor(globalThis, 'localStorage');
    const restore = previous ? () => Object.defineProperty(globalThis, 'localStorage', previous)
        : () => delete globalThis.localStorage;
    t.after(restore);
    Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: {
        getItem: key => records.get(key),
        setItem: (key, value) => records.set(key, value)
    } });

    assert.equal(savedRoutes('database'), null);
    const network = t.mock.method(globalThis, 'fetch', async (url, options) => {
        assert.equal(url, '/api/routes');
        assert.equal(options.credentials, 'omit');
        return Response.json(snapshot);
    });
    const saved = await fetchRoutes('database');
    assert.deepEqual(savedRoutes('database'), saved);
    assert.equal(savedRoutes('demo'), null);
    network.mock.mockImplementation(async () => Response.json({ ...snapshot, source: 'demo' }));
    await assert.rejects(fetchRoutes('database'), /Invalid route data/);
    network.mock.mockImplementation(async () => new Response(null, { status: 503 }));
    await assert.rejects(fetchRoutes('database'), /Routes unavailable/);
    network.mock.mockImplementation((url, { signal }) =>
        new Promise((resolve, reject) => signal.addEventListener('abort', () => reject(signal.reason))));
    await assert.rejects(fetchRoutes('database', 10), { name: 'AbortError' });
    assert.deepEqual(savedRoutes('database'), saved);

    records.set(records.keys().next().value, '{');
    assert.equal(savedRoutes('database'), null);
    localStorage.setItem = () => { throw new Error('Storage disabled'); };
    network.mock.mockImplementation(async () => Response.json(snapshot));
    assert.deepEqual((await fetchRoutes('database')).data, snapshot);
});
