// This cache holds only the public snapshot. Never add a user's selections or location.
const key = source => 'farelang.routes.v1.' + source;
const hasText = value => typeof value === 'string' && value.trim().length > 0;
const positive = value => Number.isFinite(value) && value > 0;

export function validSnapshot(data, source) {
    if (!['demo', 'database'].includes(source) || data?.source !== source ||
        !Number.isSafeInteger(data.version) || data.version < 1 ||
        !/^\d{4}-\d{2}-\d{2}$/.test(data.effectiveDate) ||
        !Number.isFinite(Date.parse(data.effectiveDate)) ||
        new Date(data.effectiveDate).toISOString().slice(0, 10) !== data.effectiveDate ||
        !Array.isArray(data.stops) || !data.stops.length ||
        !Array.isArray(data.journeys) || !data.journeys.length) return false;

    const ids = new Set();
    for (const stop of data.stops) {
        if (!hasText(stop?.id) || ids.has(stop.id) || !hasText(stop.name) ||
            !Number.isFinite(stop.lat) || Math.abs(stop.lat) > 90 ||
            !Number.isFinite(stop.lng) || Math.abs(stop.lng) > 180) return false;
        ids.add(stop.id);
    }
    return data.journeys.every(journey => {
        if (!ids.has(journey?.originId) || !ids.has(journey.destinationId) ||
            journey.originId === journey.destinationId || !hasText(journey.routeId) ||
            !['Traditional', 'Modern'].includes(journey.vehicle)) return false;

        const { confidence, distanceKm, regularFare, discountedFare } = journey;
        if (confidence === 'Not verified') {
            return distanceKm === null && regularFare === null && discountedFare === null;
        }
        return ['Verified', 'Estimated'].includes(confidence) &&
            Number.isFinite(distanceKm) && distanceKm >= 1 && distanceKm <= 50 &&
            positive(regularFare) && positive(discountedFare) && discountedFare <= regularFare;
    });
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

export async function fetchRoutes(source, timeout = 5000) {
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), timeout);
    try {
        const response = await fetch('/api/routes', {
            signal: controller.signal, credentials: 'omit', cache: 'no-store'
        });
        if (!response.ok) throw new Error('Routes unavailable');
        const data = await response.json();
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
