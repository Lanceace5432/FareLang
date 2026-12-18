// QA for the unpriced Lawton–PITX pilot and automatic estimates. Public data only.
const { chromium, devices } = require('playwright');
const assert = require('node:assert/strict');
const origin = process.argv.slice(2).find(arg => arg !== '--routes-only');
const root = new URL(origin || 'https://localhost:7044');
assert.ok(root.hostname === 'localhost' && ['http:', 'https:'].includes(root.protocol));
const expected = process.argv.includes('--routes-only') ? [] :
    [['Traditional', '20.00', '16.00'], ['EJeep', '24.25', '19.25']];

async function assess(browser, mobile) {
    const ctx = await browser.newContext({ baseURL: root.origin,
        ...(mobile ? devices['Pixel 7'] : { viewport: { width: 1366, height: 900 } }),
        reducedMotion: 'reduce', permissions: [] });
    const page = await ctx.newPage();
    page.setDefaultTimeout(60000);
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
            await open('/FareQuote');
            console.log('Report link before quote', await page.locator('a[href*="ltfrb.gov.ph/complaints"]').count());
            const candidate = await page.locator('link[href*="fare-quote.css"]').count() > 0;
            if (candidate) await reportLink();
            const form = page.locator('form[action*="/FareQuote/Calculate"]');
            assert.equal(new URL(await form.getAttribute('action'), root).origin, root.origin);
            await page.selectOption('#Type', type === 'EJeep' ? '1' : '0');
            await page.selectOption('#PassengerType', '1');
            await page.fill('#DistanceKm', '7');
            const [response] = await Promise.all([
                page.waitForResponse(root.origin + '/FareQuote/Calculate'),
                form.locator('button[type=submit]').click()
            ]);
            assert.equal(response.status(), 200);
            const values = await page.locator('table[aria-label="Fare breakdown"] td').allTextContents();
            assert.equal(values[0]?.trim(), '₱' + regular);
            assert.equal(values[2]?.trim(), '₱' + student);
            if (candidate) {
                assert.equal(await page.locator('.quote-result a').getAttribute('href'), '/FareMatrix/' + type);
                assert.ok(await page.getByText(/Estimated · You entered/).isVisible());
                assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1));
            }
            await reportLink();
            console.log(type, '7 km quote matched');
        }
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
        assert.equal(payload.stops.length, 25);
        assert.equal(payload.journeys.length, 157);
        // Older deployments omit mapEstimate. A partial pilot must fail this check.
        const mapped = payload.journeys.some(j => Object.hasOwn(j, 'mapEstimate'));
        for (const j of payload.journeys) {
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
        };
        const estimate = async (distance, amount, alongRoute = false) => {
            assert.equal(await text('fareLabel'), 'ESTIMATED FARE');
            assert.equal(await text('fareAmount'), amount);
            assert.equal(await text('distLabel'), alongRoute ? 'Mapped route' : 'Straight line');
            assert.equal(await text('distText'), distance);
            assert.match(await text('tripHint'), alongRoute ? /Mapped route/ : /Straight-line/);
        };
        const outbound = () => mapped ? estimate('11.997 km', '₱36.25', true) : estimate('9.6 km', '₱30.50');
        const college = 'Manila Tytana College';
        const seaside = 'Seaside Boulevard';
        if (mobile) await page.click('#sheetToggle');
        await select(college, seaside);
        await estimate('0.4 km', '₱14.00');
        assert.match(await text('tripHint'), /No matching traditional trip/);
        assert.ok(await page.locator('#tripChecks').isHidden());
        await page.check('#passengerDiscounted');
        await estimate('0.4 km', '₱11.25');
        assert.equal(await text('fareBreakdown'), 'Regular ₱14.00 · Discount ₱2.75');
        await page.check('#vehicleModern');
        await estimate('0.4 km', '₱13.50');
        assert.match(await text('tripHint'), /No matching modern trip/);
        await page.check('#passengerRegular');
        await estimate('0.4 km', '₱17.00');
        assert.equal(await text('fareBreakdown'), '');
        await select(seaside, college);
        await estimate(mapped ? '0.407 km' : '0.4 km', '₱17.00', mapped);
        assert.match(await text('routeLabel'), /9279677/);
        assert.ok(await page.locator('#tripChecks').isVisible());
        assert.equal(await text('distanceStatus'), 'Not verified');
        assert.equal(await text('eligibilityStatus'), 'Pending');
        await page.fill('#destinationInput', '');
        assert.equal(await text('fareAmount'), '—');
        assert.equal(await text('distText'), '—');
        await select(college, college);
        assert.equal(await text('fareAmount'), '—');
        assert.equal(await text('distText'), '—');
        console.log('Short trip estimates, vehicle and passenger changes, invalid selections passed');

        // Distinct PITX platforms are 9.607 and 9.519 km from Lawton in a straight line.
        const lawton = 'Plaza Lawton';
        await select(lawton, 'PITX (arrival)');
        assert.match(await text('routeLabel'), /9279677/);
        await outbound();
        await select('PITX (arrival)', lawton);
        assert.doesNotMatch(await text('routeLabel'), /9279/);
        assert.match(await text('tripHint'), /No matching modern trip/);
        await estimate('9.6 km', '₱30.50');
        await select('PITX (departure)', lawton);
        assert.match(await text('routeLabel'), /9279638/);
        await estimate(mapped ? '11.473 km' : '9.5 km', mapped ? '₱35.00' : '₱30.25', mapped);
        const candidate = payload.journeys[0].fareEligible === false;
        if (candidate) {
            assert.equal(await text('eligibilityStatus'), 'Pending');
            assert.ok(await page.locator('.manual-quote').isVisible());
        }
        console.log('Both directions matched, reverse arrival rejected, 157 journeys without approved fares,',
            mapped ? 'mapped estimates' : 'legacy straight-line estimates');
        const stamp = () => page.evaluate(() => JSON.parse(localStorage.getItem('farelang.routes.v1.database')).savedAt);
        const before = await stamp();
        await ctx.setOffline(true);
        const offline = await page.reload({ waitUntil: 'domcontentloaded' });
        assert.ok(offline.fromServiceWorker());
        await page.waitForSelector('#retryRoutes:enabled');
        assert.match(await text('dataStatus'), /May be outdated/);
        if (candidate) {
            assert.equal(await page.locator('#manualQuote').count(), 1, 'Missing link in offline shell');
            assert.ok(await page.locator('#manualQuote').isHidden(), 'Manual estimate requires a connection');
        }
        assert.equal(await stamp(), before);
        assert.equal(await page.locator('#locationInput').inputValue(), '');
        if (mobile) await page.click('#sheetToggle');
        await select(college, seaside);
        await estimate('0.4 km', '₱14.00');
        await page.check('#vehicleModern');
        await select(lawton, 'PITX (arrival)');
        assert.match(await text('routeLabel'), /9279677/);
        await outbound();
        const [refresh] = await Promise.all([page.waitForResponse(root.origin + '/api/routes'), ctx.setOffline(false)]);
        assert.equal(refresh.status(), 200);
        await page.waitForSelector('#retryRoutes[hidden]', { state: 'attached' });
        assert.ok(await stamp() > before);
        assert.doesNotMatch(await text('dataStatus'), /May be outdated/);
        assert.match(await text('routeLabel'), /9279677/);
        await outbound();
        console.log('Offline reload, stale warning, reconnection and selected route passed');
        if (candidate) {
            const manual = page.getByRole('link', { name: 'Estimate by distance' });
            assert.ok(await manual.isVisible(), 'Manual estimate link missing on reconnection');
            await manual.click();
            await page.waitForURL(root.origin + '/FareQuote');
            assert.equal(await page.locator('#DistanceKm').inputValue(), '');
            await reportLink();
            console.log('Manual estimate link opened without route data');
        }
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
