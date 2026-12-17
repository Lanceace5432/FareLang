import { fetchRoutes, savedRoutes, fareForStops, labelStops, journeyPath } from './calculator-data.js';
import { setupCoverage, tripFare } from './coverage.js';
import { segmentLine } from './coverage-path.js';

const $ = id => document.getElementById(id);
const source = document.body.dataset.routeSource;
const inputs = { origin: $('locationInput'), destination: $('destinationInput') };
const picker = $('platformPicker');
const radiusMetres = 150;
const points = { origin: null, destination: null };
const pesos = amount => '₱' + amount.toFixed(2);
const date = new Intl.DateTimeFormat('en-PH', { dateStyle: 'medium', timeStyle: 'short' });
let snapshot = savedRoutes(source);
let saved = true;
let activeRefresh = null;
let selecting = 'origin';
let stops = [];
let mappedTrip = null;
let map, routeLayer, stopLayer, pinLayer, messageTimer;

function showMessage(text) {
    $('mapMessage').textContent = text;
    $('mapMessage').hidden = false;
    clearTimeout(messageTimer);
    messageTimer = setTimeout(() => $('mapMessage').hidden = true, 5000);
}

// Only the selected direction is active. Never combine visits from different
// routes, and never save a rider's selection in the public route snapshot.
function setStops(list) {
    if (picker.open) picker.close();
    stops = list;
    $('stopList').replaceChildren(...stops.map(stop => new Option(stop.label, stop.label)));
    for (const [kind, input] of Object.entries(inputs)) {
        input.disabled = false;
        if (points[kind]) {
            points[kind] = stops.find(stop => stop.id === points[kind].id) ?? null;
            input.value = points[kind]?.label ?? '';
        }
    }
    drawStops();
    pointsChanged();
}

function useTrip(trip, start, end, name) {
    const path = trip && snapshot.data.paths?.['MJ_OSM_' + trip.id];
    // Pilot trips use the original platforms and the server's review status.
    mappedTrip = path ? null : trip;
    const list = mappedTrip ? trip.visits.map((visit, index) => {
        const duplicate = trip.visits.some((v, i) => i !== index &&
            v.name.toLowerCase() === visit.name.toLowerCase());
        return { ...visit, index, id: trip.id + ':' + index,
            label: duplicate ? visit.name + ' (stop ' + (index + 1) + ')' : visit.name };
    }) : labelStops(snapshot.data);
    const stopAt = i => path ? list.find(s => s.id === path.stopIds[i]) : list[i];
    points.origin = trip ? stopAt(start) : null;
    points.destination = trip ? stopAt(end) : null;
    $('mappedTrip').hidden = !mappedTrip;
    $('mappedTripName').textContent = mappedTrip ? name : '';
    if (trip) $('vehicleModern').checked = true;
    else inputs.origin.value = inputs.destination.value = '';
    selecting = 'origin';
    setStops(list);
    if (trip) $('fareAmount').scrollIntoView({ block: 'nearest' });
    else inputs.origin.focus();
}

const updateCoverage = setupCoverage(() => snapshot && { data: snapshot.data, saved }, useTrip);
$('clearMappedTrip')?.addEventListener('click', () => useTrip(null));

