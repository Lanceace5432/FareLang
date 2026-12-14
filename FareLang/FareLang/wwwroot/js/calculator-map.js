import { fetchRoutes, savedRoutes, matchJourney } from './calculator-data.js';

const $ = id => document.getElementById(id);
const source = document.body.dataset.routeSource;
const inputs = { origin: $('locationInput'), destination: $('destinationInput') };
const points = { origin: null, destination: null };
const pesos = amount => '₱' + amount.toFixed(2);
const date = new Intl.DateTimeFormat('en-PH', { dateStyle: 'medium', timeStyle: 'short' });
let snapshot = savedRoutes(source);
let loading = false;
let selecting = 'origin';
let stops = [];
let map, stopLayer, pinLayer, messageTimer;

function showMessage(text) {
    $('mapMessage').textContent = text;
    $('mapMessage').hidden = false;
    clearTimeout(messageTimer);
    messageTimer = setTimeout(() => $('mapMessage').hidden = true, 5000);
}

// Display only the directed, vehicle-specific quote calculated by the server.
function renderFare() {
    const { origin, destination } = points;
    const vehicle = document.querySelector('[name=vehicle]:checked').value;
    const discounted = $('passengerDiscounted').checked;
    const journey = origin && destination &&
        matchJourney(snapshot.data, origin.id, destination.id, vehicle);
    const distance = journey?.distanceKm;
    const confidence = journey?.confidence;
    const fare = discounted ? journey?.discountedFare : journey?.regularFare;

    $('originText').textContent = origin?.label ?? '—';
    $('destText').textContent = destination?.label ?? '—';
    $('routeText').textContent = origin && destination
        ? (journey ? journey.routeId + ' · ' : '') + origin.label + ' → ' + destination.label
        : 'Choose two stops';
    $('distLabel').textContent = confidence ?? 'Distance';
    $('distText').textContent = distance ? distance + ' km' : '—';
    $('fareLabel').textContent = confidence === 'Estimated' ? 'ESTIMATED FARE' : 'FARE';
    $('fareBadge').textContent = vehicle + (discounted ? ' · Discounted' : ' · Regular');
    $('fareAmount').textContent = fare ? pesos(fare) : '—';
    $('fareBreakdown').textContent = fare && discounted
        ? 'Regular ' + pesos(journey.regularFare) + ' · Discount ' + pesos(journey.regularFare - fare)
        : '';

    let status = 'Choose two stops to see a fare.';
    if (!snapshot) status = '';
    else if (origin && destination) {
        if (origin.id === destination.id) status = 'Choose two different stops.';
        else if (!journey) status = 'No matching ' + vehicle.toLowerCase() + ' trip in this direction.';
        else if (confidence === 'Not verified') status = 'Not verified · No usable distance for this trip. Fare unavailable.';
        else if (confidence === 'Estimated') status = 'Estimated ' + distance + ' km · Fare may vary.';
        else status = 'Verified distance · ' + distance + ' km along this route.';
    }
    $('distanceStatus').textContent = status;
}

function pointsChanged() {
    renderFare();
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
            map.fitBounds([points.origin, points.destination], {
                padding: [40, Math.min(90, map.getSize().y / 3)], maxZoom: 15
            });
        }
    }
    document.dispatchEvent(new CustomEvent('farelang:points-changed', { detail: { ...points } }));
}

function select(kind, stop) {
    $('mapMessage').hidden = true;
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
        if (input.value && !points[kind]) showMessage('Choose a stop from the list.');
    });
}

document.querySelectorAll('.toggle-input').forEach(input => input.addEventListener('change', renderFare));

