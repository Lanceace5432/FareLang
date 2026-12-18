// Read-only LocalDB rider regression for #104. See docs/rev114/README.md.
const assert = require('node:assert/strict');
const { chromium } = require('playwright-core');

async function check(browser) {
    const address = new URL(process.argv[2] || 'http://localhost:5020');
    assert.ok(['localhost', '127.0.0.1'].includes(address.hostname));
    const page = await browser.newPage({
        baseURL: address.origin, reducedMotion: 'reduce', serviceWorkers: 'block',
        viewport: { width: 1440, height: 900 }
    });
    page.setDefaultTimeout(20000);
    await page.route('https://tile.openstreetmap.org/**', r => r.abort());
    const text = selector => page.locator(selector).innerText();
    const data = await (await page.request.get('/api/routes')).json();
    assert.equal(data.source, 'database');
    const version = 'Matrix version ' + data.version;
    const rows = {};
    for (const [vehicle, path] of Object.entries({ Traditional: 'Traditional', Modern: 'EJeep' })) {
        const guide = '/FareMatrix/' + path;
        await page.goto(guide);
        assert.equal(await text('.matrix-table-card small'), version);
        assert.equal(await page.locator('time').getAttribute('datetime'), data.effectiveDate);
        for (const km of [4, 7, 50]) {
            const row = page.getByRole('row').filter({ has: page.getByRole('rowheader', { name: String(km), exact: true }) });
            rows[km] = await row.locator('td').allInnerTexts();
            assert.equal(rows[km].length, 2);
            console.log(vehicle, version, data.effectiveDate, km, ...rows[km]);
        }
        await page.goto('/Calculator', { waitUntil: 'domcontentloaded' });
        await page.click('#openDistance');
        await page.selectOption('#distanceVehicle', { label: vehicle });
        assert.equal(await page.locator('#distanceGuide').getAttribute('href'), guide);
        for (const passenger of ['Regular', 'Student', 'Senior Citizen', 'PWD']) {
            await page.selectOption('#distancePassenger', { label: passenger });
            for (const km of [4, 7, 50]) {
                await page.fill('#distanceKm', String(km));
                // A repeat visit can show a saved quote while the live request is pending.
                await page.locator('#distanceVersion').filter({hasText: /^Published matrix v/}).waitFor();
                assert.equal(await text('#distanceVersion'), 'Published matrix v' + data.version + ' · Effective ' + data.effectiveDate);
                assert.match(await text('#distanceResult'), /Estimated fare/i);
                const [regular, discounted] = rows[km];
                const final = passenger === 'Regular' ? regular : discounted;
                const discount = Number(regular.slice(1)) - Number(final.slice(1));
                assert.equal(await text('#distanceTotal'), final);
                assert.equal(await text('#distanceBreakdown'), 'Regular ' + regular + ' · Discount ₱' + discount.toFixed(2));
            }
        }
    }
    if (process.env.RIDER_SCREENSHOTS)
        await page.screenshot({ path: 'docs/rev114/104-distance-1440.png' });
    for (const km of [1, 4.5]) {
        await page.fill('#distanceKm', String(km));
        assert.equal(await text('#distanceTotal'), '₱' + data.estimateFares.Modern.discounted[km * 10 - 1].toFixed(2));
    }
    for (const km of [0.99, 50.01, 4.55]) {
        await page.fill('#distanceKm', String(km));
        assert.match(await text('#distanceError'), /1 to 50 km/);
        assert.ok(await page.isHidden('#distanceResult'));
    }
    await page.click('#closeDistance');
    const report = page.locator('a[href*=\"ltfrb.gov.ph/complaints\"]');
    assert.equal(await report.getAttribute('href'), 'https://ltfrb.gov.ph/complaints/');
    assert.match(await report.getAttribute('rel'), /noreferrer/);
    const lawton = 'Plaza Lawton', arrival = 'PITX (arrival)', departure = 'PITX (departure)';
    const select = async (from, to) => {
        await page.fill('#locationInput', from);
        await page.fill('#destinationInput', to);
    };
    const choose = id => page.check('#' + id);
    await select(lawton, arrival);
    assert.equal(await text('#fareLabel'), 'ESTIMATED FARE');
    const index = Math.round(parseFloat(await text('#distText')) * 10) - 1;
    const traditional = data.estimateFares.Traditional;
    assert.equal(await text('#fareAmount'), '₱' + traditional.regular[index].toFixed(2));
    await choose('passengerDiscounted');
    assert.equal(await text('#fareAmount'), '₱' + traditional.discounted[index].toFixed(2));
    await select(arrival, lawton);
    assert.match(await text('#locationInputError'), /Choose a stop/);
    assert.equal(await text('#fareAmount'), '—');
    await choose('vehicleModern');
    for (const [from, to, route] of [[lawton, arrival, 'MJ_OSM_9279677'], [departure, lawton, 'MJ_OSM_9279638']]) {
        await select(from, to);
        assert.equal(await text('#routeText'), from + ' → ' + to);
        assert.equal(await text('#fareLabel'), 'ESTIMATED FARE');
        assert.equal(await text('#distLabel'), 'Distance');
        const km = parseFloat(await text('#distText'));
        assert.ok(data.journeys.some(j => j.routeId === route && j.mapEstimate?.distanceKm === km));
        const { baseCents, extraCents } = data.modernMapRates;
        const cost = baseCents * 1000 + Math.max(0, Math.round(km * 1000) - 4000) * extraCents;
        const fare = percent => '₱' + (Math.round(cost * percent / 2500000) / 4).toFixed(2);
        await choose('passengerRegular');
        assert.equal(await text('#fareAmount'), fare(100));
        await choose('passengerDiscounted');
        assert.equal(await text('#fareAmount'), fare(80));
        console.log(from, to, km, fare(100), fare(80));
    }
    await page.setViewportSize({ width: 390, height: 844 });
    if (await page.locator('#sheetToggle').getAttribute('aria-expanded') === 'false') await page.click('#sheetToggle');
    await page.click('#sheetToggle');
    await page.click('[data-details=sheetToggle]');
    assert.equal(await page.getAttribute('#sheetToggle', 'aria-expanded'), 'true');
    assert.ok(await page.isHidden('#locateBtn'));
    for (const field of ['locationInput', 'destinationInput']) {
        await page.click('#sheetToggle');
        await page.click('[data-details=' + field + ']');
        await page.waitForSelector('#' + field + ':focus');
        assert.ok(await page.isHidden('#locateBtn'));
    }
    await page.locator('#fareLabel').scrollIntoViewIfNeeded();
    if (process.env.RIDER_SCREENSHOTS)
        await page.screenshot({ path: 'docs/rev114/trip-390.png' });
    await page.click('#openDistance');
    await page.fill('#distanceKm', '7');
    assert.equal(await text('#distanceTotal'), rows[7][1]);
    await page.context().setOffline(true);
    await page.waitForFunction(() => document.querySelector('#distanceVersion').textContent.startsWith('Saved'));
    await page.fill('#distanceKm', '4');
    assert.equal(await text('#distanceTotal'), rows[4][1]);
    await page.context().setOffline(false);
    await page.keyboard.press('Escape');
    await select(arrival, lawton);
    assert.match(await text('#locationInputError'), /Choose a stop/);
    assert.equal(await text('#fareAmount'), '—');
    await select(lawton, lawton);
    await page.locator('#destinationInput').blur();
    assert.match(await text('#destinationInputError'), /later stop/);
    assert.equal(await text('#fareAmount'), '—');
    assert.equal(await text('#regularAmount'), '-');
    assert.equal(await text('#discountAmount'), '-');

    // No verified trips in the pilot. Simulate only the response in this page.
    const trip = data.journeys.find(j => j.originId === 'S_91CCE5D094CE' && j.destinationId === 'S_1ED20FFCC505');
    Object.assign(trip, { confidence: 'Verified', distanceKm: 7, fareEligible: true,
        isMatrixFare: true, mapEstimate: null, regularFare: Number(rows[7][0].slice(1)),
        discountedFare: Number(rows[7][1].slice(1)) });
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.route('**/api/routes', route => route.fulfill({ json: data }));
    await page.goto('/Calculator', { waitUntil: 'domcontentloaded' });
    await page.waitForFunction(() => !document.querySelector('#locationInput').disabled &&
        !document.querySelector('#dataStatus').textContent);
    await choose('vehicleModern');
    await select(lawton, arrival);
    assert.equal(await text('#fareLabel'), 'MATRIX FARE');
    assert.equal(await text('#fareAmount'), rows[7][0]);
    assert.equal(await text('#tripHint'), 'Matrix fare.');
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome' });
    try { await check(browser); }
    finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