function renderFare() {
    const { origin, destination } = points;
    const vehicle = document.querySelector('[name=vehicle]:checked').value;
    const discounted = $('passengerDiscounted').checked;
    const { journey, quote } = mappedTrip
        ? (origin && destination && vehicle === 'Modern'
            ? tripFare(snapshot.data, mappedTrip, origin.index, destination.index) : {})
        : fareForStops(snapshot?.data, origin, destination, vehicle);
    const distance = journey?.distanceKm;
    const confidence = journey?.confidence;
    const straightLine = quote?.straightLineKm;
    const mapped = quote?.mappedKm;
    const fare = discounted ? quote?.discountedFare : quote?.regularFare;

    $('originText').textContent = origin?.name ?? '—';
    $('destText').textContent = destination?.name ?? '—';
    $('routeLabel').textContent = journey ? 'Selected route · ' + journey.routeId : 'Selected stops';
    $('routeText').textContent = origin && destination
        ? origin.label + ' → ' + destination.label
        : 'Choose two stops';
    $('distLabel').textContent = mapped ? 'Mapped route' : straightLine ? 'Straight line' : confidence ?? 'Distance';
    $('distText').textContent = straightLine
        ? (straightLine < 0.1 ? '<0.1 km' : straightLine.toFixed(1) + ' km')
        : mapped ? mapped + ' km' : distance ? distance + ' km' : '—';
    const matrixFare = source === 'database' && quote?.isMatrixFare === true;
    $('fareLabel').textContent = !fare ? 'FARE' : !matrixFare ? 'ESTIMATED FARE'
        : saved ? 'SAVED FARE' : 'MATRIX FARE';
    $('fareBadge').textContent = vehicle + (discounted ? ' · Discounted' : ' · Regular');
    $('fareAmount').textContent = fare ? pesos(fare) : '—';
    $('fareBreakdown').textContent = fare && discounted
        ? 'Regular ' + pesos(quote.regularFare) + ' · Discount ' + pesos(quote.regularFare - fare)
        : '';

    $('tripChecks').hidden = !journey;
    const note = $('serviceNote');
    if (note) {
        const pending = source === 'database' && journey?.vehicle === 'Modern' && !journey.fareEligible;
        const outbound = pending && journey.routeId === 'MJ_OSM_9279677' && journey.destinationId === 'S_1ED20FFCC505';
        const inbound = pending && journey.routeId === 'MJ_OSM_9279638';
        note.hidden = !outbound && !inbound;
        note.textContent = outbound ? 'PITX arrival platform. Confirm the operator and posted fare before boarding.'
            : inbound ? (journey.originId === 'S_20A62E9B0A1B'
                ? 'PITX departure platform. Stops before R. Layug are unconfirmed. Check with the dispatcher.'
                : 'Toward Plaza Lawton. Confirm the operator and posted fare before boarding.') : '';
    }
    let hint = '';
    if (journey) {
        $('distanceStatus').textContent = distance ? confidence + ' · ' + distance + ' km' : confidence;
        $('eligibilityStatus').textContent = source === 'demo' ? 'Demo only'
            : journey.fareEligible === true ? (saved ? 'Confirmed when saved' : 'Confirmed')
            : journey.fareEligible === false ? 'Pending' : 'Unknown';
        if (!fare) hint = 'Fare unavailable.';
        else if (source === 'database' && journey.fareEligible !== true)
            hint = 'Vehicle fare class unconfirmed.';
        else if (matrixFare) hint = saved ? 'Reconnect to check the current fare.'
            : 'Verified route distance and confirmed vehicle class.';
        else if (confidence === 'Verified' && distance > 4 && !Number.isInteger(distance))
            hint = 'Distance verified. The fare uses a proportional charge for the partial kilometer.';
        else if (!straightLine) hint = 'Fare may vary.';
    } else if (mappedTrip) {
        hint = vehicle !== 'Modern' ? 'Choose Modern to estimate this mapped trip.'
            : !snapshot.data.modernMapRates ? 'Refresh routes to load Modern fare rates.'
            : 'Choose a boarding stop and a later drop-off on this route.';
    } else if (snapshot) {
        if (origin && destination) {
            hint = origin.id === destination.id ? 'Choose two different stops.'
                : 'No matching ' + vehicle.toLowerCase() + ' trip in this direction.';
        } else if (origin) hint = 'Origin matched. Choose a destination.';
        else if (destination) hint = 'Destination matched. Choose an origin.';
        else hint = 'Choose two stops to see a fare.';
    }
    if (mapped) {
        hint = 'Mapped route · ' + mapped + ' km. ' +
            (journey.fareEligible ? 'Distance unverified.' : 'Vehicle fare class unconfirmed.');
    } else if (straightLine) {
        hint = (hint ? hint + ' ' : '') + 'Straight-line estimate. Actual fares may be higher.';
    }
    $('tripHint').textContent = hint;
    let path = mappedTrip ? null : journeyPath(snapshot?.data, journey);
    if (mappedTrip && quote) {
        const line = segmentLine(mappedTrip, origin.index, destination.index);
        if (line) path = { line, stops: stops.slice(origin.index, destination.index + 1).map(s => s.id) };
    }
    $('mapCredit').hidden = !mapped && !path;
    const details = $('mappedStops');
    if (details) {
        details.hidden = !path;
        details.querySelector('summary').textContent = path ? 'Mapped path · ' + path.stops.length + ' stops' : '';
        details.querySelector('ol').replaceChildren(...(path?.stops ?? []).map(id => {
            const item = document.createElement('li');
            item.textContent = stops.find(stop => stop.id === id).label;
            return item;
        }));
    }
    if (map) {
        routeLayer.clearLayers();
        const selected = new Set(path?.stops);
        stopLayer.eachLayer(marker => {
            const onPath = !path || selected.has(marker.options.stopId);
            marker.setStyle({ opacity: onPath ? 1 : 0.4, fillOpacity: onPath ? 1 : 0.5 });
            marker.setRadius(path ? (onPath ? 5 : 4) : 7);
        });
        if (path) {
            // Draw the casing last, behind the blue line and clickable stops.
            for (const [color, weight] of [['#124abb', 5], ['#fff', 9]]) {
                L.polyline(path.line, { interactive: false, color, weight, className: 'mapped-leg' })
                    .addTo(routeLayer).bringToBack();
            }
        }
    }
    if (!map) drawOfflinePath(path);
    return path;
}