function renderSnapshot(cached) {
    const { data, savedAt } = snapshot;
    const counts = new Map();
    for (const { name } of data.stops) {
        const key = name.toLowerCase();
        counts.set(key, (counts.get(key) ?? 0) + 1);
    }
    stops = data.stops.map(stop => ({
        ...stop,
        label: counts.get(stop.name.toLowerCase()) > 1 ? stop.name + ' (' + stop.id + ')' : stop.name
    }));
    $('stopList').replaceChildren(...stops.map(stop => new Option(stop.label, stop.label)));
    for (const [kind, input] of Object.entries(inputs)) {
        input.disabled = false;
        if (points[kind]) {
            points[kind] = stops.find(stop => stop.id === points[kind].id) ?? null;
            input.value = points[kind]?.label ?? '';
        }
    }
    const origin = data.source === 'demo' ? 'Demo fares only' : 'Published fares';
    const saved = cached ? ' · Saved ' + date.format(savedAt) + '. May be outdated.' : '';
    $('dataStatus').textContent = origin + ' · v' + data.version + ' effective ' + data.effectiveDate + saved;
    $('dataStatus').toggleAttribute('data-warning', cached || data.source === 'demo');
    $('retryRoutes').hidden = !cached;
    drawStops();
    pointsChanged();
}

async function refresh() {
    if (loading) return;
    loading = true;
    $('retryRoutes').disabled = true;
    let cached = false;
    try {
        snapshot = await fetchRoutes(source);
    } catch {
        cached = true;
    }
    loading = false;
    $('retryRoutes').disabled = false;
    if (snapshot) renderSnapshot(cached);
    else {
        $('dataStatus').textContent = 'Routes unavailable. Connect to load data for the first time.';
        $('retryRoutes').hidden = false;
        renderFare();
    }
}

if (snapshot) renderSnapshot(true);
$('retryRoutes').addEventListener('click', refresh);
window.addEventListener('online', refresh);
window.addEventListener('offline', () => { if (snapshot) renderSnapshot(true); });
refresh();

// Leaflet is optional. Stop selection and pricing work even when the CDN is unreachable.
function selectOnMap(kind, stop) {
    inputs[kind].value = stop?.label ?? '';
    select(kind, stop);
    if (!stop) showMessage('No stop within 150 m. Choose one from Trip details.');
    else if (kind === 'origin' && !points.destination) showMessage(stop.label + ' selected. Pick a destination.');
}

function nearestStop(point) {
    // This radius only resolves a map tap to a stop. It never determines the billed distance.
    let nearest = null;
    let limit = 150;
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
        L.circleMarker(stop, {
            radius: 7, color: '#062a81', weight: 2, fillColor: 'white', fillOpacity: 1,
            bubblingMouseEvents: false
        }).bindTooltip(label).on('click', () => selectOnMap(selecting, stop)).addTo(stopLayer);
    }
    $('locateBtn').disabled = !stops.length || !navigator.geolocation;
}

function initMap() {
    $('map').replaceChildren();
    map = L.map('map', {
        center: [14.5995, 121.0], zoom: 12, minZoom: 11, maxZoom: 18,
        maxBounds: [[14.2, 120.8], [14.9, 121.3]], zoomControl: false
    });
    L.control.zoom({ position: 'topright' }).addTo(map);
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
        attribution: '&copy; OpenStreetMap contributors'
    }).addTo(map);
    stopLayer = L.layerGroup().addTo(map);
    pinLayer = L.layerGroup().addTo(map);
    new ResizeObserver(() => map.invalidateSize({ debounceMoveend: true })).observe(map.getContainer());
    map.on('click', event => {
        if (stops.length) selectOnMap(selecting, nearestStop(event.latlng));
    });
    $('locateBtn').addEventListener('click', () => {
        showMessage('Looking for a nearby stop…');
        navigator.geolocation.getCurrentPosition(position => {
            const point = L.latLng(position.coords.latitude, position.coords.longitude);
            const stop = nearestStop(point);
            if (stop) map.setView(stop, 15);
            selectOnMap('origin', stop);
        }, () => showMessage('Could not get your location. Pick a stop instead.'), { timeout: 10000 });
    });
    drawStops();
    pointsChanged();
}

const leaflet = document.createElement('script');
leaflet.src = 'https://cdnjs.cloudflare.com/ajax/libs/leaflet/1.9.4/leaflet.js';
leaflet.onload = initMap;
document.head.append(leaflet);
