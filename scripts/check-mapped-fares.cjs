// Read-only v1 check against the published database and the six reviewed map files.
const { chromium, devices } = require('playwright-core');
const assert = require('node:assert/strict');
const baseURL = new URL(process.argv[2] || 'http://localhost:5020').origin;
const trips = Array.from({ length: 6 }, (_, i) =>
    require('../FareLang/FareLang/wwwroot/coverage/osm-20261206-' + (i + 1) + '.json').trips).flat();

async function chooseTrip(page, id) {
    await page.selectOption('#coverageTrip', String(id));
    await page.waitForSelector('#locationInput:enabled');
    assert.equal(await page.inputValue('#coverageTrip'), String(id));
    assert.equal(await page.textContent('#fareAmount'), '—');
}

// Compare every offered interval with the v1 Modern rule. Exercise one
// entire selection in the rendered Details panel for each direction below.
async function checkPairs({ trips, data }) {
    const { stopChoices, tripFare, visitStops } = await import('/js/coverage.js');
    let priced = 0, held = 0;
    for (const trip of trips) {
        const stops = visitStops(trip);
        const get = stopChoices(stops, data.journeys, trip);
        for (const a of get('origin')) {
            for (const b of get('destination', a)) {
                const { quote } = tripFare(data, trip, a.index, b.index);
                const pair = trip.id + ' stops ' + a.index + ' → ' + b.index;
                if (a.index >= b.index || a.role.endsWith('_exit_only') || b.role.endsWith('_entry_only') ||
                    (a.lat === b.lat && a.lng === b.lng)) throw Error(pair + ' invalid direction');
                if (!trip.line) {
                    if (quote) throw Error(pair + ' unexpectedly priced');
                    held++;
                    continue;
                }
                const metres = b.metres - a.metres;
                const cost = 1700 * 1000 + Math.max(0, metres - 4000) * 240;
                const fare = pct => Math.floor((cost * pct + 1250000) / 2500000) / 4;
                if (quote?.mappedKm !== metres / 1000 || quote.regularFare !== fare(100) ||
                    quote.discountedFare !== fare(80)) throw Error(pair + ' wrong estimate');
                priced++;
            }
        }
    }
    return { priced, held };
}

async function checkCalculator(page, km, amount) {
    assert.ok(await page.isChecked('#vehicleModern'));
    const stops = [await page.inputValue('#locationInput'), await page.inputValue('#destinationInput')];
    assert.equal(await page.textContent('#routeText'), stops.join(' → '));
    assert.equal(await page.textContent('#fareLabel'), 'ESTIMATED FARE');
    assert.equal(await page.textContent('#fareAmount'), amount);
    assert.equal(await page.textContent('#distLabel'), 'Distance');
    assert.equal(await page.textContent('#distText'), km + ' km');
    assert.ok(await page.inputValue('#locationInput'));
    assert.ok(await page.inputValue('#destinationInput'));
}

async function desktop(page) {
    const ids = await page.locator('#coverageTrip option:not([value=""])').evaluateAll(opts => opts.map(o => Number(o.value)));
    assert.deepEqual(ids.sort(), trips.map(t => t.id).sort());
    const data = await (await page.request.get('/api/routes')).json();
    const totals = await page.evaluate(checkPairs, { trips, data });
    assert.deepEqual(totals, { priced: 21424, held: 5459 });
    await page.check('#vehicleModern');
    for (const { id, visits, line } of trips) {
        await chooseTrip(page, id);
        await page.click('#locationInput');
        await page.locator('#locationOptions [role=option]').first().click();
        await page.click('#destinationInput');
        const options = page.locator('#destinationOptions [role=option]');
        const exits = visits.filter((v, i) => i && !v.role.endsWith('_entry_only') &&
            (v.lat !== visits[0].lat || v.lng !== visits[0].lng));
        assert.equal(await options.count(), exits.length);
        await options.last().click();
        if (!line) {
            assert.equal(await page.textContent('#fareAmount'), '—');
            assert.equal(await page.textContent('#distText'), '—');
            assert.ok(await page.isVisible('#tripHint.no-fare'));
            continue;
        }
        const metres = exits.at(-1).metres - visits[0].metres;
        const cost = 1700 * 1000 + Math.max(0, metres - 4000) * 240;
        await checkCalculator(page, metres / 1000, '₱' + (Math.round(cost / 25000) / 4).toFixed(2));
        assert.match(await page.textContent('#tripHint'), /estimate/i);
        assert.ok(await page.locator('#map .mapped-leg').count());
    }
    console.log('65 directions in Details, 42,848 fare amounts and 5,459 unpriced pairs passed');
}

async function mobile(page) {
    async function openBaclaran() {
        await page.click('#sheetToggle');
        await chooseTrip(page, 15094000);
        await page.focus('#locationInput');
        await page.keyboard.press('ArrowDown');
        await page.keyboard.press('Enter');
        await page.keyboard.press('Tab');
        assert.ok(await page.locator('#destinationInput:focus').count());
        await page.keyboard.type('Sucat Ex');
        await page.keyboard.press('Enter');
        assert.equal(await page.textContent('#routeText'), 'Baclaran → Sucat Exit');
        await checkCalculator(page, 13.316, '₱39.25');
        await page.check('#passengerDiscounted');
        await checkCalculator(page, 13.316, '₱31.50');
    }
    await openBaclaran();
    await page.fill('#destinationInput', 'Baclaran');
    assert.equal(await page.textContent('#fareAmount'), '—');
    await page.fill('#destinationInput', 'Sucat Exit');
    await page.check('#vehicleTraditional');
    assert.equal(await page.textContent('#fareAmount'), '—');
    await page.check('#vehicleModern');
    await checkCalculator(page, 13.316, '₱31.50');
    await page.context().setOffline(true);
    await page.waitForFunction(() => !navigator.onLine);
    const reload = await page.reload({ waitUntil: 'domcontentloaded' });
    assert.ok(reload.fromServiceWorker());
    await page.waitForSelector('#retryRoutes:enabled', { state: 'attached' });
    assert.equal(await page.inputValue('#locationInput'), '');
    await openBaclaran();
    await page.context().setOffline(false);
    await page.waitForSelector('#retryRoutes[hidden]', { state: 'attached' });
    await checkCalculator(page, 13.316, '₱31.50');
    await chooseTrip(page, '');
    assert.equal(await page.inputValue('#destinationInput'), '');
    console.log('Phone keyboard, discount, offline reload, reconnect and reset passed');
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        for (const check of [desktop, mobile]) {
            const ctx = await browser.newContext({ baseURL, reducedMotion: 'reduce',
                ...(check === mobile ? devices['Pixel 7'] : { viewport: { width: 1366, height: 900 } }) });
            const page = await ctx.newPage();
            const errors = [];
            page.on('pageerror', e => errors.push(e.message));
            // Avoid downloading map tiles across the network for automated selections.
            await page.route('https://tile.openstreetmap.org/**', route => route.abort());
            await page.goto('/Calculator', { waitUntil: 'domcontentloaded' });
            await page.waitForFunction(() => navigator.serviceWorker.controller && !document.querySelector('#locationInput').disabled);
            assert.ok(await page.isHidden('#routeNotice'));
            await check(page);
            assert.deepEqual(errors, []);
            await ctx.close();
        }
    } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
