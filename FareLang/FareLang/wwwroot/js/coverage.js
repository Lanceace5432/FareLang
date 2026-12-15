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
async function readTrip(id) {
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

function drawPath(figure, line, origin, destination) {
    figure.hidden = !line;
    if (!line) return;
    const lng = line.map(p => p[0]).concat(origin.lng, destination.lng);
    const lat = line.map(p => p[1]).concat(origin.lat, destination.lat);
    const cx = (Math.min(...lng) + Math.max(...lng)) / 2;
    const cy = (Math.min(...lat) + Math.max(...lat)) / 2;
    const aspect = Math.cos(cy * Math.PI / 180);
    const scale = Math.min(366 / ((Math.max(...lng) - Math.min(...lng)) * aspect),
        156 / (Math.max(...lat) - Math.min(...lat)));
    const project = (x, y) => [200 + (x - cx) * scale * aspect, 95 - (y - cy) * scale];
    const [a, b] = figure.querySelectorAll('g');
    figure.querySelector('polyline').setAttribute('points', line.map(p => project(...p)).join(' '));
    a.setAttribute('transform', 'translate(' + project(origin.lng, origin.lat) + ')');
    b.setAttribute('transform', 'translate(' + project(destination.lng, destination.lat) + ')');
}

export function setupCoverage(getSnapshot, useTrip) {
    const get = name => document.getElementById('coverage' + name);
    const dialog = get(''), select = get('Trip'), board = get('Board'), exit = get('Exit');
    const open = document.getElementById('exploreTrips');
    const routes = batches.flatMap(b => b.routes).sort((a, b) =>
        a.name.localeCompare(b.name) || a.from.localeCompare(b.from));
    const direction = r => r.from === r.to ? r.from + ' via ' + r.via : r.from + ' → ' + r.to;
    select.replaceChildren(...routes.map(r => new Option(r.name + ' · ' + direction(r), r.id)));
    select.value = '9279677';

    let trip, request = 0;
    const option = i => new Option((i + 1) + '. ' + trip.visits[i].name, i);

    function updateFares() {
        if (!trip || trip.id !== Number(select.value) || !get('Fares')) return;
        const start = Number(board.value), end = Number(exit.value);
        const snapshot = getSnapshot();
        const { quote } = tripFare(snapshot?.data, trip, start, end);
        get('Fares').hidden = !quote;
        get('Use').disabled = !quote;
        get('Regular').textContent = quote ? '₱' + quote.regularFare.toFixed(2) : '';
        get('Discounted').textContent = quote ? '₱' + quote.discountedFare.toFixed(2) : '';
        get('Unavailable').hidden = !!quote;
        if (quote) {
            const version = (snapshot.saved ? 'Saved rates · May be outdated · ' : '') + 'v' + snapshot.data.version;
            const label = quote.isMatrixFare ? 'Modern matrix fare' : 'Modern estimate · Confirm the posted fare before boarding';
            get('FareNote').textContent = label + ' · ' + version;
        } else {
            get('Unavailable').textContent = !trip.line ? 'No fare estimate without a reliable distance.'
                : snapshot?.data.source === 'demo' ? 'Map previews only in demo mode.'
                : 'Fare unavailable. Connect to refresh published rates.';
        }
    }

    function showSegment() {
        const start = Number(board.value), end = Number(exit.value);
        const km = intervalKm(trip, start, end);
        get('Distance').textContent = km === null ? 'Not verified · ' + trip.reason : 'Estimated · ' + km + ' km along the map';
        updateFares();
        drawPath(get('Path'), trip.line, trip.visits[start], trip.visits[end]);
        get('Summary').textContent = 'Stops from A to B (' + (end - start + 1) + ')';
        const list = get('Stops');
        list.start = start + 1;
        list.replaceChildren(...trip.visits.slice(start, end + 1).map(stop => {
            const item = document.createElement('li');
            item.textContent = stop.name + (stop.role.endsWith('_entry_only') ? ' · Board only'
                : stop.role.endsWith('_exit_only') ? ' · Get off only' : '');
            return item;
        }));
    }

    function showExits() {
        const choices = exits(trip.visits, Number(board.value));
        exit.replaceChildren(...choices.map(option));
        exit.value = choices.at(-1);
        showSegment();
    }

    async function load() {
        const current = ++request;
        const id = Number(select.value);
        trip = null;
        get('Details').hidden = get('Retry').hidden = true;
        if (get('Use')) get('Use').disabled = true;
        get('Message').textContent = 'Loading mapped stops…';
        get('Source').href = 'https://github.com/ParaOrg/Para/blob/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1/r' + id + '.json';
        try {
            const next = await readTrip(id);
            if (current !== request) return;
            trip = next;
            const route = routes.find(r => r.id === id);
            get('Name').textContent = direction(route);
            const origins = trip.visits.flatMap((_, i) => exits(trip.visits, i).length ? [i] : []);
            board.replaceChildren(...origins.map(option));
            showExits();
            get('Message').textContent = '';
            get('Details').hidden = false;
        } catch {
            if (current !== request) return;
            get('Message').textContent = 'Map unavailable. Reconnect and try again.';
            get('Retry').hidden = false;
        }
    }

    function status() {
        get('Date').textContent = (navigator.onLine ? '' : 'Offline · ') + '6 December 2026 map · May be outdated';
    }

    get('Use')?.addEventListener('click', () => {
        if (!trip || trip.id !== Number(select.value)) return;
        const start = Number(board.value), end = Number(exit.value);
        const { quote } = tripFare(getSnapshot()?.data, trip, start, end);
        if (!quote) return updateFares();
        dialog.close();
        useTrip(trip, start, end, get('Name').textContent);
    });
    open.hidden = false;
    get('Close').addEventListener('click', () => dialog.close());
    open.addEventListener('click', () => {
        dialog.showModal();
        if (!trip || !get('Retry').hidden) load();
    });
    select.addEventListener('change', load);
    board.addEventListener('change', showExits);
    exit.addEventListener('change', showSegment);
    get('Retry').addEventListener('click', load);
    window.addEventListener('offline', status);
    window.addEventListener('online', () => {
        status();
        if (dialog.open && !get('Retry').hidden) load();
    });
    status();
    return updateFares;
}
