import test from 'node:test';
import assert from 'node:assert/strict';
import { validSnapshot, savedRoutes, fetchRoutes, fetchFares, matchJourney, labelStops, journeyPath, canShowFare, fareForStops } from '../FareLang/wwwroot/js/calculator-data.js';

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

// Synthetic increasing prices make a wrong distance index visible.
const column = base => Array.from({ length: 500 }, (_, i) => base + i * 0.25);
const estimateFares = {
    Traditional: { regular: column(14), discounted: column(11.25) },
    Modern: { regular: column(17), discounted: column(13.5) }
};

test('an unmatched selection uses the chosen vehicle table without claiming a route', () => {
    const data = { ...snapshot, estimateFares };
    const college = { id: 'b', lat: 14.53996, lng: 120.98827 };
    const seaside = { id: 'a', lat: 14.54358, lng: 120.98773 };
    assert.equal(fareForStops(data, college, seaside, 'Traditional').quote, undefined);
    {
        const vehicle = 'Modern';
        const { journey, quote } = fareForStops(data, college, seaside, vehicle);
        assert.equal(journey, undefined);
        assert.equal(quote.confidence, 'Estimated');
        assert.ok(Math.abs(quote.straightLineKm - 0.407) < 0.001);
        assert.equal(quote.regularFare, estimateFares[vehicle].regular[3]);
        assert.equal(quote.discountedFare, estimateFares[vehicle].discounted[3]);
    }
});

test('eligible fares take priority and pending journeys keep their own distance and status', () => {
    const [a, b] = snapshot.stops;
    const select = row => fareForStops({ ...snapshot, estimateFares, journeys: [row] }, a, b, 'Modern');
    const approved = { ...journey, fareEligible: true };
    assert.equal(select(approved).quote, approved);
    const pending = { ...journey, fareEligible: false, regularFare: null, discountedFare: null };
    const result = select(pending);
    assert.equal(result.journey, pending);
    assert.equal(result.quote.straightLineKm, null);
    assert.equal(result.quote.regularFare, estimateFares.Modern.regular[99]);
    assert.equal(pending.regularFare, null);
    const unknown = { ...pending, distanceKm: null, confidence: 'Not verified' };
    assert.ok(select(unknown).quote.straightLineKm > 1);
    assert.equal(unknown.distanceKm, null);
});

test('mapped fares use server precision without granting distance or vehicle approval', () => {
    const [a,b] = snapshot.stops;
    const mapEstimate = {distanceKm: 11.473, regularFare: 35, discountedFare: 28};
    const row = { ...journey, fareEligible: false, confidence: 'Not verified', distanceKm: null,
        regularFare: null, discountedFare: null, mapEstimate };
    const data = { ...snapshot, estimateFares, journeys: [row] };
    assert.ok(validSnapshot(data, 'database'));
    const { journey: result, quote } = fareForStops(data, a, b, 'Modern');
    assert.equal(result, row);
    assert.equal(result.fareEligible, false);
    assert.equal(result.distanceKm, null);
    assert.deepEqual(quote, { mappedKm: 11.473, regularFare: 35, discountedFare: 28, confidence: 'Estimated' });
    assert.ok(fareForStops(data, b, a, 'Modern').quote.straightLineKm);
    assert.equal(fareForStops(data, a, b, 'Traditional').quote, undefined);
    const line = [[a.lat, a.lng], [14.619, 121.043], [b.lat, b.lng]];
    const mapped = { ...data, paths: { M: { stopIds: ['a', 'b'], legs: [line] } } };
    const traditional = fareForStops(mapped, a, b, 'Traditional');
    assert.equal(traditional.journey, undefined);
    assert.deepEqual(traditional.path.line, line);
    assert.equal(traditional.quote.mappedKm, 11.473);
    assert.equal(traditional.quote.regularFare, estimateFares.Traditional.regular[114]);
    assert.equal(traditional.quote.discountedFare, estimateFares.Traditional.discounted[114]);
    assert.equal(fareForStops(mapped, b, a, 'Traditional').quote, undefined);
    for (const change of [{distanceKm: 0}, {distanceKm: 51}, {discountedFare: 36}, {regularFare: null}]) {
        assert.equal(validSnapshot({...data, journeys: [{...row, mapEstimate: {...mapEstimate, ...change}}]},
            'database'), false);
    }
    assert.equal(validSnapshot({...data, journeys: [{...journey, mapEstimate}]}, 'database'), false);
});

