import { fetchRoutes, fetchFares, savedRoutes, fareForStops, labelStops, journeyPath } from './calculator-data.js';
import { batches } from './coverage-index.js';
import { mappedOrigins, stopChoices, tripFare, visitStops } from './coverage.js';
import { stopDropdown } from './stop-dropdown.js';
import { segmentLine } from './coverage-path.js';

const $ = id => document.getElementById(id);
const source = document.body.dataset.routeSource;
const inputs = { origin: $('locationInput'), destination: $('destinationInput') };
const picker = $('platformPicker');
const radiusMetres = 150;
const points = { origin: null, destination: null };
const pesos = amount => '₱' + amount.toFixed(2);
const savedTime = new Intl.DateTimeFormat('en-PH', { dateStyle: 'medium', timeStyle: 'short' });
let snapshot = savedRoutes(source);
let fareOnly = null;
let saved = true;
let activeRefresh = null;
let selecting = 'origin';
let stops = [];
let mappedTrip = null;
let choices = () => [];
let databaseOrigins = [];
const otherOrigins = [];
const pendingBatches = new Set(batches);
let map, pilotLayer, routeLayer, stopLayer, pinLayer, messageTimer;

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
    choices = stopChoices(stops, snapshot.data.journeys, mappedTrip);
    for (const [kind, input] of Object.entries(inputs)) {
        menus[kind].close();
        input.disabled = !stops.length;
        const valid = choices(kind, points.origin);
        points[kind] = valid.find(stop => stop.id === points[kind]?.id) ?? null;
        input.value = points[kind]?.label ?? '';
        clearError(input);
    }
    selecting = points.origin && !points.destination ? 'destination' : 'origin';
    drawStops();
    pointsChanged();
}

// Load the small, integrity-checked map files independently of the SQL
// snapshot. A missing batch can retry on reconnect without blocking the pilot.
async function loadOrigins() {
    if (source !== 'database') return;
    const pending = [...pendingBatches];
    pendingBatches.clear();
    await Promise.all(pending.map(async batch => {
        try {
            otherOrigins.push(...await mappedOrigins(batch));
        } catch {
            pendingBatches.add(batch);
        }
    }));
    otherOrigins.sort((a, b) => a.label.localeCompare(b.label) || a.direction.localeCompare(b.direction));
    const sameName = (a, b) => a.label === b?.label;
    otherOrigins.forEach((stop, i) => {
        const others = [otherOrigins[i - 1], otherOrigins[i + 1]].filter(s => sameName(stop, s));
        const detail = others.some(s => s.direction === stop.direction)
            ? stop.direction + ' · ' + stop.routeName : stop.direction;
        stop.optionLabel = others.length || databaseOrigins.some(s => sameName(stop, s))
            ? stop.label + ' (' + detail + ')' : stop.label;
    });
    menus.origin.refresh();
}

function originOptions(query) {
    // Keep the initial menu short. Typing searches intermediate stops too.
    const extra = query ? otherOrigins : otherOrigins.filter(s => s.index === 0 || s.trip === mappedTrip);
    return databaseOrigins.concat(extra);
}

function chooseOrigin(stop) {
    if (!stop || (stop.trip ?? null) === mappedTrip) return select('origin', stop);
    mappedTrip = stop.trip ?? null;
    points.origin = stop;
    points.destination = null;
    if (mappedTrip) $('vehicleModern').checked = true;
    setStops(mappedTrip ? visitStops(mappedTrip) : labelStops(snapshot.data));
    if (map) map.fitBounds(stops, { padding: mapPadding(), maxZoom: 15, animate: false });
}

function selectedFare(origin, destination, vehicle) {
    if (!origin || !destination) return {};
    const data = snapshot.data;
    if (!mappedTrip) return fareForStops(data, origin, destination, vehicle);
    return vehicle === 'Modern' ? tripFare(data, mappedTrip, origin.index, destination.index) : {};
}