// Use only the saved public line. No geolocation, tile cache or external library.
function drawOfflinePath(path) {
    const panel = $('map');
    if (!path) {
        const message = document.createElement('p');
        message.textContent = 'Select stops under Trip details if the map is unavailable.';
        panel.replaceChildren(message);
        return;
    }
    const svg = (name, attributes) => {
        const node = document.createElementNS('http://www.w3.org/2000/svg', name);
        for (const [key, value] of Object.entries(attributes)) node.setAttribute(key, value);
        return node;
    };
    const drawing = svg('svg', { class: 'route-sketch', viewBox: '0 0 380 300',
        role: 'img', 'aria-label': 'Estimated path from ' + points.origin.label + ' to ' + points.destination.label });
    const xs = path.line.map(p => p[1]), ys = path.line.map(p => p[0]);
    const cx = (Math.min(...xs) + Math.max(...xs)) / 2;
    const cy = (Math.min(...ys) + Math.max(...ys)) / 2;
    const aspect = Math.cos(cy * Math.PI / 180);
    const scale = Math.min(320 / (Math.max(...xs) - Math.min(...xs)) / aspect,
        164 / (Math.max(...ys) - Math.min(...ys)));
    if (!Number.isFinite(scale)) return;
    const line = path.line.map(([y, x]) => [190 + (x - cx) * scale * aspect, 150 - (y - cy) * scale]);
    drawing.append(svg('polyline', { points: line.join(' '), stroke: '#1648aa', fill: 'none',
        'stroke-width': 4, 'stroke-linejoin': 'round' }));
    for (const [[x, y], fill] of [[line[0], '#123d88'], [line.at(-1), '#ed5c00']]) {
        drawing.append(svg('circle', { cx: x, cy: y, r: 6, fill, stroke: 'white', 'stroke-width': 2 }));
    }
    const label = document.createElement('span');
    label.className = 'route-sketch-label';
    label.textContent = 'Mapped path · no basemap';
    panel.replaceChildren(drawing, label);
}

function pointsChanged() {
    const path = renderFare();
    if (map) {
        pinLayer.clearLayers();
        for (const [kind, point] of Object.entries(points)) {
            if (!point) continue;
            const icon = L.divIcon({
                className: 'pin pin-' + kind, iconSize: [24, 24],
                html: '<span class="pin-dot"></span>'
            });
            L.marker(point, { icon, interactive: false, keyboard: false }).addTo(pinLayer);
        }
        if (points.origin && points.destination) {
            map.fitBounds([points.origin, points.destination, ...(path?.line ?? [])], {
                padding: [40, Math.min(108, map.getSize().y / 3)], maxZoom: 15, animate: false
            });
        }
    }
    document.dispatchEvent(new CustomEvent('farelang:points-changed', { detail: { ...points } }));
}

function select(kind, stop) {
    $('mapMessage').hidden = true;
    const field = inputs[kind];
    field.removeAttribute('aria-invalid');
    $(field.id + 'Error').textContent = '';
    points[kind] = stop;
    selecting = kind === 'origin' && stop ? 'destination' : kind;
    pointsChanged();
}

for (const [kind, input] of Object.entries(inputs)) {
    input.addEventListener('focus', () => selecting = kind);
    input.addEventListener('input', () => {
        const value = input.value.trim().toLowerCase();
        // Invalidate the old fare as soon as the user edits a stop.
        select(kind, stops.find(stop => stop.label.toLowerCase() === value) ?? null);
    });
    input.addEventListener('change', () => {
        if (input.value && !points[kind]) {
            input.setAttribute('aria-invalid', 'true');
            $(input.id + 'Error').textContent = 'Choose a stop from the list.';
        }
    });
}

