import assert from 'node:assert/strict';
import test from 'node:test';
import { prepareReview, reviewSql } from './review-pilot.mjs';

const rows = ['Terminal', 'Middle', 'End'].map((stop_name, i) => ({
    trip_id: 'MJ_TR_9279638', route_id: 'return', trip_fingerprint: '0'.repeat(64),
    stop_sequence: i + 1, stop_id: 'p' + i, stop_name, cumulative_km: i * 3,
    source: 'Map', method: 'Projection'
}));
const common = {
    tripId: rows[0].trip_id, routeId: 'return', reviewedBy: "A' $review$ B",
    reviewedOn: '2025-03-03', validUntil: '2099-01-01',
    stops: rows.map(r => ({ sequence: r.stop_sequence, stopId: r.stop_id, name: r.stop_name }))
};
const service = {
    ...common, operator: 'Fixture', serviceSource: 'Dispatch', serviceDatedOn: '2025-03-01',
    vehicleClass: 'Electric', serviceActive: true, operatorAndPlatformsConfirmed: true,
    authorityRecord: 'Fixture permit', operatorResolution: 'Dispatch matched the permit',
    platformEvidence: 'Survey of the departure and arrival bays', classEvidence: 'Fleet and posted guide',
    returnGapEvidence: 'Second visit confirmed express service',
    returnGapConfirmed: true, fareClassConfirmed: true
};
const distance = {
    ...common, measuredOn: '2025-03-02', readingsSource: 'Trip log', independentSource: 'Other run',
    method: 'Odometer', measurementsConfirmed: true, expectedKm: 6.25,
    stops: common.stops.map((s, i) => ({ ...s, cumulativeKm: [30.1, 33.1, 36.35][i] }))
};
const prepare = (trip, scope) => prepareReview(rows, { trips: [{ tripId: 'other' }, trip] }, scope);

test('service and distance sign-offs are independent, directional and owner-only', () => {
    const vehicle = reviewSql(prepare(service, 'service'));
    assert.match(vehicle, /INSERT INTO farelang.trip_service_reviews/);
    assert.doesNotMatch(vehicle, /UPDATE farelang.trip_distance_readings/);
    const readings = prepare(distance, 'distance');
    assert.equal(readings.visits[0].reading, 30.1);
    const sql = reviewSql(readings);
    assert.match(sql, /UPDATE farelang.trip_distance_readings/);
    assert.doesNotMatch(sql, /INSERT INTO farelang.trip_service_reviews/);
    for (const script of [vehicle, sql]) {
        assert.equal(script.split('$review$').length, 3);
        assert.equal(JSON.parse(script.split("r constant jsonb := '")[1].split("'::jsonb")[0]).reviewedBy,
            common.reviewedBy);
    }
});

test('unconfirmed class, operator, return gap or platform blocks the service', () => {
    for (const changes of [
        { vehicleClass: 'Modern' }, { serviceActive: false }, { fareClassConfirmed: 'true' },
        { operatorAndPlatformsConfirmed: false }, { returnGapConfirmed: undefined },
        { serviceDatedOn: '2025-03-04' }, { stops: common.stops.toReversed() }
    ]) assert.throws(() => prepare({ ...service, ...changes }, 'service'));
    assert.doesNotThrow(() => prepare({ ...service, vehicleClass: 'Air-conditioned Modern' }, 'service'));
});

test('draft projections, mismatched totals and missing sign-off cannot become measurements', () => {
    for (const changes of [
        { expectedKm: 6.24 }, { independentSource: ' TRIP LOG ' }, { measurementsConfirmed: false },
        { measuredOn: '2025-02-30' }, { readingsSource: 'Map' }, { method: 'Projection' },
        { independentSource: 'https://cualbondi.com/ph/r/w9279638/modern-jeepney-312-pitx-lawton/' },
        { readingsSource: 'https://www.openstreetmap.org/relation/9279677#map' },
        { independentSource: 'https://github.com/ParaOrg/Para/blob/main/public/data/osm-routes/v1/r9279638.json' },
        { expectedKm: 6, stops: common.stops.map((s, i) => ({ ...s, cumulativeKm: 30 + i * 3 })) }
    ]) assert.throws(() => prepare({ ...distance, ...changes }, 'distance'));
});

test('both reviews reject stale dates, missing reviewers and duplicate directions', () => {
    for (const [trip, scope] of [[service, 'service'], [distance, 'distance']]) {
        for (const changes of [{ validUntil: '2025-04-30' }, { validUntil: '2099-02-30' },
            { reviewedOn: '2999-03-03' }, { reviewedBy: '  ' }])
            assert.throws(() => prepare({ ...trip, ...changes }, scope));
        assert.throws(() => prepareReview(rows, { trips: [trip, trip] }, scope));
    }
});

test('a service review records the specific evidence behind each confirmation', () => {
    for (const key of ['authorityRecord', 'operatorResolution', 'platformEvidence', 'classEvidence', 'returnGapEvidence']) {
        assert.throws(() => prepare({ ...service, [key]: ' ' }, 'service'), new RegExp(key));
    }
    for (const serviceSource of ['https://pitx.ph/passengers-guide/transport/', 'Map',
        'https://www.openstreetmap.org/relation/9279638']) {
        assert.throws(() => prepare({ ...service, serviceSource }, 'service'), /dated service record/);
    }
    const timetable = 'https://busmaps.com/fil/philippines/public_transit-line-312-237387592-3926446738';
    assert.throws(() => prepare({ ...service, serviceSource: timetable }, 'service'), /different pattern/);
    for (const field of ['readingsSource', 'independentSource']) {
        assert.throws(() => prepare({ ...distance, [field]: timetable }, 'distance'), /different pattern/);
    }
    assert.doesNotThrow(() => prepare({ ...service, operatorResolution: timetable }, 'service'));
    const out = 'MJ_TR_9279677';
    const outbound = prepareReview(rows.map(r => ({ ...r, trip_id: out })), {
        trips: [{ ...service, tripId: out, returnGapConfirmed: false, returnGapEvidence: '' }]
    }, 'service');
    assert.equal(outbound.evidence.returnGapEvidence, undefined);
    assert.match(reviewSql(prepare(service, 'service')), /Second visit confirmed express service/);
});
