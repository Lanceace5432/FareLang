// This cache holds only the public snapshot. Never add a user's selections or location.
const key = source => 'farelang.routes.v1.' + source;
const hasText = value => typeof value === 'string' && value.trim().length > 0;
const positive = value => Number.isFinite(value) && value > 0;
const vehicles = ['Traditional', 'Modern'];
const maxTenths = 500;

function validEstimateTable(table) {
    const validColumn = column => Array.isArray(column) && column.length === maxTenths &&
        column.every((fare, i) => positive(fare) && (!i || fare >= column[i - 1]));
    return validColumn(table?.regular) && validColumn(table?.discounted) &&
        table.discounted.every((fare, i) => fare <= table.regular[i]);
}

// Integer metres keep fractional add-ons exact.
// Apply the 20% discount to the subtotal, then round each price to ₱0.25.
export function modernMapQuote(data, metres) {
    const rates = data?.modernMapRates;
    if (data?.source !== 'database' || !validMapRates(rates) ||
        !Number.isInteger(metres) || metres < 1 || metres > 50000) return null;
    const subtotal = rates.baseCents * 1000 + Math.max(0, metres - 4000) * rates.extraCents;
    // In thousandths of a centavo, one quarter peso is 25,000 units.
    const roundFare = fifths => Math.round(subtotal * fifths / (5 * 25000)) / 4;
    return {
        mappedKm: metres / 1000, confidence: 'Estimated',
        regularFare: roundFare(5), discountedFare: roundFare(4)
    };
}

function validMapRates(rates) {
    const cents = n => Number.isInteger(n) && n > 0 && n <= 2147483647;
    return cents(rates?.baseCents) && cents(rates?.extraCents);
}

function validPublication(data, source) {
    if (!['demo', 'database'].includes(source) || data?.source !== source ||
        !Number.isSafeInteger(data.version) || data.version < 1 ||
        !/^\d{4}-\d{2}-\d{2}$/.test(data.effectiveDate) ||
        !Number.isFinite(Date.parse(data.effectiveDate))) return false;
    return new Date(data.effectiveDate).toISOString().slice(0, 10) === data.effectiveDate;
}

export function validSnapshot(data, source) {
    if (!validPublication(data, source) || !Array.isArray(data.stops) || !data.stops.length ||
        !Array.isArray(data.journeys) || !data.journeys.length) return false;

    // Saved snapshots from before automatic estimates still support route lookup.
    if (data.estimateFares !== undefined &&
        !vehicles.every(vehicle => validEstimateTable(data.estimateFares?.[vehicle]))) return false;

    if (data.modernMapRates !== undefined &&
        (source !== 'database' || !validMapRates(data.modernMapRates))) return false;

    const ids = new Set();
    for (const stop of data.stops) {
        if (!hasText(stop?.id) || ids.has(stop.id) || !hasText(stop.name) ||
            !Number.isFinite(stop.lat) || Math.abs(stop.lat) > 90 ||
            !Number.isFinite(stop.lng) || Math.abs(stop.lng) > 180) return false;
        ids.add(stop.id);
    }
    if (data.paths !== undefined && !validPaths(data.paths, ids, source)) return false;
    return data.journeys.every(journey => {
        if (!ids.has(journey?.originId) || !ids.has(journey.destinationId) ||
            journey.originId === journey.destinationId || !hasText(journey.routeId) ||
            !vehicles.includes(journey.vehicle)) return false;

        const { confidence, distanceKm, regularFare, discountedFare, fareEligible, isMatrixFare } = journey;
        if (fareEligible !== undefined && typeof fareEligible !== 'boolean') return false;
        if (isMatrixFare !== undefined && typeof isMatrixFare !== 'boolean') return false;
        if (isMatrixFare && (confidence !== 'Verified' || fareEligible !== true ||
            (distanceKm > 4 && !Number.isInteger(distanceKm)))) return false;
        const unpriced = regularFare === null && discountedFare === null;
        const map = journey.mapEstimate;
        if (map != null && (source !== 'database' || confidence !== 'Not verified' ||
            journey.vehicle !== 'Modern' || !positive(map.distanceKm) || map.distanceKm > 50 ||
            !positive(map.regularFare) || !positive(map.discountedFare) ||
            map.discountedFare > map.regularFare)) return false;
        if (confidence === 'Not verified') return distanceKm === null && unpriced;
        if (!['Verified', 'Estimated'].includes(confidence) ||
            !positive(distanceKm) || distanceKm > 50) return false;
        if (fareEligible === false) return unpriced;
        return positive(regularFare) && positive(discountedFare) && discountedFare <= regularFare;
    });
}

