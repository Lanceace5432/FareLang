// Details dropdowns and public routes. Run with Playwright and Chrome after starting the app.
const { chromium, devices } = require('playwright-core');
const assert = require('node:assert/strict');
const baseURL = new URL(process.argv[2] ?? 'http://localhost:5020').origin;

async function checkStreets(page) {
    // Failed tile decodes can leave a loaded canvas filled with one background color.
    await page.waitForFunction(() => {
        for (const tile of document.querySelectorAll('.local-streets canvas.leaflet-tile-loaded')) {
            const { data } = tile.getContext('2d').getImageData(0, 0, tile.width, tile.height);
            const pixels = new Uint32Array(data.buffer);
            if (pixels.some(pixel => pixel !== pixels[0])) return true;
        }
        return false;
    });
}

async function coldStart(browser) {
    // A laptop can reach localhost while Wi-Fi is off, with no previous cache.
    const ctx = await browser.newContext({ baseURL, serviceWorkers: 'block' });
    try {
        const page = await ctx.newPage();
        await page.addInitScript(() => Object.defineProperty(navigator, 'onLine', { get: () => false }));
        const external = [];
        await page.route('**/*', route => {
            if (new URL(route.request().url()).origin === baseURL) return route.continue();
            external.push(route.request().url());
            return route.abort();
        });
        const header = page.waitForResponse(r => r.url().endsWith('.pmtiles') && r.status() === 206);
        await page.goto('/');
        await page.getByRole('link', { name: 'Calculate my fare', exact: true }).click();
        const response = await header;
        const [, start, end] = /^bytes (\d+)-(\d+)\//.exec(response.headers()['content-range']);
        assert.equal((await response.body()).length, Number(end) - Number(start) + 1);
        await page.waitForSelector('#locationInput:enabled');
        await page.fill('#locationInput', 'PITX (departure)');
        await page.fill('#destinationInput', 'Plaza Lawton');
        assert.equal(await page.textContent('#distText'), '11.473 km');
        await checkStreets(page);
        assert.deepEqual(external, []);
    } finally { await ctx.close(); }
}

async function check(browser, mobile) {
    const ctx = await browser.newContext({ baseURL, reducedMotion: 'reduce',
        ...(mobile ? devices['Pixel 7'] : { viewport: { width: 1366, height: 900 } }) });
    const page = await ctx.newPage();
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    await page.route('https://tile.openstreetmap.org/**', route => route.abort());
    async function open() {
        if (mobile) await page.click('#sheetToggle');
        await page.waitForSelector('#locationInput:enabled');
        assert.equal(await page.locator('#coverage, #coverageUse, #exploreTrips, #coverageTrip, .details-heading select, datalist').count(), 0);
    }
    const tap = selector => mobile ? page.tap(selector) : page.click(selector);
    async function pick(kind, name) {
        const input = '#' + kind + 'Input', list = '#' + kind + 'Options';
        await tap(input);
        const field = await page.locator(input).boundingBox();
        const menu = await page.locator(list).boundingBox();
        assert.ok(menu && Math.abs(field.x - menu.x) < 1 && Math.abs(menu.width - field.width) < 1);
        assert.ok(menu.y >= 0 && menu.y + menu.height <= page.viewportSize().height);
        const option = page.locator(list).getByRole('option', {name, exact: true});
        if (mobile) await option.tap();
        else await option.click();
        assert.equal(await page.inputValue(input), name);
        assert.equal(await page.getAttribute(input, 'aria-expanded'), 'false');
    }
    async function checkDampaTrip() {
        await pick('location', 'Dampa sa Pasay');
        await pick('destination', 'Ayala Malls Manila Bay');
        assert.equal(await page.textContent('#distText'), '2.455 km');
        for (const [key, price] of [['vehicleTraditional', '₱14.00'], ['passengerDiscounted', '₱11.25'],
            ['vehicleModern', '₱13.50'], ['passengerRegular', '₱17.00']]) {
            await page.check('#' + key);
            assert.equal(await page.textContent('#fareAmount'), price);
        }
        await pick('location', 'Ayala Malls Manila Bay');
        assert.equal(await page.textContent('#fareAmount'), '—');
        assert.equal(await page.inputValue('#destinationInput'), '');
        await tap('#destinationInput');
        const exits = await page.locator('#destinationOptions [role=option]').allTextContents();
        assert.deepEqual(exits, ['Aseana Square', 'PITX (arrival)']);
        await page.keyboard.press('Escape');
        assert.ok(await page.isHidden('#destinationOptions'));
        assert.ok(await page.isVisible('#locationInput'));
    }
    try {
        await page.goto('/Calculator', { waitUntil: 'domcontentloaded' });
        await page.waitForFunction(() => !!navigator.serviceWorker.controller);
        await open();
        await checkDampaTrip();
        if (!mobile) {
            await page.focus('#locationInput');
            for (const stop of ['Dampa sa Pasay', 'Ayala Malls Manila Bay']) {
                await page.locator('#map path[aria-label="' + stop + '"]').dispatchEvent('click');
            }
            assert.equal(await page.textContent('#distText'), '2.455 km');
            assert.equal(await page.textContent('#fareAmount'), '₱17.00');
        }

        await ctx.setOffline(true);
        await page.waitForFunction(() => !navigator.onLine);
        const reload = await page.reload({ waitUntil: 'domcontentloaded' });
        assert.ok(reload.fromServiceWorker());
        await open();
        for (const id of ['15094003', '14879891', '21273269', '20671724', '11381594', '15094000']) {
            await tap('#locationInput');
            await tap('#locationOptions [data-stop-id="' + id + ':0"]');
            assert.equal(await page.textContent('#fareAmount'), '—');
            assert.equal(await page.inputValue('#destinationInput'), '');
        }
        await pick('location', 'PITX (departure)');
        await pick('destination', 'Plaza Lawton');
        assert.equal(await page.textContent('#distText'), '11.473 km');
        await page.waitForSelector('#map .mapped-leg', { state: 'attached' });
        await checkStreets(page);
        await ctx.setOffline(false);
        await page.waitForSelector('#routeNotice[hidden]', {state: 'attached'});
        assert.equal(await page.inputValue('#locationInput'), 'PITX (departure)');
        assert.equal(await page.textContent('#distText'), '11.473 km');
        await checkDampaTrip();
        assert.deepEqual(errors, []);
        console.log(mobile ? 'Pixel 7 emulation passed' : 'Desktop passed');
    } finally { await ctx.close(); }
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        await coldStart(browser);
        await check(browser, false);
        await check(browser, true);
    } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
