// Read-only v1 check against the published database and the six reviewed map files.
const { chromium, devices } = require('playwright-core');
const assert = require('node:assert/strict');
const baseURL = new URL(process.argv[2] || 'http://localhost:5020').origin;
const trips = Array.from({ length: 6 }, (_, i) =>
    require('../FareLang/FareLang/wwwroot/coverage/osm-20261206-' + (i + 1) + '.json').trips).flat();

async function chooseTrip(page, id) {
    await page.selectOption('#coverageTrip', String(id));
    await page.waitForSelector('#coverageDetails:visible, #coverageRetry:visible');
    assert.ok(await page.isVisible('#coverageDetails'), 'Could not load trip ' + id);
}

// Run inside the real dialog. Changing the stops should never require another request.
function checkPairs({ id, visits, priced }) {
    const get = part => document.getElementById('coverage' + part);
    const board = get('Board'), exit = get('Exit'), use = get('Use');
    function change(select, i) {
        select.value = String(i);
        select.dispatchEvent(new Event('change', { bubbles: true }));
    }
    function checkOptions(select, expected) {
        const actual = Array.from(select.options, o => o.value);
        if (actual.join() !== expected.join()) throw Error(id + ' unexpected choices in ' + select.id);
    }

    const ends = visits.map(() => []);
    for (const [i, a] of visits.entries()) {
        if (a.role.endsWith('_exit_only')) continue;
        for (let j = i + 1; j < visits.length; j++) {
            const b = visits[j];
            if (!b.role.endsWith('_entry_only') && (a.lat !== b.lat || a.lng !== b.lng)) ends[i].push(j);
        }
    }
    const origins = ends.flatMap((choices, i) => choices.length ? [i] : []);
    checkOptions(board, origins);
    let count = 0;
    for (const i of origins) {
        change(board, i);
        checkOptions(exit, ends[i]);
        for (const j of ends[i]) {
            change(exit, j);
            const distance = get('Distance').textContent;
            const amounts = [get('Regular').textContent, get('Discounted').textContent];
            const selectable = !use.disabled && !use.closest('[hidden]');
            const pair = id + ' stops ' + i + ' → ' + j;
            if (priced) {
                const metres = visits[j].metres - visits[i].metres;
                // Integer v1 Modern rule, discount before rounding to the nearest 25 centavos.
                const cost = 1700 * 1000 + Math.max(0, metres - 4000) * 240;
                const fare = pct => '₱' + (Math.floor((cost * pct + 1250000) / 2500000) / 4).toFixed(2);
                if (!selectable || !distance.startsWith('Estimated · ' + metres / 1000 + ' km') ||
                    amounts[0] !== fare(100) || amounts[1] !== fare(80))
                    throw Error(pair + ' expected ' + [fare(100), fare(80)] + ', got ' + [distance, ...amounts]);
            } else if (selectable || !distance.startsWith('Not verified') || amounts.some(v => /[₱0-9]/.test(v))) {
                throw Error(pair + ' unexpected quote ' + [distance, ...amounts]);
            }
            count++;
        }
    }
    // Restore the longest forward interval from the first boarding stop for the handoff.
    change(board, origins[0]);
    const last = ends[origins[0]].at(-1);
    change(exit, last);
    return { count, regular: get('Regular').textContent,
        km: (visits[last].metres - visits[origins[0]].metres) / 1000 };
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
    await page.click('#exploreTrips');
    const ids = await page.locator('#coverageTrip option').evaluateAll(opts => opts.map(o => Number(o.value)));
    assert.deepEqual(ids.sort(), trips.map(t => t.id).sort());
    let pricedTrips = 0, pricedPairs = 0, unpricedPairs = 0;
    for (const { id, visits, line } of trips) {
        await chooseTrip(page, id);
        const { count, regular, km } = await page.evaluate(checkPairs, { id, visits, priced: !!line });
        if (!line) {
            unpricedPairs += count;
            continue;
        }
        pricedTrips++;
        pricedPairs += count;
        await page.click('#coverageUse');
        await checkCalculator(page, km, regular);
        assert.match(await page.textContent('#tripHint'), /estimate/i);
        assert.ok(await page.locator('#fareAmount:focus').count());
        await page.click('#exploreTrips');
    }
    assert.deepEqual([ids.length, pricedTrips, pricedPairs, unpricedPairs], [65, 46, 21424, 5459]);
    console.log('Desktop passed · 46 calculator handoffs, 42,848 fare amounts and 5,459 unpriced pairs');
}

async function mobile(page) {
    async function openBaclaran() {
        await page.click('#sheetToggle');
        await page.focus('#exploreTrips');
        await page.keyboard.press('Enter');
        await chooseTrip(page, 15094000);
        assert.ok(await page.locator('#coverage').evaluate(el => el.scrollWidth <= el.clientWidth));
        await page.focus('#coverageBoard');
        await page.keyboard.press('Tab');
        assert.ok(await page.locator('#coverageExit:focus').count());
        await page.keyboard.press('Tab');
        assert.ok(await page.locator('#coverageUse:focus').count());
        await page.keyboard.press('Enter');
        assert.ok(await page.locator('#fareAmount:focus').count());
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
    await page.click('#exploreTrips');
    await chooseTrip(page, 21273269);
    assert.match(await page.textContent('#coverageDistance'), /Not verified/);
    assert.ok(await page.isHidden('#coverageUse') || await page.isDisabled('#coverageUse'));
    await page.click('#coverageClose');
    await checkCalculator(page, 13.316, '₱31.50');
    await page.context().setOffline(true);
    const reload = await page.reload({ waitUntil: 'domcontentloaded' });
    assert.ok(reload.fromServiceWorker());
    await page.waitForSelector('#retryRoutes:enabled', { state: 'attached' });
    assert.equal(await page.inputValue('#locationInput'), '');
    await openBaclaran();
    await page.context().setOffline(false);
    await page.waitForSelector('#retryRoutes[hidden]', { state: 'attached' });
    await checkCalculator(page, 13.316, '₱31.50');
    await page.click('#clearMappedTrip');
    assert.equal(await page.textContent('#fareAmount'), '—');
    console.log('Pixel 7 emulation passed · discount, unpriced trip, offline reload, reconnect and reset');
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
            // Avoid downloading map tiles across the network for 46 automatic selections.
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