function validPaths(paths, ids, source) {
    if (!paths || typeof paths !== 'object' || Array.isArray(paths)) return false;
    let remaining = 20000;
    const point = p => Array.isArray(p) && p.length === 2 &&
        Number.isFinite(p[0]) && p[0] >= 14.35 && p[0] <= 14.785 &&
        Number.isFinite(p[1]) && p[1] >= 120.93 && p[1] <= 121.15;
    return Object.values(paths).every(path => {
        const { stopIds, legs } = path ?? {};
        return source === 'database' && Array.isArray(stopIds) && stopIds.length >= 2 &&
            stopIds.every(id => ids.has(id)) && new Set(stopIds).size === stopIds.length &&
            Array.isArray(legs) && legs.length === stopIds.length - 1 &&
            legs.every((leg, i) => Array.isArray(leg) && leg.length >= 2 &&
                (remaining -= leg.length) >= 0 && leg.every(point) &&
                (!i || leg[0].every((n, j) => n === legs[i - 1].at(-1)[j])));
    });
}

// No straight connectors, guessed reversals or fallback to another trip.
export function journeyPath(data, journey) {
    if (!journey || journey.vehicle !== 'Modern' || !data?.paths ||
        !Object.hasOwn(data.paths, journey.routeId)) return null;
    const { stopIds, legs } = data.paths[journey.routeId];
    const start = stopIds.indexOf(journey.originId);
    const end = stopIds.indexOf(journey.destinationId);
    if (start < 0 || end <= start) return null;
    return {
        stops: stopIds.slice(start, end + 1),
        line: legs.slice(start, end).flatMap((leg, i) => i ? leg.slice(1) : leg)
    };
}

// Older snapshots can still match stops. Only synthetic demo fares may be
// shown without an explicit eligibility decision from the backend.
export function canShowFare(journey, source) {
    if (!journey || journey.confidence === 'Not verified') return false;
    return journey.fareEligible === true || (source === 'demo' && journey.fareEligible === undefined);
}

export function savedRoutes(source) {
    try {
        const saved = JSON.parse(localStorage.getItem(key(source)));
        if (positive(saved?.savedAt) && saved.savedAt <= Date.now() && validSnapshot(saved.data, source)) {
            return saved;
        }
    } catch {
        // Storage may be blocked or contain a partial write.
    }
    return null;
}

export async function fetchFares(source, controller = new AbortController()) {
    const timer = setTimeout(() => controller.abort(), 20000);
    try {
        const response = await fetch('/api/fares', {
            signal: controller.signal, credentials: 'omit', cache: 'no-store'
        });
        if (!response.ok) return null;
        const data = await response.json();
        controller.signal.throwIfAborted();
        if (!validPublication(data, source) ||
            !vehicles.every(vehicle => validEstimateTable(data.estimateFares?.[vehicle]))) return null;
        return { data, savedAt: Date.now() };
    } finally {
        clearTimeout(timer);
    }
}

// Let a cold database connection finish. A cached snapshot is already visible
// while this runs, and an offline network failure still returns immediately.
export async function fetchRoutes(source, timeout = 20000, currentFareVersion = null, controller = new AbortController()) {
    const timer = setTimeout(() => controller.abort(), timeout);
    try {
        const url = currentFareVersion === null ? '/api/routes'
            : '/api/routes?currentFareVersion=' + currentFareVersion;
        const response = await fetch(url, {
            signal: controller.signal, credentials: 'omit', cache: 'no-store'
        });
        if (!response.ok) {
            const problem = await response.json().catch(() => null);
            throw Object.assign(new Error('Routes unavailable', { cause: problem?.type }), { status: response.status });
        }
        if (response.status === 204 && currentFareVersion !== null) return null;
        if (response.status === 204)
            throw new Error('Routes unavailable', { cause: 'urn:farelang:no-routes' });
        const data = await response.json();
        // A superseded mobile request must never replace the newest saved copy.
        controller.signal.throwIfAborted();
        if (data?.stops?.length === 0 || data?.journeys?.length === 0)
            throw new Error('Routes unavailable', { cause: 'urn:farelang:no-routes' });
        if (data?.estimateFares === null)
            throw new Error('Fares unavailable', { cause: 'urn:farelang:no-fares' });
        if (!validSnapshot(data, source)) throw new Error('Invalid route data');

        const snapshot = { data, savedAt: Date.now() };
        try {
            localStorage.setItem(key(source), JSON.stringify(snapshot));
        } catch {
            // The live response is still usable when storage is full or disabled.
        }
        return snapshot;
    } finally {
        clearTimeout(timer);
    }
}