function renderFare() {
    const { origin, destination } = points;
    const vehicle = document.querySelector('[name=vehicle]:checked').value;
    const discounted = $('passengerDiscounted').checked;
    const { journey, quote, path: estimatePath } = selectedFare(origin, destination, vehicle);
    const distance = journey?.distanceKm;
    const straightLine = quote?.straightLineKm;
    const mapped = quote?.mappedKm;
    const fare = discounted ? quote?.discountedFare : quote?.regularFare;

    $('originText').textContent = origin?.name ?? '—';
    $('destText').textContent = destination?.name ?? '—';
    $('routeLabel').textContent = 'Selected Route';
    $('routeText').textContent = !snapshot ? '—' : origin && destination
        ? origin.label + ' → ' + destination.label
        : 'Choose two stops';
    $('distLabel').textContent = straightLine ? 'Straight line' : 'Distance';
    $('distText').textContent = straightLine
        ? (straightLine < 0.1 ? '<0.1 km' : straightLine.toFixed(1) + ' km')
        : mapped ? mapped + ' km' : distance ? distance + ' km' : '—';
    const matrixFare = source === 'database' && quote?.isMatrixFare === true;
    $('fareLabel').textContent = !fare ? 'FARE PRICE' : !matrixFare ? 'ESTIMATED FARE'
        : saved ? 'SAVED MATRIX FARE' : 'MATRIX FARE';
    $('fareBadge').textContent = discounted ? 'Discounted' : 'Regular';
    $('fareAmount').textContent = fare ? pesos(fare) : '—';
    $('regularAmount').textContent = fare ? pesos(quote.regularFare) : '-';
    $('discountAmount').textContent = fare && discounted ? pesos(quote.regularFare - fare) : '-';

    let hint = '';
    if (fare) {
        hint = straightLine && !journey ? 'No matching trip in this direction. Straight-line estimate only.'
            : matrixFare ? (saved ? 'Saved matrix fare.' : 'Matrix fare.')
            : 'This is an estimate. Fares may be higher.';
    } else if (snapshot) {
        if (!origin && !destination) hint = 'Choose two stops to see a fare.';
        else if (!origin) hint = 'Choose an origin.';
        else if (!destination) hint = 'Choose a destination.';
        else if (origin.id === destination.id) hint = 'Choose two different stops.';
        else if (mappedTrip && !mappedTrip.line) hint = 'No reliable distance for this route.';
        else if (mappedTrip && vehicle !== 'Modern') hint = 'Choose Modern for this mapped trip.';
        else hint = 'No fare for this trip. Try another stop.';
    }
    $('tripHint').classList.toggle('no-fare', Boolean(snapshot && origin && destination && !fare));
    $('tripHint').textContent = hint;
    let path = mappedTrip ? null : estimatePath ?? journeyPath(snapshot?.data, journey);
    if (mappedTrip && quote) {
        const line = segmentLine(mappedTrip, origin.index, destination.index);
        if (line) path = { line, stops: stops.slice(origin.index, destination.index + 1).map(s => s.id) };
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
        message.textContent = !snapshot ? 'Map unavailable.'
            : points.origin && points.destination ? 'No map for this trip.' : 'Choose stops in Details.';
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
                padding: mapPadding(), maxZoom: 15, animate: false
            });
        }
    }
    document.dispatchEvent(new CustomEvent('farelang:points-changed', { detail: { ...points } }));
}

function clearError(input) {
    input.removeAttribute('aria-invalid');
    $(input.id + 'Error').textContent = '';
}

function select(kind, stop) {
    $('mapMessage').hidden = true;
    clearError(inputs[kind]);
    points[kind] = stop;
    if (kind === 'origin' && stop && !choices('destination', stop).some(s => s.id === points.destination?.id)) {
        points.destination = null;
        inputs.destination.value = '';
        clearError(inputs.destination);
    }
    selecting = kind === 'origin' && stop ? 'destination' : kind;
    pointsChanged();
}