test('invalid selections and old snapshots never create estimates', () => {
    const data = { ...snapshot, estimateFares };
    const [a, b] = snapshot.stops;
    for (const destination of [null, a, { ...a, id: 'b' }, { ...b, lat: a.lat + 0.5 }]) {
        assert.equal(fareForStops(data, a, destination, 'Traditional').quote, undefined);
    }
    assert.equal(fareForStops(snapshot, a, b, 'Modern').quote, undefined);
    const close = { ...a, id: 'b', lat: a.lat + 0.0001 };
    assert.equal(fareForStops(data, a, close, 'Traditional').quote, undefined);
});

test('manual quotes require a complete published table from the requested source', async t => {
    const data = { source: 'database', version: 1, effectiveDate: '2026-09-28', estimateFares };
    const request = t.mock.method(globalThis, 'fetch', async () => Response.json(data));
    assert.deepEqual((await fetchFares('database')).data, data);
    const [url, options] = request.mock.calls[0].arguments;
    assert.equal(url, '/api/fares');
    assert.equal(options.credentials, 'omit');
    assert.equal(options.cache, 'no-store');
    assert.equal(await fetchFares('demo'), null);
    request.mock.mockImplementation(async () => Response.json({ ...data, estimateFares: {} }));
    assert.equal(await fetchFares('database'), null);
    request.mock.mockImplementation(async () => new Response(null, { status: 503 }));
    assert.equal(await fetchFares('database'), null);
});

test('malformed estimate tables are rejected before caching', () => {
    const valid = tables => validSnapshot({ ...snapshot, estimateFares: tables }, 'database');
    assert.ok(valid(estimateFares));
    for (const invalid of [null, {}, { Modern: estimateFares.Modern }]) assert.equal(valid(invalid), false);
    for (const changes of [{ regular: [14] }, { discounted: column(20) }, { regular: column(0) },
        { discounted: column(10).reverse() }, { regular: column(Infinity) }]) {
        assert.equal(valid({ ...estimateFares, Modern: { ...estimateFares.Modern, ...changes } }), false);
    }
});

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