document.querySelectorAll('.toggle-input').forEach(input => input.addEventListener('change', () => {
    if (input.name === 'vehicle') pointsChanged();
    else renderFare();
}));

function renderStatus(cached) {
    saved = cached;
    const { data, savedAt } = snapshot;
    const origin = data.source === 'demo' ? 'Demo fares only' : 'Published fares';
    const warning = cached ? ' · Saved ' + date.format(savedAt) + '. May be outdated.' : '';
    $('dataStatus').textContent = origin + ' · v' + data.version + ' effective ' + data.effectiveDate + warning;
    $('dataStatus').toggleAttribute('data-warning', cached || data.source === 'demo');
    $('retryRoutes').hidden = !cached;
}

function renderSnapshot(cached) {
    renderStatus(cached);
    updateCoverage();
    if (mappedTrip) {
        renderFare();
        return;
    }
    const nextStops = labelStops(snapshot.data);
    // A fare-only change should leave the viewport, pins and open platform picker alone.
    if (nextStops.length === stops.length && nextStops.every((stop, index) => {
        const previous = stops[index];
        return stop.id === previous.id && stop.label === previous.label && stop.name === previous.name &&
            stop.lat === previous.lat && stop.lng === previous.lng;
    })) {
        renderFare();
        return;
    }
    setStops(nextStops);
}

async function refresh(currentFareVersion = null, reconnecting = false) {
    if (activeRefresh && !reconnecting) return;
    // A mobile connection can return before the old network reports failure.
    // Give the new connection its own unconditional request immediately.
    activeRefresh?.abort();
    const request = new AbortController();
    activeRefresh = request;
    $('retryRoutes').disabled = true;
    let next;
    try {
        next = await fetchRoutes(source, 20000, currentFareVersion, request);
    } catch {
        if (activeRefresh !== request) return;
        if (snapshot) renderSnapshot(true);
        else {
            $('dataStatus').textContent = 'Routes unavailable. Connect to load data for the first time.';
            $('retryRoutes').hidden = false;
            renderFare();
        }
        return;
    } finally {
        if (activeRefresh === request) {
            activeRefresh = null;
            $('retryRoutes').disabled = false;
        }
    }
    if (next && !request.signal.aborted) {
        snapshot = next;
        renderSnapshot(!navigator.onLine);
    }
}

if (snapshot) renderSnapshot(true);
$('retryRoutes').addEventListener('click', () => refresh());
function updateManualQuote() {
    const link = $('manualQuote');
    if (link) link.hidden = !navigator.onLine;
}
updateManualQuote();
window.addEventListener('offline', updateManualQuote);
window.addEventListener('online', updateManualQuote);
window.addEventListener('online', () => {
    refresh(null, true);
    loadMap();
});
window.addEventListener('offline', () => { if (snapshot) renderSnapshot(true); });

if (source === 'database') {
    function checkFares() {
        if (document.hidden || !navigator.onLine) return;
        // A review can expire at Manila midnight without a new fare publication.
        const manilaDay = time => Math.floor((time + 8 * 3600000) / 86400000);
        const current = snapshot && !saved && manilaDay(snapshot.savedAt) === manilaDay(Date.now());
        refresh(current ? snapshot.data.version : null);
    }
    setInterval(checkFares, 30000);
    document.addEventListener('visibilitychange', checkFares);
    window.addEventListener('pageshow', event => { if (event.persisted) checkFares(); });
}
refresh();

// Leaflet is optional. Stop selection and pricing work even when the CDN is unreachable.
function selectOnMap(kind, stop) {
    inputs[kind].value = stop?.label ?? '';
    select(kind, stop);
    if (!stop) showMessage('No stop within ' + radiusMetres + ' m. Choose one from Trip details.');
    else if (kind === 'origin' && !points.destination) showMessage(stop.label + ' selected. Pick a destination.');
}

