// Use the same projections when generating coverage data and displaying it offline.
const rad = Math.PI / 180;

function metres([x, y], [lng, lat]) {
    const a = Math.sin((lat - y) * rad / 2) ** 2 +
        Math.cos(lat * rad) * Math.cos(y * rad) * Math.sin((lng - x) * rad / 2) ** 2;
    return 2 * 6371008.8 * Math.asin(Math.sqrt(a));
}

// Specific to NCR. A near tie at the same bend is harmless, but a
// loop or close parallel road at a different distance needs manual review.
export function estimate(line, platforms) {
    return project(line, platforms).map(({ cumulative_km, offset_m }) => ({ cumulative_km, offset_m }));
}

function project(line, platforms) {
    if (line.length < 2 || platforms.length < 2 ||
        [...line, ...platforms].some(([x, y]) => !Number.isFinite(x) || !Number.isFinite(y) ||
            x < 120.93 || x > 121.15 || y < 14.35 || y > 14.785))
        throw new Error('Invalid NCR geometry or platform coordinates');

    let length = 0;
    const segments = line.slice(1).map((end, i) => {
        const start = line[i];
        const size = metres(start, end);
        if (size === 0) throw new Error('Duplicate line vertex');
        const segment = { start, end, size, before: length, index: i };
        length += size;
        return segment;
    });

    let first, previous;
    return platforms.map(([x, y], i) => {
        // Local equirectangular projection for the fraction along each line
        // segment. Use spherical segment lengths for the distance travelled.
        const scale = Math.cos(y * rad);
        const candidates = segments.map(({ start: [a, b], end: [c, d], size, before, index }) => {
            const dx = (c - a) * scale, dy = d - b;
            const fraction = ((x - a) * scale * dx + (y - b) * dy) / (dx * dx + dy * dy);
            const t = Math.max(0, Math.min(1, fraction));
            const offset = metres([a + t * (c - a), b + t * dy], [x, y]);
            return { along: before + t * size, offset, index, point: [b + t * dy, a + t * (c - a)] };
        }).sort((a, b) => a.offset - b.offset);

        const best = candidates[0];
        if (best.offset > 25) throw new Error('Platform too far from line at stop ' + (i + 1));
        if (candidates.some(p => p.offset <= best.offset + 10 && Math.abs(p.along - best.along) > 25))
            throw new Error('Ambiguous projection at stop ' + (i + 1));
        if (i === 0) first = best.along;
        const m = Math.round(best.along - first);
        if (i > 0 && m <= previous) throw new Error('Non-increasing distance at stop ' + (i + 1));
        previous = m;
        return { point: best.point, index: best.index, cumulative_km: m / 1000, offset_m: Math.round(best.offset * 10) / 10 };
    });
}

// Leaflet uses [lat, lng]. Clip to each platform projection, preserving all
// intervening turns and omitting duplicate vertices at segment boundaries.
export function pathLegs(line, platforms) {
    const visits = project(line, platforms);
    return visits.slice(1).map((end, i) => {
        const start = visits[i];
        const turns = line.slice(start.index + 1, end.index + 1).map(([x, y]) => [y, x]);
        return [start.point, ...turns, end.point]
            .map(pair => pair.map(n => +n.toFixed(7)))
            .filter(([y, x], j, all) => !j || y !== all[j - 1][0] || x !== all[j - 1][1]);
    });
}

// The six integrity-checked extracts contain immutable directions. Clip each
// direction once and discard its legs when the trip leaves memory.
const segments = new WeakMap();

export function segmentLine(trip, start, end) {
    if (!trip?.line || !Array.isArray(trip.visits) || !Number.isInteger(start) || !Number.isInteger(end) ||
        start < 0 || start >= end || end >= trip.visits.length) return null;

    if (!segments.has(trip)) {
        const platforms = trip.visits.map(v => [v.lng, v.lat]);
        try {
            segments.set(trip, pathLegs(trip.line, platforms));
        } catch {
            // Rejected geometry must never be replaced with straight connectors.
            segments.set(trip, null);
        }
    }
    const legs = segments.get(trip);
    return legs && legs.slice(start, end).flatMap((leg, i) => i ? leg.slice(1) : leg);
}
