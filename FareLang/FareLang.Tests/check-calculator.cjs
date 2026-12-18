// Opt-in browser checks. See docs/BE-06.md and docs/BE-16.md.
const assert = require('node:assert/strict');
const { chromium, devices } = require('playwright');

async function check(browser, url, { mobile, pilot, preview = false }) {
    const context = await browser.newContext({
        viewport: mobile ? { width: 390, height: 844 } : { width: 1366, height: 900 },
        isMobile: mobile, hasTouch: mobile, reducedMotion: 'reduce', permissions: [],
        ...(preview && devices['Pixel 7'])
    });
    try {
        const page = await context.newPage();
        const errors = [];
        page.on('pageerror', error => errors.push(error.message));
        const text = id => page.locator('#' + id).textContent();
        const toggle = async () => { if (mobile) await page.click('#sheetToggle'); };
        const select = async (from, to) => {
            await page.fill('#locationInput', from);
            await page.fill('#destinationInput', to);
        };
        const unavailable = async () => {
            assert.equal(await text('distText'), '—');
            assert.equal(await text('fareAmount'), '—');
            assert.equal(await text('fareBreakdown'), '');
        };
        const estimate = async (km, amount, mapped = false) => {
            assert.equal(await text('fareLabel'), 'ESTIMATED FARE');
            assert.equal(await text('fareAmount'), amount);
            assert.equal(await text('distLabel'), mapped ? 'Mapped route' : 'Straight line');
            assert.equal(await text('distText'), (mapped ? km : km.toFixed(1)) + ' km');
            assert.match(await text('tripHint'), mapped ? /Mapped route/ : /Straight-line/);
        };
        const source = pilot ? 'database' : 'demo';
        const readSnapshot = () => page.evaluate(source =>
            JSON.parse(localStorage.getItem('farelang.routes.v1.' + source)), source);
        const liveSnapshot = async action => {
            const [response] = await Promise.all([
                page.waitForResponse(new URL('/api/routes', url).href), action()
            ]);
            assert.equal(response.status(), 200, 'Expected a live route snapshot');
            assert.equal(response.fromServiceWorker(), false, 'The worker must not serve route API responses');
            assert.match(response.headers()['cache-control'] ?? '', /no-store/);
            const data = await response.json();
            assert.equal(data.source, source);
            await page.waitForSelector('#locationInput:enabled', { state: 'attached' });
            await page.waitForSelector('#retryRoutes[hidden]', { state: 'attached' });
            const saved = await readSnapshot();
            assert.ok(saved?.savedAt, 'The browser must persist the public snapshot');
            assert.deepEqual(saved.data, data);
            const label = pilot ? 'Published fares' : 'Demo fares only';
            assert.equal(await text('dataStatus'), label + ' · v' + data.version + ' effective ' + data.effectiveDate);
            return saved;
        };
        const initial = await liveSnapshot(() =>
            page.goto(new URL('/Calculator', url).href, { waitUntil: 'domcontentloaded' }));
        const mapped = pilot && initial.data.journeys.some(j => Object.hasOwn(j, 'mapEstimate'));
        if (mapped) assert.equal(initial.data.journeys.filter(j => j.mapEstimate).length, 157);
        const outbound = discounted => mapped
            ? estimate(11.997, discounted ? '₱29.00' : '₱36.25', true)
            : estimate(9.6, discounted ? '₱24.25' : '₱30.50');
        await page.waitForFunction(() => !!navigator.serviceWorker?.controller);
        assert.equal(await page.locator('body').getAttribute('data-route-source'), source);
        const from = pilot ? 'Plaza Lawton' : 'Cubao';
        const to = pilot ? 'PITX (arrival)' : 'Quiapo';
        const route = pilot ? 'MJ_OSM_9279677' : 'DEMO-M';
        const checkQuote = async () => {
            assert.ok((await text('routeLabel')).includes(route));
            assert.equal(await text('routeText'), from + ' → ' + to);
            assert.ok(await page.locator('#routeText').evaluate(el => el.scrollWidth <= el.clientWidth));
            assert.ok(await page.locator('#tripChecks').isVisible());
            assert.equal(await text('distanceStatus'), pilot ? 'Not verified' : 'Estimated · 10 km');
            assert.equal(await text('eligibilityStatus'), pilot ? 'Pending' : 'Demo only');
            if (pilot) {
                await outbound(true);
                assert.equal(await text('fareBreakdown'), mapped
                    ? 'Regular ₱36.25 · Discount ₱7.25' : 'Regular ₱30.50 · Discount ₱6.25');
                return;
            }
            assert.equal(await text('distLabel'), 'Estimated');
            assert.equal(await text('distText'), '10 km');
            assert.equal(await text('tripHint'), 'Fare may vary.');
            assert.equal(await text('fareAmount'), '₱25.00');
            assert.equal(await text('fareBreakdown'), 'Regular ₱31.50 · Discount ₱6.50');
        };

        if (preview) {
            // The preview must work independently of the map CDN and geolocation.
            await toggle();
            await select(from, to);
            await page.check('#vehicleModern');
            await outbound(false);
            await page.check('#passengerDiscounted');
            await checkQuote();
        } else {
            await page.waitForSelector('#locateBtn:enabled');
            await page.click('#locateBtn');
            await page.getByText(/Could not get your location/).waitFor();
            await toggle();
            await page.check('#vehicleModern');
            await toggle();
            // Select both points on the real map, including the overlapping PITX markers.
            await page.locator('#map [aria-label="' + from + '"]').click();
            await page.locator('#map [aria-label="' + to + '"]').click();
            if (pilot) await page.getByRole('button', { name: to, exact: true }).click();
            if (pilot) await outbound(false);
            else assert.equal(await text('fareAmount'), '₱31.50');
            assert.match(await text('dataStatus'), /v1 effective 2026-09-28/);
            await toggle();
            await page.check('#passengerDiscounted');
            await checkQuote();
            assert.equal(await page.locator('.complaint a').getAttribute('href'), 'https://ltfrb.gov.ph/complaints/');
            await select(to, from);
            if (pilot) await estimate(9.6, '₱24.25');
            else await estimate(7.7, '₱20.75');
            assert.ok(await page.locator('#tripChecks').isHidden());
            assert.match(await text('tripHint'), /No matching modern trip/);
            if (!pilot) {
                await select(from, 'Divisoria');
                assert.equal(await text('distanceStatus'), 'Not verified');
                await estimate(9, '₱23.25');
            }
        }
        if (pilot) {
            await select('PITX (departure)', from);
            assert.match(await text('routeLabel'), /MJ_OSM_9279638/);
            assert.equal(await text('distanceStatus'), 'Not verified');
            assert.equal(await text('eligibilityStatus'), 'Pending');
            await estimate(mapped ? 11.473 : 9.5, mapped ? '₱28.00' : '₱24.25', mapped);
            await page.check('#passengerRegular');
            await estimate(mapped ? 11.473 : 9.5, mapped ? '₱35.00' : '₱30.25', mapped);
            await page.check('#passengerDiscounted');
            await page.check('#vehicleTraditional');
            assert.match(await text('tripHint'), /No matching traditional trip/);
            await estimate(9.5, '₱20.00');
        }
        await page.fill('#destinationInput', '');
        await unavailable();
        await select(from, from);
        await unavailable();
        assert.match(await text('tripHint'), /different stops/);

        const liveStatus = await text('dataStatus');
        await context.setOffline(true);
        const shell = await page.reload({ waitUntil: 'domcontentloaded' });
        assert.ok(shell.fromServiceWorker(), 'Offline reload must use the service worker');
        await page.waitForSelector('#retryRoutes:enabled');
        assert.deepEqual(await readSnapshot(), initial);
        const stamp = await page.evaluate(time =>
            new Intl.DateTimeFormat('en-PH', { dateStyle: 'medium', timeStyle: 'short' }).format(time), initial.savedAt);
        assert.equal(await text('dataStatus'), liveStatus + ' · Saved ' + stamp + '. May be outdated.');
        assert.equal(await page.locator('#locationInput').inputValue(), '');
        assert.equal(await page.locator('#destinationInput').inputValue(), '');
        assert.equal(await page.locator('[name=__RequestVerificationToken], .leaflet-container').count(), 0);
        await toggle();
        await select(from, to);
        await page.check('#vehicleModern');
        await page.check('#passengerDiscounted');
        await checkQuote();
        if (initial.data.paths?.[route]) {
            assert.equal(await page.locator('#mappedStops li').count(), 14);
            assert.equal(await page.locator('#map svg.route-sketch polyline').count(), 1);
        }
        assert.equal(await page.locator('#manualQuote, #distanceDialog, #openDistance').count(), 0);
        const refreshed = await liveSnapshot(() => context.setOffline(false));
        assert.equal(await page.locator('#manualQuote, #distanceDialog, #openDistance').count(), 0);
        assert.ok(refreshed.savedAt > initial.savedAt, 'Reconnection must replace the saved snapshot');
        if (!preview) await page.waitForSelector('#map .leaflet-interactive');
        await checkQuote();

        // The first connection comes back just long enough to start a request.
        // Keep it pending across a second outage. Recovery must happen before
        // the original 20 s timeout, without a tap or the 30 s fare poll.
        if (!preview) {
            await context.setOffline(true);
            await page.waitForFunction(() => !navigator.onLine);
            const api = new URL('/api/routes', url).href;
            let pending;
            await page.route(api, route => { pending = route; }, { times: 1 });
            await Promise.all([page.waitForRequest(api), context.setOffline(false)]);
            try {
                await context.setOffline(true);
                await page.waitForFunction(() => !navigator.onLine && document.querySelector('#dataStatus')
                    .textContent.includes('May be outdated'));
                await checkQuote();
                await page.waitForSelector('#retryRoutes:disabled', { state: 'attached' });
                const fresh = await liveSnapshot(() => Promise.all([
                    page.waitForRequest(api, { timeout: 10000 }), context.setOffline(false)
                ]));
                assert.ok(fresh.savedAt > refreshed.savedAt);
                await checkQuote();
            } finally {
                if (pending) await pending.abort();
            }
        }
        assert.deepEqual(errors, []);
        console.log('Passed', source, mobile ? 'mobile emulation' : 'desktop', new URL(url).origin,
            liveStatus, 'saved', new Date(initial.savedAt).toISOString(),
            'refreshed', new Date(refreshed.savedAt).toISOString());
    } finally {
        await context.close();
    }
}

async function main() {
    const urls = process.argv.slice(2);
    const preview = urls[0] === '--preview';
    assert.ok(preview ? urls.length === 2 : urls.length === 1 || urls.length === 2,
        'Pass the frontend origin and optionally the BE-04 backend origin, or --preview <backend preview origin>');
    if (preview) {
        const target = new URL(urls[1]);
        assert.ok(target.protocol === 'https:' || (target.protocol === 'http:' && target.hostname === 'localhost'),
            'The preview requires HTTPS or localhost');
    }
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        if (preview) return await check(browser, urls[1], { mobile: true, pilot: true, preview });
        for (const [index, url] of urls.entries()) {
            for (const mobile of [false, true]) await check(browser, url, { mobile, pilot: index === 1 });
        }
    } finally {
        await browser.close();
    }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