const menus = {};
for (const [kind, input] of Object.entries(inputs)) {
    input.addEventListener('focus', () => selecting = kind);
    menus[kind] = kind === 'origin'
        ? stopDropdown(input, originOptions, chooseOrigin, () => points.origin)
        : stopDropdown(input, () => choices(kind, points.origin), stop => select(kind, stop), () => points.destination);
}

document.querySelectorAll('.toggle-input').forEach(input => input.addEventListener('change', () => {
    if (input.name === 'vehicle') pointsChanged();
    else renderFare();
}));

function renderDistance() {
    const vehicle = $('distanceVehicle').value;
    const rates = (snapshot ?? fareOnly)?.data;
    const table = rates?.estimateFares?.[vehicle];
    const input = $('distanceKm');
    $('distanceGuide').href = '/FareMatrix/' + (vehicle === 'Modern' ? 'EJeep' : 'Traditional');
    $('distanceResult').hidden = true;
    const invalid = !input.validity.valid && (!input.validity.valueMissing || input.validity.badInput);
    input.setAttribute('aria-invalid', String(invalid));
    $('distanceError').textContent = !table ? 'Rates unavailable. Reconnect and reload.'
        : invalid ? 'Use a distance from 1 to 50 km with at most one decimal place.' : '';
    if (!table || !input.validity.valid) return;

    // The server publishes both prices for each tenth of a kilometre.
    const index = Math.round(input.valueAsNumber * 10) - 1;
    const regular = table.regular[index];
    const total = $('distancePassenger').value === 'Regular' ? regular : table.discounted[index];
    $('distanceTotal').textContent = pesos(total);
    $('distanceBreakdown').textContent = 'Regular ' + pesos(regular) + ' · Discount ' + pesos(regular - total);
    const prefix = source === 'demo' ? 'Demo' : 'Published';
    $('distanceVersion').textContent = saved ? savedWarning()
        : prefix + ' matrix v' + rates.version + ' · Effective ' + rates.effectiveDate;
    $('distanceResult').hidden = false;
}

$('openDistance').addEventListener('click', () => {
    $('distanceVehicle').value = document.querySelector('[name=vehicle]:checked').value;
    $('distancePassenger').value = $('passengerDiscounted').checked ? 'Discounted' : 'Regular';
    renderDistance();
    $('distanceDialog').showModal();
});
$('distanceDialog').addEventListener('input', renderDistance);
$('closeDistance').addEventListener('click', () => $('distanceDialog').close());

function savedWarning() {
    return 'Saved ' + savedTime.format((snapshot ?? fareOnly).savedAt) + '.\nFares may be outdated.';
}

function showStatus(message, retry = false, detail = '') {
    $('routeNotice').hidden = !message;
    $('retryRoutes').hidden = !retry;
    $('dataStatus').textContent = message;
    $('dataStatus').title = detail;
}

let connections;
function renderSnapshot(cached) {
    saved = cached;
    $('openDistance').disabled = !snapshot.data.estimateFares;
    if ($('distanceDialog').open) renderDistance();
    const nextStops = labelStops(snapshot.data);
    databaseOrigins = stopChoices(nextStops, snapshot.data.journeys)('origin');
    if (pendingBatches.size) loadOrigins();
    if (mappedTrip) {
        renderFare();
        return;
    }
    const nextConnections = JSON.stringify(snapshot.data.journeys.map(j => [j.originId, j.destinationId]));
    // A fare-only change should leave the viewport, pins and open platform picker alone.
    if (connections === nextConnections && nextStops.length === stops.length && nextStops.every((stop, index) => {
        const previous = stops[index];
        return stop.id === previous.id && stop.label === previous.label && stop.name === previous.name &&
            stop.lat === previous.lat && stop.lng === previous.lng;
    })) {
        renderFare();
        return;
    }
    connections = nextConnections;
    setStops(nextStops);
}