test('short rides preserve reviewed kilometers and matrix fares need both approvals', () => {
    const ride = { ...journey, distanceKm: 0.407, confidence: 'Verified', fareEligible: true,
        regularFare: 17, discountedFare: 13.5, isMatrixFare: true };
    const data = { ...snapshot, estimateFares, journeys: [ride] };
    const valid = changes => validSnapshot({ ...data, journeys: [{ ...ride, ...changes }] }, 'database');
    assert.ok(valid({}));
    assert.equal(fareForStops(data, ...snapshot.stops, 'Modern').quote, ride);
    for (const change of [{ distanceKm: 0 }, { distanceKm: -1 }, { confidence: 'Estimated' },
        { distanceKm: 4.01 }, { fareEligible: undefined }, { isMatrixFare: 'true' },
        { fareEligible: false, regularFare: null, discountedFare: null }]) assert.equal(valid(change), false);
    assert.ok(valid({ distanceKm: 4.01, isMatrixFare: false }));
    assert.ok(valid({ fareEligible: false, regularFare: null, discountedFare: null, isMatrixFare: false }));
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
    network.mock.mockImplementation(async (url, options) => {
        assert.equal(url, '/api/routes?currentFareVersion=1');
        assert.equal(options.cache, 'no-store');
        assert.equal(options.credentials, 'omit');
        return new Response(null, { status: 204 });
    });
    assert.equal(await fetchRoutes('database', 20000, 1), null);
    assert.deepEqual(savedRoutes('database'), saved);
    network.mock.mockImplementation(async () => Response.json({ ...snapshot, source: 'demo' }));
    await assert.rejects(fetchRoutes('database'), /Invalid route data/);
    network.mock.mockImplementation(async () => new Response(null, { status: 503 }));
    await assert.rejects(fetchRoutes('database'), /Routes unavailable/);
    for (const empty of [{ stops: [] }, { journeys: [] }]) {
        network.mock.mockImplementation(async () => Response.json({ ...snapshot, ...empty }));
        await assert.rejects(fetchRoutes('database'), { cause: 'urn:farelang:no-routes' });
    }
    network.mock.mockImplementation(async () => new Response(null, { status: 204 }));
    await assert.rejects(fetchRoutes('database'), { cause: 'urn:farelang:no-routes' });
    network.mock.mockImplementation(async () => Response.json({ type: 'urn:farelang:no-fares' }, { status: 503 }));
    await assert.rejects(fetchRoutes('database'), { cause: 'urn:farelang:no-fares' });
    assert.deepEqual(savedRoutes('database'), saved);
    network.mock.mockImplementation((url, { signal }) =>
        new Promise((resolve, reject) => signal.addEventListener('abort', () => reject(signal.reason))));
    await assert.rejects(fetchRoutes('database', 10), { name: 'AbortError' });
    assert.deepEqual(savedRoutes('database'), saved);

    const published = { ...snapshot, version: 2, estimateFares };
    network.mock.mockImplementation(async () => Response.json(published));
    const refreshed = await fetchRoutes('database', 20000, 1);
    assert.deepEqual(refreshed.data, published);
    assert.deepEqual(savedRoutes('database'), refreshed);

    // The old network can finish delivering a response after a reconnect.
    const stale = new AbortController();
    network.mock.mockImplementation(async () => ({
        ok: true,
        json: async () => { stale.abort(); return snapshot; }
    }));
    await assert.rejects(fetchRoutes('database', 20000, null, stale), { name: 'AbortError' });
    assert.deepEqual(savedRoutes('database'), refreshed);

    records.set(records.keys().next().value, '{');
    assert.equal(savedRoutes('database'), null);
    localStorage.setItem = () => { throw new Error('Storage disabled'); };
    network.mock.mockImplementation(async () => Response.json(snapshot));
    assert.deepEqual((await fetchRoutes('database')).data, snapshot);
});

test('paths are optional, bounded, continuous and clipped to the selected direction', () => {
    const a = [14.618, 121.04], b = [14.620, 121.05], c = [14.63, 121.08];
    const data = { ...snapshot, stops: [...snapshot.stops, { id: 'c', name: 'C', lat: c[0], lng: c[1] }],
        paths: { M: { stopIds: ['a', 'b', 'c'], legs: [[a, b], [b, c]] } } };
    assert.ok(validSnapshot(data, 'database'));
    assert.equal(journeyPath(snapshot, journey), null);
    assert.deepEqual(journeyPath(data, journey).line, [a, b]);
    assert.deepEqual(journeyPath(data, { ...journey, destinationId: 'c' }).line, [a, b, c]);
    assert.equal(journeyPath(data, { ...journey, originId: 'b', destinationId: 'a' }), null);
    assert.equal(journeyPath(data, { ...journey, vehicle: 'Traditional' }), null);
    for (const invalid of [{ stopIds: ['a', 'a', 'c'] }, { stopIds: ['a', 'b', 'd'] },
        { legs: [[a, b]] }, { legs: [[a, b], [a, c]] }, { legs: [[a, b], [b, [91, 0]]] }]) {
        assert.equal(validSnapshot({ ...data, paths: { M: { ...data.paths.M, ...invalid } } }, 'database'), false);
    }
});