export function matchJourney(data, originId, destinationId, vehicle) {
    return data.journeys.find(journey => journey.originId === originId &&
        journey.destinationId === destinationId && journey.vehicle === vehicle);
}

// Great-circle separation is only a planning estimate. It cannot establish a
// route, its direction, or its fare distance. Works without Leaflet offline.
function straightLineKm(a, b) {
    const radians = Math.PI / 180;
    const h = Math.sin((b.lat - a.lat) * radians / 2) ** 2 +
        Math.cos(a.lat * radians) * Math.cos(b.lat * radians) *
        Math.sin((b.lng - a.lng) * radians / 2) ** 2;
    return 2 * 6371.0088 * Math.asin(Math.sqrt(Math.min(1, h)));
}

export function fareForStops(data, origin, destination, vehicle) {
    if (!origin || !destination || origin.id === destination.id) return {};
    const journey = matchJourney(data, origin.id, destination.id, vehicle);
    if (canShowFare(journey, data.source)) return { journey, quote: journey };

    // Use the full mapped interval priced by the server, including offline.
    // Only copy quote fields. Map data must never grant approval or a matrix label.
    if (journey?.mapEstimate && journey.distanceKm == null) {
        const { distanceKm, regularFare, discountedFare } = journey.mapEstimate;
        return { journey, quote: { mappedKm: distanceKm, regularFare, discountedFare, confidence: 'Estimated' } };
    }

    const table = data.estimateFares?.[vehicle];
    if (!table) return { journey };
    // Share only the forward mapped interval, never Modern prices or eligibility.
    let path = null;
    let mappedKm;
    if (vehicle === 'Traditional' && journey?.distanceKm == null) {
        const reference = matchJourney(data, origin.id, destination.id, 'Modern');
        path = journeyPath(data, reference);
        mappedKm = reference?.mapEstimate?.distanceKm;
        if (!path || !mappedKm) return { journey };
    }
    const km = journey?.distanceKm ?? mappedKm ?? straightLineKm(origin, destination);
    if (!positive(km) || km > maxTenths / 10) return { journey };

    // The server prices each tenth of a kilometer, starting at 0.1 km.
    const tenths = Math.max(1, Math.round(km * 10));
    return {
        journey,
        path,
        quote: {
            regularFare: table.regular[tenths - 1],
            discountedFare: table.discounted[tenths - 1],
            confidence: 'Estimated',
            mappedKm,
            straightLineKm: !mappedKm && journey?.distanceKm == null ? km : null
        }
    };
}

function groupBy(items, keyFor) {
    const groups = new Map();
    for (const item of items) {
        const key = keyFor(item);
        if (!groups.has(key)) groups.set(key, []);
        groups.get(key).push(item);
    }
    return groups;
}

// Distinguish platforms by the directed services in this snapshot. Labels are
// for display only. Matching and refreshing a selection always use the stop ID.
export function labelStops({ stops, journeys }) {
    const names = new Map(stops.map(stop => [stop.id, stop.name.trim()]));
    const arrivals = new Set(journeys.map(j => j.destinationId));
    const departures = groupBy(journeys, j => j.originId);
    const byName = groupBy(stops, stop => names.get(stop.id).toLowerCase());

    function platform(id) {
        const onward = departures.get(id);
        if (!onward) return arrivals.has(id) ? 'arrival' : null;
        if (!arrivals.has(id)) return 'departure';

        // A terminal has no onward journey on the same route and vehicle.
        const terminals = onward.filter(j => !departures.get(j.destinationId)?.some(next =>
            next.routeId === j.routeId && next.vehicle === j.vehicle));
        const ends = new Set(terminals.map(j => j.destinationId));
        return ends.size === 1 ? 'toward ' + names.get(terminals[0].destinationId) : null;
    }

    const options = stops.map(stop => {
        const name = names.get(stop.id);
        const hint = byName.get(name.toLowerCase()).length > 1 && platform(stop.id);
        return { ...stop, label: hint ? name + ' (' + hint + ')' : name };
    });
    // Several platforms can share the same role. Never resolve a tie by order.
    for (const group of groupBy(options, stop => stop.label.toLowerCase()).values()) {
        if (group.length > 1) {
            for (const stop of group) stop.label += ' (' + stop.id + ')';
        }
    }
    return options;
}