function showUnavailable(reason) {
    $('retryRoutes').disabled = false;
    if (snapshot) {
        renderSnapshot(true);
        showStatus(navigator.onLine ? 'Fares may be outdated' : 'Offline · Fares may be outdated', true, savedWarning());
        return;
    }
    if (fareOnly) {
        saved = true;
        if ($('distanceDialog').open) renderDistance();
        showStatus('Routes unavailable.', true);
        return;
    }
    const offline = !navigator.onLine;
    const message = offline ? 'Offline'
        : reason === 'urn:farelang:no-routes' ? 'No routes available yet'
        : reason === 'urn:farelang:no-fares' ? 'Fares unavailable'
        : 'Routes and fares unavailable';
    showStatus(offline ? 'Offline. Connect to load routes and fares.' : message + '.', !offline);
}

async function refresh(currentFareVersion = null, reconnecting = false) {
    // The local server may be reachable even when the browser reports no network.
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
    } catch (error) {
        if (activeRefresh !== request) return;
        // A publication can be available before any route data has been imported.
        if (!snapshot && error.status === 503 && error.cause !== 'urn:farelang:no-fares') {
            const rates = await fetchFares(source, request).catch(() => null);
            if (activeRefresh !== request) return;
            if (rates) {
                fareOnly = rates;
                saved = false;
                $('openDistance').disabled = false;
                if ($('distanceDialog').open) renderDistance();
                showStatus('Routes unavailable.', true);
                return;
            }
        }
        showUnavailable(error.cause);
        return;
    } finally {
        if (activeRefresh === request) {
            activeRefresh = null;
            $('retryRoutes').disabled = false;
        }
    }
    if (next && !request.signal.aborted) {
        fareOnly = null;
        snapshot = next;
        renderSnapshot(false);
        showStatus('');
    }
}

if (snapshot) renderSnapshot(true);
$('retryRoutes').addEventListener('click', () => refresh(null, true));
window.addEventListener('online', () => {
    refresh(null, true);
    loadMap();
});
window.addEventListener('offline', () => {
    // Check localhost before falling back to the saved fares.
    refresh(null, true);
});

