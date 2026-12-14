import assert from 'node:assert/strict';

export function createWorksheet(trips) {
    return {
        attribution: '© OpenStreetMap contributors via Para, ODbL 1.0 (https://www.openstreetmap.org/copyright)',
        trips: trips.map(trip => ({
            ...trip,
            reviewedOn: '',
            reviewedBy: '',
            validUntil: '',
            operator: '',
            vehicleClass: '',
            serviceSource: '',
            serviceDatedOn: '',
            authorityRecord: '',
            operatorResolution: '',
            platformEvidence: '',
            classEvidence: '',
            returnGapEvidence: '',
            serviceActive: false,
            operatorAndPlatformsConfirmed: false,
            fareClassConfirmed: false,
            ...(trip.tripId === 'MJ_TR_9279638' && { returnGapConfirmed: false }),
            readingsSource: '',
            method: '',
            measuredOn: '',
            measurementsConfirmed: false,
            independentSource: '',
            expectedKm: null,
            stops: trip.stops.map(stop => ({ ...stop, cumulativeKm: null }))
        }))
    };
}

// This checks a proposed set of measurements. Only a reviewer can verify the
// underlying sources, service path, vehicle class and independence of the total.
export function checkEvidence(trips, evidence, scope = 'both') {
    assert.ok(['both', 'service', 'distance'].includes(scope));
    assert.ok(Array.isArray(evidence?.trips) && evidence.trips.length === trips.length,
        'Supply one record for each pilot direction.');
    return trips.map(({ routeId, tripId, stops }) => {
        const trip = evidence.trips.find(t => t?.tripId === tripId);
        assert.ok(trip?.routeId === routeId, `Check route and direction for ${tripId}.`);
        assert.ok(Array.isArray(trip.stops) && trip.stops.length === stops.length,
            `${tripId} needs exactly ${stops.length} stops.`);
        const required = [
            ...(scope === 'distance' ? [] : ['operator', 'serviceSource']),
            ...(scope === 'service' ? [] : ['readingsSource', 'method', 'independentSource'])
        ];
        for (const field of required) {
            assert.ok(typeof trip[field] === 'string' && trip[field].trim(), `${tripId} needs ${field}.`);
        }
        if (scope !== 'service')
            assert.ok(trip.independentSource.trim().toLowerCase() !== trip.readingsSource.trim().toLowerCase(),
                `${tripId} needs an independent source for the end-to-end distance.`);
        if (scope !== 'distance')
            assert.ok(['Air-conditioned Modern', 'Electric'].includes(trip.vehicleClass),
                `Check vehicle eligibility for ${tripId}.`);
        const date = trip.reviewedOn;
        assert.ok(typeof date === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(date) &&
            Date.parse(date + 'T00:00:00+08:00') <= Date.now() && new Date(date).toISOString().slice(0, 10) === date,
            `${tripId} needs a valid review date through today in Manila (YYYY-MM-DD).`);

        for (const [i, stop] of stops.entries()) {
            const row = trip.stops[i];
            assert.ok(row?.sequence === stop.sequence && row.stopId === stop.stopId && row.name === stop.name,
                `Check ${tripId} stop ${stop.sequence} against the original platform and order.`);
            if (scope === 'service') continue;
            assert.ok(Number.isFinite(row.cumulativeKm) && row.cumulativeKm >= 0 &&
                (i === 0 || row.cumulativeKm > trip.stops[i - 1].cumulativeKm),
                `Check cumulative kilometers at ${tripId} stop ${stop.sequence}.`);
        }
        if (scope === 'service') return { tripId };
        const km = trip.stops.at(-1).cumulativeKm - trip.stops[0].cumulativeKm;
        // Allow floating-point subtraction noise only. Never round into a fare band.
        assert.ok(Number.isFinite(trip.expectedKm) && trip.expectedKm >= 1 && trip.expectedKm <= 50 &&
            Math.abs(km - trip.expectedKm) < 1e-9,
            `Check the independent 1–50 km total for ${tripId} against the readings.`);
        return { tripId, km: trip.expectedKm };
    });
}
