// QA for the unpriced Lawton–PITX pilot and automatic estimates. Public data only.
const { chromium, devices } = require('playwright-core');
const assert = require('node:assert/strict');
const origin = process.argv.slice(2).find(arg => !arg.startsWith('--'));
const root = new URL(origin || 'https://localhost:7044');
assert.ok(root.hostname === 'localhost' && ['http:', 'https:'].includes(root.protocol));
const noTrips = process.argv.includes('--no-trips');
const sample = process.argv.includes('--sample');
assert.ok(!(noTrips && sample), 'Choose either --no-trips or --sample');
const expected = process.argv.includes('--routes-only') ? [] :
    [['Traditional', '20.00', '16.00'], ['EJeep', '24.25', '19.25']];

async function assess(browser, mobile) {
    const ctx = await browser.newContext({ baseURL: root.origin,
        ...(mobile ? devices['Pixel 7'] : { viewport: { width: 1366, height: 900 } }),
        reducedMotion: 'reduce', permissions: [] });
    const page = await ctx.newPage();
    page.setDefaultTimeout(30000);
    const tiles = 'https://tile.openstreetmap.org/**';
    let tileRequests = 0;
    await page.route(tiles, route => {
        tileRequests++;
        return route.abort();
    });
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    async function open(path) {
        const res = await page.goto(path, { waitUntil: 'domcontentloaded', timeout: 60000 });
        assert.equal(res.status(), 200, path);
        // DOMContentLoaded can precede the CDN's stylesheet responses. Check
        // the rendered layout only once every first-party stylesheet is ready.
        await page.waitForFunction(() => {
            const links = [...document.querySelectorAll('link[rel="stylesheet"][href^="/css/"]')];
            return links.length > 0 && links.every(link => link.sheet !== null);
        });
        await page.evaluate(() => document.fonts.ready);
        const widths = await page.evaluate(() => [document.documentElement.scrollWidth, window.innerWidth]);
        assert.ok(widths[0] <= widths[1] + 1, path + ' overflows ' + widths);
        return res;
    }
    async function reportLink() {
        const link = page.locator('a[href*="ltfrb.gov.ph/complaints"]');
        assert.equal(await link.count(), 1);
        assert.equal(await link.getAttribute('href'), 'https://ltfrb.gov.ph/complaints/');
        assert.match(await link.getAttribute('rel'), /noreferrer/);
    }
    try {
        console.log(root.origin, mobile ? 'Pixel 7 emulation' : 'Desktop', page.viewportSize());
        for (const [type, regular, student] of expected) {
            const res = await open('/FareMatrix/' + type);
            assert.match(res.headers()['cache-control'], /no-store/);
            const rows = await page.locator('table tbody tr').evaluateAll(elements =>
                elements.map(tr => Array.from(tr.cells, cell => cell.textContent.trim())));
            assert.equal(rows.length, 50);
            rows.forEach(([distance, r, s], i) => {
                assert.equal(distance, String(i + 1));
                assert.match(r, /^₱\d+\.\d{2}$/);
                assert.match(s, /^₱\d+\.\d{2}$/);
            });
            assert.deepEqual(rows[6], ['7', '₱' + regular, '₱' + student]);
            console.log(type, rows.length, 'rows, 7 km', rows[6]);
        }
        for (const [type, regular, student] of expected) {
            await open('/Calculator');
            if (mobile) await page.click('#sheetToggle');
            if (noTrips) {
                await page.locator('#dataStatus').filter({ hasText: 'Routes unavailable.' }).waitFor();
                assert.ok(await page.isDisabled('#locationInput'));
                assert.ok(await page.isVisible('#retryRoutes'));
            }
            await page.click('#openDistance');
            await page.selectOption('#distanceVehicle', type === 'EJeep' ? 'Modern' : 'Traditional');
            await page.selectOption('#distancePassenger', 'Student');
            await page.fill('#distanceKm', '7');
            assert.ok((await page.innerText('#distanceBreakdown')).includes(regular));
            assert.equal(await page.innerText('#distanceTotal'), '₱' + student);
            await page.click('#closeDistance');
            await reportLink();
            console.log(type, '7 km quote matched');
        }
        if (noTrips) {
            const routes = await page.request.get('/api/routes');
            assert.equal(routes.status(), 503);
            assert.equal((await routes.json()).type, 'urn:farelang:no-routes');
            assert.equal(await page.evaluate(() => localStorage.getItem('farelang.routes.v1.database')), null);
            assert.deepEqual(errors, []);
            console.log('Fresh client with zero trips and published rate tables passed');
            return;
        }
        // Finish navigation away from the quote page before listening for this load's response.
        await page.goto('about:blank');
        const [api] = await Promise.all([page.waitForResponse(root.origin + '/api/routes'), (async () => {
            await open('/Calculator');
            await page.waitForFunction(() => !document.querySelector('#locationInput').disabled ||
                (!document.querySelector('#retryRoutes').hidden && !document.querySelector('#retryRoutes').disabled));
            if (await page.locator('#locationInput').isDisabled()) {
                console.log('Initial connection timed out, using Refresh routes');
                if (mobile) await page.click('#sheetToggle');
                await page.click('#retryRoutes');
                if (mobile) await page.click('#sheetToggle');
            }
        })()]);
        assert.equal(api.status(), 200);
        assert.match(api.headers()['cache-control'], /no-store/);
        const payload = await api.json();
        assert.equal(payload.source, 'database');
        const sampleStops = payload.stops.filter(stop => stop.id.startsWith('SAMPLE-'));
        const sampleTrips = payload.journeys.filter(j => j.routeId.startsWith('SAMPLE-'));
        const pilot = payload.journeys.filter(j => j.routeId.startsWith('MJ_OSM_'));
        assert.equal(payload.stops.length - sampleStops.length, 25);
        assert.equal(sampleStops.length, sample ? 3 : 0);
        assert.equal(sampleTrips.length, sample ? 12 : 0);
        assert.equal(pilot.length, 157);
        assert.equal(payload.journeys.length, pilot.length + sampleTrips.length);
        for (const trip of sampleTrips) {
            assert.equal(trip.confidence, 'Estimated');
            assert.equal(trip.isMatrixFare, false);
            assert.ok(trip.distanceKm > 0 && trip.regularFare > trip.discountedFare && trip.discountedFare > 0);
        }
        // Older deployments omit mapEstimate. A partial pilot must fail this check.
        const mapped = pilot.some(j => Object.hasOwn(j, 'mapEstimate'));
        for (const j of pilot) {
            assert.deepEqual([j.distanceKm, j.regularFare, j.discountedFare], [null, null, null]);
            assert.equal(j.confidence, 'Not verified');
            assert.notEqual(j.fareEligible, true);
            if (mapped) {
                assert.equal(j.isMatrixFare, false);
                assert.ok(j.mapEstimate, j.originId + ' → ' + j.destinationId);
                const { distanceKm, regularFare, discountedFare } = j.mapEstimate;
                assert.ok(Number.isFinite(distanceKm) && distanceKm > 0 && distanceKm <= 50);
                const subtotal = 17 + 2.40 * Math.max(0, distanceKm - 4);
                assert.equal(regularFare, Math.round(subtotal * 4) / 4);
                assert.equal(discountedFare, Math.round(subtotal * 0.8 * 4) / 4);
            }
        }
        await page.waitForFunction(() => navigator.serviceWorker.controller && !document.querySelector('#locationInput').disabled);
        await reportLink();
        const text = id => page.locator('#' + id).textContent();
        const select = async (from, to) => {
            await page.fill('#locationInput', from);
            await page.fill('#destinationInput', to);
            assert.equal(await text('routeText'), from + ' → ' + to);
        };
        const estimate = async (distance, amount, alongRoute = false) => {
            assert.equal(await text('fareLabel'), 'ESTIMATED FARE');
            assert.equal(await text('fareAmount'), amount);
            assert.equal(await text('distLabel'), alongRoute ? 'Distance' : 'Straight line');
            assert.equal(await text('distText'), distance);
            assert.match(await text('tripHint'), alongRoute ? /This is an estimate/ : /estimate/i);
        };
        const outbound = () => mapped ? estimate('11.997 km', '₱36.25', true) : estimate('9.6 km', '₱30.50');
        const college = 'Manila Tytana College';
        const seaside = 'Seaside Boulevard';
        if (mobile) await page.click('#sheetToggle');
        if (sample) {
            await select('Sample Market', 'Sample Terminal');
            await estimate('7 km', '₱20.00', true);
            await select('Sample Terminal', 'Sample Market');
            await estimate('8 km', '₱22.00', true);
            console.log('Sample outbound and return estimates matched');
        }
        async function rejectPair(from, to) {
            await page.fill('#locationInput', from);
            await page.fill('#destinationInput', to);
            await page.locator('#destinationInput').blur();
            assert.equal(await text('fareAmount'), '—');
            assert.equal(await text('distText'), '—');
            assert.equal(await page.getAttribute('#destinationInput', 'aria-invalid'), 'true');
        }
        await rejectPair(college, seaside);
        assert.equal(await text('fareAmount'), '—');
        assert.match(await text('destinationInputError'), /later stop/);
        const choose = id => page.check('#' + id);
        await choose('vehicleModern');
        assert.equal(await text('fareAmount'), '—');
        await select(seaside, college);
        await choose('passengerDiscounted');
        await estimate(mapped ? '0.407 km' : '0.4 km', '₱13.50', mapped);
        assert.equal(await text('regularAmount'), '₱17.00');
        assert.equal(await text('discountAmount'), '₱3.50');
        await choose('passengerRegular');
        assert.equal(await text('discountAmount'), '-');
        await select(seaside, college);
        await estimate(mapped ? '0.407 km' : '0.4 km', '₱17.00', mapped);
        if (mapped) {
            await choose('vehicleTraditional');
            await estimate('0.407 km', '₱14.00', true);
            await choose('passengerDiscounted');
            await estimate('0.407 km', '₱11.25', true);
            assert.equal(await text('discountAmount'), '₱2.75');
            await choose('passengerRegular');
            await choose('vehicleModern');
        }
        await page.fill('#destinationInput', '');
        assert.equal(await text('fareAmount'), '—');
        assert.equal(await text('distText'), '—');
        await rejectPair(college, college);
        assert.equal(await text('fareAmount'), '—');
        assert.equal(await text('distText'), '—');
        console.log('Short trip estimates, vehicle and passenger changes, invalid selections passed');

        // Distinct PITX platforms are 9.607 and 9.519 km from Lawton in a straight line.
        const lawton = 'Plaza Lawton';
        await select(lawton, 'PITX (arrival)');
        await outbound();
        await page.fill('#locationInput', 'PITX (arrival)');
        await page.locator('#locationInput').blur();
        assert.equal(await page.getAttribute('#locationInput', 'aria-invalid'), 'true');
        assert.equal(await text('fareAmount'), '—');
        await select('PITX (departure)', lawton);
        await estimate(mapped ? '11.473 km' : '9.5 km', mapped ? '₱35.00' : '₱30.25', mapped);
        console.log('Both directions matched, reverse arrival rejected, 157 journeys without approved fares,',
            mapped ? 'mapped estimates' : 'legacy straight-line estimates');
        const layers = page.locator('.leaflet-control-layers-toggle');
        await layers.waitFor();
        if (mapped) assert.equal(await page.locator('.leaflet-pilot-pane path').count(), 2);
        assert.equal(tileRequests, 0, 'External street tiles must be opt-in');
        await page.waitForSelector('#map .local-streets canvas.leaflet-tile-loaded', { state: 'attached' });
        if (mobile) await page.click('#sheetToggle');
        await layers.press('Enter');
        const streets = page.getByRole('checkbox', { name: 'Street map (online)' });
        await Promise.all([page.waitForRequest(tiles, { timeout: 10000 }), streets.press('Space')]);
        await page.waitForSelector('#map .online-streets img.leaflet-tile', { state: 'attached', timeout: 5000 });
        assert.ok(tileRequests > 0);
        assert.ok(await streets.isChecked());
        await streets.press('Space');
        assert.ok(!await streets.isChecked());
        await page.waitForSelector('#map .online-streets', { state: 'detached' });
        await page.waitForSelector('#map .local-streets canvas.leaflet-tile-loaded', { state: 'visible' });
        await estimate(mapped ? '11.473 km' : '9.5 km', mapped ? '₱35.00' : '₱30.25', mapped);
        console.log('Local map by default, optional street layer and unchanged estimate passed');
        const stamp = () => page.evaluate(() => JSON.parse(localStorage.getItem('farelang.routes.v1.database')).savedAt);
        const before = await stamp();
        await ctx.setOffline(true);
        const offline = await page.reload({ waitUntil: 'domcontentloaded' });
        assert.ok(offline.fromServiceWorker());
        await page.waitForSelector('#locationInput:enabled', { state: 'attached' });
        await page.waitForSelector('#retryRoutes:enabled');
        assert.equal(await text('dataStatus'), 'Offline · Fares may be outdated');
        assert.ok(await page.isEnabled('#openDistance'));
        assert.equal(await stamp(), before);
        assert.equal(await page.locator('#locationInput').inputValue(), '');
        if (mobile) await page.click('#sheetToggle');
        await rejectPair(college, seaside);
        await choose('vehicleModern');
        await select(lawton, 'PITX (arrival)');
        await outbound();
        const [refresh] = await Promise.all([page.waitForResponse(root.origin + '/api/routes'), ctx.setOffline(false)]);
        assert.equal(refresh.status(), 200);
        await page.waitForFunction(t => JSON.parse(localStorage.getItem(
            'farelang.routes.v1.' + document.body.dataset.routeSource)).savedAt > t, before);
        assert.ok(await stamp() > before);
        assert.equal(await text('dataStatus'), '');
        assert.equal(await text('routeText'), lawton + ' → PITX (arrival)');
        await outbound();
        console.log('Offline reload, stale fare warning, reconnection and selected route passed');
        assert.equal(await page.locator('#manualQuote').count(), 0);
        assert.deepEqual(errors, []);
    } finally { await ctx.close(); }
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        console.log('Chrome', browser.version());
        for (const mobile of [false, true]) {
            try { await assess(browser, mobile); }
            catch (e) { process.exitCode = 1; console.error(e.message, e.stack?.split('\n')[1]); }
        }
    } finally { await browser.close(); }
})();