// Nearby platforms can share a name and overlap at city scale. Ask the rider
// which one they mean instead of choosing whichever marker was drawn last.
function pickPlatform(kind, stop, point = stop) {
    if (!stop) return selectOnMap(kind, null);
    const nearby = stops.filter(other => other.name.toLowerCase() === stop.name.toLowerCase() &&
        map.distance(point, other) <= radiusMetres);
    if (nearby.length === 1) return selectOnMap(kind, stop);
    if (!picker.showModal) return showMessage('Choose a platform under Trip details.');

    $('platformPrompt').textContent = 'Choose ' + kind;
    $('platformOptions').replaceChildren(...nearby.map(candidate => {
        const button = document.createElement('button');
        button.textContent = candidate.label;
        button.addEventListener('click', () => {
            picker.close();
            selectOnMap(kind, candidate);
        });
        return button;
    }));
    picker.showModal();
}
$('cancelPlatform').addEventListener('click', () => picker.close());

function nearestStop(point) {
    // This radius only resolves a map tap to a stop. It never determines the billed distance.
    let nearest = null;
    let limit = radiusMetres;
    for (const stop of stops) {
        const metres = map.distance(point, stop);
        if (metres <= limit) {
            nearest = stop;
            limit = metres;
        }
    }
    return nearest;
}

function drawStops() {
    if (!map) return;
    stopLayer.clearLayers();
    for (const stop of stops) {
        const label = document.createElement('span');
        label.textContent = stop.label;
        const marker = L.circleMarker(stop, {
            stopId: stop.id, radius: 7, color: '#062a81', weight: 2, fillColor: 'white', fillOpacity: 1,
            bubblingMouseEvents: false
        }).bindTooltip(label).on('click', () => pickPlatform(selecting, stop)).addTo(stopLayer);
        marker.getElement().setAttribute('aria-label', stop.label);
    }
    if (stops.length && !points.origin && !points.destination) {
        map.fitBounds(stops, { padding: [40, Math.min(100, map.getSize().y / 3)], maxZoom: 15 });
    }
    $('locateBtn').disabled = !stops.length || !navigator.geolocation;
}

function initMap() {
    $('map').replaceChildren();
    map = L.map('map', {
        center: [14.5995, 121.0], zoom: 12, zoomSnap: 0.25, minZoom: 11, maxZoom: 18,
        maxBounds: [[14.2, 120.8], [14.9, 121.3]], zoomControl: false
    });
    L.control.zoom({ position: 'topright' }).addTo(map);
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
        attribution: '&copy; OpenStreetMap contributors'
    }).addTo(map);
    routeLayer = L.layerGroup().addTo(map);
    stopLayer = L.layerGroup().addTo(map);
    pinLayer = L.layerGroup().addTo(map);
    let resizeTimer;
    new ResizeObserver(() => {
        map.invalidateSize({ debounceMoveend: true });
        clearTimeout(resizeTimer);
        resizeTimer = setTimeout(() => {
            if (points.origin && points.destination) pointsChanged();
        }, 100);
    }).observe(map.getContainer());
    map.on('click', event => {
        if (stops.length) pickPlatform(selecting, nearestStop(event.latlng), event.latlng);
    });
    $('locateBtn').addEventListener('click', () => {
        showMessage('Looking for a nearby stop…');
        navigator.geolocation.getCurrentPosition(position => {
            const point = L.latLng(position.coords.latitude, position.coords.longitude);
            const stop = nearestStop(point);
            if (stop) map.setView(stop, 15);
            pickPlatform('origin', stop, point);
        }, () => showMessage('Could not get your location. Pick a stop instead.'), { timeout: 10000 });
    });
    drawStops();
    pointsChanged();
}

// The offline shell deliberately omits map assets. Retry failed loads on reconnection.
const leafletBase = 'https://cdnjs.cloudflare.com/ajax/libs/leaflet/1.9.4/leaflet';
const stylesheet = document.createElement('link');
stylesheet.rel = 'stylesheet';
stylesheet.href = leafletBase + '.css';

function loadMap() {
    if (map || !navigator.onLine) return;
    function whenReady() {
        if (!map && window.L && stylesheet.sheet) initMap();
    }
    if (!stylesheet.isConnected) {
        stylesheet.onload = whenReady;
        stylesheet.onerror = () => stylesheet.remove();
        document.head.append(stylesheet);
    }
    if (!document.getElementById('leafletScript')) {
        const script = document.createElement('script');
        script.id = 'leafletScript';
        script.src = leafletBase + '.js';
        script.onload = whenReady;
        script.onerror = () => script.remove();
        document.head.append(script);
    }
}
loadMap();
