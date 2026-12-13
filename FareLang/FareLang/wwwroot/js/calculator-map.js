(function () {
    'use strict';

    const $ = (id) => document.getElementById(id);
    const sheet = document.querySelector('.left-col');
    const compact = matchMedia('(max-width: 900px)');
    const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
    const sheetToggle = $('sheetToggle');
    let sheetAnimation;

    function setExpanded(expanded) {
        sheet.classList.toggle('open', expanded);
        sheetToggle.setAttribute('aria-expanded', String(expanded));
        sheetToggle.disabled = !compact.matches;
        $('mobileTabs').inert = compact.matches && expanded;
    }

    setExpanded(!compact.matches);
    compact.addEventListener('change', () => {
        sheetAnimation?.cancel();
        setExpanded(!compact.matches);
    });
    reducedMotion.addEventListener('change', () => sheetAnimation?.cancel());
    sheetToggle.addEventListener('click', () => {
        const startHeight = sheet.getBoundingClientRect().height;
        sheetAnimation?.cancel();
        setExpanded(!sheet.classList.contains('open'));
        if (reducedMotion.matches) return;

        const endHeight = sheet.getBoundingClientRect().height;
        const styles = getComputedStyle(document.body);
        sheetAnimation = sheet.animate(
            [{ height: startHeight + 'px' }, { height: endHeight + 'px' }],
            {
                duration: parseFloat(styles.getPropertyValue('--sheet-duration')),
                easing: styles.getPropertyValue('--sheet-easing').trim()
            }
        );
    });

    const buttons = document.querySelectorAll('.toggle-btn');
    buttons.forEach(button => button.addEventListener('click', () => {
        const discounted = button.dataset.type === 'discounted';
        buttons.forEach(option => {
            option.classList.toggle('active', option === button);
            option.setAttribute('aria-pressed', String(option === button));
        });
        $('fareBadge').textContent = button.textContent;
        $('regularPassenger').disabled = discounted;
        $('discountPassenger').hidden = $('discountPassenger').disabled = !discounted;
    }));

    $('distance').addEventListener('input', event => {
        const input = event.target;
        $('distText').textContent = input.value && input.validity.valid ? input.value + ' km' : '—';
    });

    if (!window.L) {
        $('mapMessage').hidden = false;
        $('mapMessage').textContent = 'Map unavailable. Enter a distance to calculate your fare.';
        ['locateBtn', 'locationInput', 'destinationInput'].forEach(id => $(id).disabled = true);
        return;
    }

    /* ============ SETTINGS ============ */

    // Approximate outline of NCR: [latitude, longitude]
    const NCR_POLYGON = [
        [14.770, 120.950], [14.765, 121.000], [14.785, 121.045], [14.760, 121.110],
        [14.700, 121.120], [14.640, 121.150], [14.590, 121.130], [14.540, 121.100],
        [14.490, 121.075], [14.420, 121.060], [14.350, 121.050], [14.380, 121.000],
        [14.430, 120.980], [14.500, 120.980], [14.600, 120.955], [14.690, 120.930]
    ];

    const NCR_BOUNDS = L.latLngBounds(NCR_POLYGON);   
    const NCR_CENTER = [14.5995, 121.0];

    // The 16 cities + 1 municipality of NCR 
    const NCR_CITIES = [
        'caloocan', 'las pinas', 'makati', 'malabon', 'mandaluyong', 'manila',
        'marikina', 'muntinlupa', 'navotas', 'paranaque', 'pasay', 'pasig',
        'pateros', 'quezon city', 'san juan', 'taguig', 'valenzuela'
    ];

    // SAMPLE stops. Replace with the real dataset 
    const STOPS = [
        { name: 'Cubao', lat: 14.6196, lng: 121.0530 },
        { name: 'Divisoria', lat: 14.6015, lng: 120.9710 },
        { name: 'Quiapo', lat: 14.5995, lng: 120.9842 },
        { name: 'Monumento', lat: 14.6540, lng: 120.9840 },
        { name: 'SM North EDSA', lat: 14.6563, lng: 121.0291 },
        { name: 'Mandaluyong City Hall', lat: 14.5794, lng: 121.0359 },
        { name: 'Ayala Avenue', lat: 14.5547, lng: 121.0244 }
    ];

    /* ============ STATE ============ */

    const points = { origin: null, destination: null };
    const markers = { origin: null, destination: null };
    let selecting = 'origin';  

    /* ============ HTML ELEMENTS ============ */

    const locationInput = $('locationInput');
    const destinationInput = $('destinationInput');
    const originText = $('originText');
    const destText = $('destText');
    const routeText = $('routeText');
    const mapMessage = $('mapMessage');
    const locateBtn = $('locateBtn');
    const stopList = $('stopList');

    /* ============ MAP ============ */

    const map = L.map('map', {
        center: NCR_CENTER,
        zoom: 12,
        minZoom: 11,
        maxZoom: 18,
        maxBounds: NCR_BOUNDS.pad(1.0),
        maxBoundsViscosity: 1.0,
        zoomControl: false
    });

    L.control.zoom({ position: 'topright' }).addTo(map);

    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
        attribution: '&copy; OpenStreetMap contributors'
    }).addTo(map);

    // Dashed outline 
    L.polygon(NCR_POLYGON, {
        color: '#f66c31', weight: 2, dashArray: '6 6',
        fill: false, interactive: false
    }).addTo(map);

    new ResizeObserver(() => map.invalidateSize({ debounceMoveend: true })).observe($('map'));

    /* ============ FUNCTIONS ============ */
    function insideNcr(latlng) {
        let inside = false;
        for (let i = 0, j = NCR_POLYGON.length - 1; i < NCR_POLYGON.length; j = i++) {
            const yi = NCR_POLYGON[i][0], xi = NCR_POLYGON[i][1];
            const yj = NCR_POLYGON[j][0], xj = NCR_POLYGON[j][1];
            const crosses = ((yi > latlng.lat) !== (yj > latlng.lat)) &&
                (latlng.lng < (xj - xi) * (latlng.lat - yi) / (yj - yi) + xi);
            if (crosses) inside = !inside;
        }
        return inside;
    }

    let messageTimer;
    function showMessage(text) {
        mapMessage.textContent = text;
        mapMessage.hidden = false;
        clearTimeout(messageTimer);
        messageTimer = setTimeout(function () { mapMessage.hidden = true; }, 5000);
    }

    function makeDragScroll(el) {
        let startX = 0;
        let startScroll = 0;
        let dragging = false;

        el.addEventListener('pointerdown', function (e) {
            if (e.pointerType !== 'mouse') return;
            dragging = true;
            startX = e.clientX;
            startScroll = el.scrollLeft;
            el.classList.add('dragging');
            el.setPointerCapture(e.pointerId);
        });

        el.addEventListener('pointermove', function (e) {
            if (!dragging) return;
            el.scrollLeft = startScroll - (e.clientX - startX);
        });

        function stop() {
            dragging = false;
            el.classList.remove('dragging');
        }
        el.addEventListener('pointerup', stop);
        el.addEventListener('pointercancel', stop);
    }

    function makeInputDragScroll(input) {
        let startX = 0;
        let startScroll = 0;
        let moved = false;
        let down = false;

        input.addEventListener('mousedown', function (e) {
            if (document.activeElement === input) return;   
            e.preventDefault();
            down = true;
            moved = false;
            startX = e.clientX;
            startScroll = input.scrollLeft;
        });

        window.addEventListener('mousemove', function (e) {
            if (!down) return;
            const dx = e.clientX - startX;
            if (Math.abs(dx) > 4) moved = true;
            input.scrollLeft = startScroll - dx;
        });

        window.addEventListener('mouseup', function () {
            if (!down) return;
            down = false;
            if (!moved) input.focus();   
        });
    }

    function plain(text) {
        return text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
    }

    function addressInNcr(a) {
        const texts = [a.city, a.town, a.municipality, a.state, a.region, a.state_district, a.county]
            .filter(Boolean).map(plain);
        if (texts.length === 0) return null;

        return texts.some(function (t) {
            return t.includes('metro manila') || t.includes('national capital') ||
                NCR_CITIES.some(function (c) { return t.includes(c); });
        });
    }

    async function getPlaceName(latlng) {
        const url = 'https://nominatim.openstreetmap.org/reverse'
            + '?format=jsonv2&zoom=18&addressdetails=1&accept-language=en'
            + '&lat=' + latlng.lat + '&lon=' + latlng.lng;

        try {
            const res = await fetch(url);
            if (!res.ok) throw new Error('HTTP ' + res.status);
            const data = await res.json();

            const a = data.address || {};
            const parts = [
                a.amenity || a.shop || a.tourism || a.building || a.road,
                a.suburb || a.neighbourhood || a.quarter || a.village,
                a.city || a.town || a.municipality
            ].filter(Boolean);
            const unique = parts.filter(function (p, i) { return parts.indexOf(p) === i; });

            let name = unique.length ? unique.join(', ') : null;
            if (!name && data.display_name) {
                name = data.display_name.split(',').slice(0, 3).join(',').trim();
            }
            return { name: name, inNcr: addressInNcr(a) };
        } catch (err) {
            console.warn('Place name lookup failed:', err);
            return null;
        }
    }

    function makeIcon(kind) {
        return L.divIcon({
            className: 'pin pin-' + kind,
            html: '<span class="pin-dot"></span>',
            iconSize: [24, 24],
            iconAnchor: [12, 12]
        });
    }

    function refreshUI(options) {
        const o = points.origin;
        const d = points.destination;

        originText.textContent = o ? o.label : '—';
        destText.textContent = d ? d.label : '—';
        routeText.textContent = (o && d) ? o.label + ' → ' + d.label : '—';
        locationInput.value = o ? o.label : '';
        destinationInput.value = d ? d.label : '';

        if (o && d && !(options && options.noFit)) {
            map.fitBounds(L.latLngBounds([o.lat, o.lng], [d.lat, d.lng]),
                { padding: [80, 80], maxZoom: 15 });
        }

        document.dispatchEvent(new CustomEvent('farelang:points-changed', {
            detail: { origin: o, destination: d }
        }));
    }

    function setPoint(kind, latlng, label) {
        if (!insideNcr(latlng)) {
            showMessage('That spot is outside NCR. FareLang currently supports NCR routes only.');
            return false;
        }
        points[kind] = { lat: latlng.lat, lng: latlng.lng, label: label };

        if (markers[kind]) {
            markers[kind].setLatLng(latlng);
        } else {
            markers[kind] = L.marker(latlng, { icon: makeIcon(kind), keyboard: false, interactive: false }).addTo(map);
        }
        refreshUI();
        return true;
    }

    function choose(kind, latlng, label) {
        const ok = setPoint(kind, latlng, label);
        if (ok && kind === 'origin') {
            selecting = 'destination';
            showMessage('Origin set. Now click your destination (or pick a stop).');
        }
        return ok;
    }

    function clearPoint(kind) {
        points[kind] = null;
        if (markers[kind]) { map.removeLayer(markers[kind]); markers[kind] = null; }
        refreshUI();
    }

    async function chooseWithName(kind, latlng, fallbackLabel) {
        if (!choose(kind, latlng, 'Finding place name…')) return;

        const info = await getPlaceName(latlng);

        const p = points[kind];
        if (!p || p.lat !== latlng.lat || p.lng !== latlng.lng) return;

        if (info && info.inNcr === false) {
            clearPoint(kind);
            selecting = kind;
            showMessage('That spot is outside NCR. FareLang currently supports NCR routes only.');
            return;
        }

        p.label = (info && info.name) || fallbackLabel;
        refreshUI({ noFit: true });
    }

    /* ============ MANUAL SELECTION ============ */

    STOPS.forEach(function (stop) {
        const option = document.createElement('option');
        option.value = stop.name;
        stopList.appendChild(option);
    });

    map.on('click', function (e) {
        const coords = e.latlng.lat.toFixed(5) + ', ' + e.latlng.lng.toFixed(5);
        chooseWithName(selecting, e.latlng, coords);
    });

    locationInput.addEventListener('focus', function () { selecting = 'origin'; });
    destinationInput.addEventListener('focus', function () { selecting = 'destination'; });

    function bindStopInput(input, kind) {
        input.addEventListener('change', function () {
            const text = input.value.trim().toLowerCase();
            if (text === '') { clearPoint(kind); return; }

            const stop = STOPS.find(function (s) { return s.name.toLowerCase() === text; });
            if (!stop) {
                clearPoint(kind);
                showMessage("We couldn't find that stop. Pick one from the list or click the map.");
                return;
            }
            const latlng = L.latLng(stop.lat, stop.lng);
            choose(kind, latlng, stop.name);
            if (!(points.origin && points.destination)) { map.setView(latlng, 14); }
        });
    }
    bindStopInput(locationInput, 'origin');
    bindStopInput(destinationInput, 'destination');

    makeDragScroll(originText);
    makeDragScroll(destText);
    makeDragScroll(routeText);
    makeInputDragScroll(locationInput);
    makeInputDragScroll(destinationInput);

    /* ============ GEOLOCATION ============ */

    function locateUser() {
        if (!('geolocation' in navigator)) {
            showMessage('Your browser does not support location. Please click the map instead.');
            return;
        }
        showMessage('Finding your location…');

        navigator.geolocation.getCurrentPosition(
           
            function (pos) {
                const here = L.latLng(pos.coords.latitude, pos.coords.longitude);
                if (!insideNcr(here)) {
                    showMessage('You appear to be outside NCR. Click the map or pick a stop instead.');
                    return;
                }
                map.setView(here, 15);
                chooseWithName('origin', here, 'My current location');
            },
           
            function (err) {
                console.log('Geolocation error:', err.code, err.message);   
                const reasons = {
                    1: 'Location is blocked. Click the icon beside the address bar and allow Location.',
                    2: 'Your location is unavailable.',
                    3: 'Finding your location took too long.'
                };
                showMessage((reasons[err.code] || 'Could not get your location.') +
                    ' You can also click the map or pick a stop.');
            },
            { enableHighAccuracy: false, timeout: 10000, maximumAge: 60000 }
        );
    }

    locateBtn.addEventListener('click', locateUser);

    if (navigator.permissions && navigator.permissions.query) {
        navigator.permissions.query({ name: 'geolocation' }).then(function (result) {
            if (result.state === 'granted') {
                locateUser();
            } else if (result.state === 'prompt') {
                showMessage('Tap "Use my location" to set your origin, or click the map.');
            }
        });
    }
})();