if (source === 'database') {
    function checkFares() {
        if (document.hidden) return;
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

// Leaflet and route geometry load locally. Only the street layer needs internet.
function selectOnMap(kind, stop) {
    if (stop && !choices(kind, points.origin).includes(stop)) {
        inputs[kind].value = '';
        select(kind, null);
        showMessage(kind === 'origin' ? 'Choose a boarding stop.' : 'Choose a later stop in this direction.');
        return;
    }
    inputs[kind].value = stop?.label ?? '';
    select(kind, stop);
    if (!stop) showMessage('No stop within ' + radiusMetres + ' m. Choose one from Details.');
    else if (kind === 'origin' && !points.destination) showMessage(stop.label + ' selected. Pick a destination.');
}

// Nearby platforms can share a name and overlap at city scale. Ask the rider
// which one they mean instead of choosing whichever marker was drawn last.
function pickPlatform(kind, stop, point = stop) {
    if (!stop) return selectOnMap(kind, null);
    const nearby = choices(kind, points.origin).filter(other => other.name.toLowerCase() === stop.name.toLowerCase() &&
        map.distance(point, other) <= radiusMetres);
    if (nearby.length <= 1) return selectOnMap(kind, nearby[0] ?? stop);
    if (!picker.showModal) return showMessage('Choose a platform in Details.');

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
    pilotLayer.clearLayers();
    // Keep the local pilot lines visible without requesting a street map.
    if (!mappedTrip) {
        for (const { legs } of Object.values(snapshot?.data.paths ?? {})) {
            L.polyline(legs, { pane: 'pilot', color: '#617ba3', weight: 3, opacity: 0.55, interactive: false })
                .addTo(pilotLayer);
        }
    }
    for (const stop of stops) {
        const label = document.createElement('span');
        label.textContent = stop.label;
        const marker = L.circleMarker(stop, {
            stopId: stop.id, radius: 7, color: '#062a81', weight: 2, fillColor: 'white', fillOpacity: 1,
            bubblingMouseEvents: false
        }).bindTooltip(label).on('click', () => pickPlatform(selecting, stop)).addTo(stopLayer);
        marker.getElement().setAttribute('aria-label', stop.label);
    }
    fitStops();
    $('locateBtn').disabled = !stops.length || !navigator.geolocation;
}

// Keep pins clear of the route and distance cards, including on a short map.
function mapPadding() {
    return [40, Math.min(108, map.getSize().y * 0.42)];
}

function fitStops() {
    if (stops.length && !points.origin && !points.destination) {
        map.fitBounds(stops, { padding: mapPadding(), maxZoom: 15, animate: false });
    }
}

function initMap() {
    $('map').replaceChildren();
    map = L.map('map', {
        center: [14.5995, 121.0], zoom: 12, zoomSnap: 0.25, minZoom: 8, maxZoom: 18,
        maxBounds: [[14.2, 120.8], [14.9, 121.3]], zoomControl: false
    });
    L.control.zoom({ position: 'topright' }).addTo(map);
    // The archive covers the calculator bounds. Leaflet keeps the stop and route
    // layers interactive even if a browser can't render the vector tiles.
    if (window.protomapsL) {
        window.protomapsL.leafletLayer({
            url: '/maps/metro-manila-20261218.pmtiles',
            bounds: map.options.maxBounds, maxDataZoom: 13, noWrap: true,
            flavor: 'light', lang: 'en', className: 'local-streets',
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap contributors</a>'
        }).addTo(map);
    }
    const streets = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
        attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap contributors</a>',
        zIndex: 2, className: 'online-streets'
    });
    L.control.layers({}, { 'Street map (online)': streets }).addTo(map);
    window.addEventListener('offline', () => map.removeLayer(streets));
    map.createPane('pilot').style.zIndex = 350; // Between street tiles and the selected route.
    pilotLayer = L.layerGroup().addTo(map);
    routeLayer = L.layerGroup().addTo(map);
    stopLayer = L.layerGroup().addTo(map);
    pinLayer = L.layerGroup().addTo(map);
    let resizeTimer;
    new ResizeObserver(() => {
        map.invalidateSize({ debounceMoveend: true });
        clearTimeout(resizeTimer);
        resizeTimer = setTimeout(() => {
            if (points.origin && points.destination) pointsChanged();
            else fitStops();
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

// Retry transient asset failures even if the browser never went offline.
const leafletBase = '/lib/leaflet/leaflet';
const stylesheet = document.createElement('link');
stylesheet.rel = 'stylesheet';
stylesheet.href = leafletBase + '.css';

let mapRetry;
function retryAsset(event) {
    event.target.remove();
    clearTimeout(mapRetry);
    mapRetry = setTimeout(() => {
        if (!map) loadMap(false);
    }, 1200);
}

function loadMap(retry = true) {
    if (map) {
        map.eachLayer(layer => {
            if (layer instanceof L.TileLayer) layer.redraw();
        });
        return;
    }
    function whenReady() {
        if (!map && window.L && stylesheet.sheet) initMap();
    }
    if (!stylesheet.isConnected) {
        stylesheet.onload = whenReady;
        stylesheet.onerror = retry ? retryAsset : () => stylesheet.remove();
        document.head.append(stylesheet);
    }
    if (!document.getElementById('leafletScript')) {
        const script = document.createElement('script');
        script.id = 'leafletScript';
        script.src = leafletBase + '.js';
        script.onload = whenReady;
        script.onerror = retry ? retryAsset : () => script.remove();
        document.head.append(script);
    }
}
loadMap();
