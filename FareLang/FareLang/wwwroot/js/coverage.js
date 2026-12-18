import { batches } from './coverage-index.js';
import { modernMapQuote, matchJourney, canShowFare } from './calculator-data.js';

// Visit indices preserve the direction and distinguish repeated stops on loops.
export function exits(visits, start) {
    const first = visits[start];
    if (!first || first.role.endsWith('_exit_only')) return [];
    return visits.flatMap((stop, i) => i > start && !stop.role.endsWith('_entry_only') &&
        (first.lat !== stop.lat || first.lng !== stop.lng) ? [i] : []);
}

export function intervalKm(trip, start, end) {
    if (!trip.line || !exits(trip.visits, start).includes(end)) return null;
    const a = trip.visits[start].metres, b = trip.visits[end].metres;
    return Number.isInteger(a) && Number.isInteger(b) && a >= 0 && b > a ? (b - a) / 1000 : null;
}

// A visit index belongs to exactly one direction, even on a loop. Never
// resolve a mapped trip by its stop names or fall back to straight-line fares.
export function tripFare(data, trip, start, end) {
    const km = intervalKm(trip, start, end);
    if (km === null || data?.source !== 'database') return {};
    const routeId = 'MJ_OSM_' + trip.id;
    const path = data.paths?.[routeId];
    if (path) {
        // Keep all pilot decisions (including withheld prices) server-owned.
        const journey = matchJourney(data, path.stopIds[start], path.stopIds[end], 'Modern');
        if (journey?.routeId !== routeId) return {};
        if (canShowFare(journey, data.source)) return { journey, quote: journey };
        const map = journey.mapEstimate;
        return map && map.distanceKm === km ? { journey, quote: {
            mappedKm: km, confidence: 'Estimated',
            regularFare: map.regularFare, discountedFare: map.discountedFare
        } } : {};
    }
    if (trip.id === 9279677 || trip.id === 9279638) return {};
    const quote = modernMapQuote(data, trip.visits[end].metres - trip.visits[start].metres);
    return quote ? {
        journey: { routeId, vehicle: 'Modern', confidence: 'Not verified', fareEligible: false },
        quote
    } : {};
}

// SHA-256 is pinned per batch in the generated index, including offline responses.
export async function readTrip(id) {
    const batch = batches.find(b => b.routes.some(r => r.id === id));
    const response = await fetch(batch.path, {
        credentials: 'omit', integrity: batch.integrity, redirect: 'error', signal: AbortSignal.timeout(10000)
    });
    if (!response.ok) throw new Error('Map data unavailable');
    const { trips } = await response.json();
    const trip = trips.find(t => t.id === id);
    if (!trip) throw new Error('Missing trip');
    return trip;
}

export function routeOptions() {
    return batches.flatMap(b => b.routes)
        .sort((a, b) => a.from.localeCompare(b.from) || a.to.localeCompare(b.to) || a.name.localeCompare(b.name))
        .map(r => {
            const direction = r.from === r.to ? r.from + ' via ' + r.via : r.from + ' → ' + r.to;
            return new Option(direction + ' · ' + r.name, r.id);
        });
}

// Preserve visit order even on loops. A name is never used as a journey key.
export function visitStops(trip) {
    return trip.visits.map((visit, index) => {
        const repeated = trip.visits.some((v, i) => i !== index &&
            v.name.toLowerCase() === visit.name.toLowerCase());
        return { ...visit, index, id: trip.id + ':' + index,
            label: repeated ? visit.name + ' (stop ' + (index + 1) + ')' : visit.name };
    });
}

// Build once per direction. The map, typed names and menus use the same rules.
export function stopChoices(stops, journeys, trip) {
    const onward = new Map();
    const arrivals = new Set();
    function connect(start, end) {
        if (!onward.has(start)) onward.set(start, new Set());
        onward.get(start).add(end);
        arrivals.add(end);
    }
    if (trip) {
        for (const stop of stops) {
            for (const end of exits(trip.visits, stop.index)) connect(stop.id, stops[end].id);
        }
    } else {
        for (const journey of journeys) connect(journey.originId, journey.destinationId);
    }
    const origins = stops.filter(stop => onward.has(stop.id));
    return (kind, origin) => {
        if (kind === 'origin') return origins;
        const ids = origin ? onward.get(origin.id) : arrivals;
        return stops.filter(stop => ids?.has(stop.id));
    };
}
