// Details dropdowns and public routes. Run with Playwright and Chrome after starting the app.
const { chromium, devices } = require('playwright-core');
const assert = require('node:assert/strict');
const baseURL = new URL(process.argv[2] ?? 'http://localhost:5020').origin;

async function check(browser, mobile) {
    const ctx = await browser.newContext({ baseURL, reducedMotion: 'reduce',
        ...(mobile ? devices['Pixel 7'] : { viewport: { width: 1366, height: 900 } }) });
    const page = await ctx.newPage();
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    await page.route('https://tile.openstreetmap.org/**', route => route.abort());
    async function open() {
        if (mobile) await page.click('#sheetToggle');
        await page.waitForSelector('#coverageTrip:enabled');
        assert.equal(await page.locator('#coverage, #coverageUse, #exploreTrips, datalist').count(), 0);
        assert.equal(await page.locator('#coverageTrip option:not([value=""])').count(), 65);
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
        assert.deepEqual(exits, ['Aseana Square', await page.inputValue('#coverageTrip') ? 'PITX' : 'PITX (arrival)']);
        await page.keyboard.press('Escape');
        assert.ok(await page.isHidden('#destinationOptions'));
        assert.ok(await page.isVisible('#locationInput'));
    }
    async function change(id) {
        await page.selectOption('#coverageTrip', id);
        await page.waitForSelector('#locationInput:enabled');
        assert.equal(await page.inputValue('#coverageTrip'), id);
        assert.equal(await page.inputValue('#locationInput'), '');
        assert.equal(await page.inputValue('#destinationInput'), '');
        assert.equal(await page.textContent('#fareAmount'), '—');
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
        await change('9279677');
        await checkDampaTrip();
        await ctx.setOffline(true);
        await page.waitForFunction(() => !navigator.onLine);
        const reload = await page.reload({ waitUntil: 'domcontentloaded' });
        assert.ok(reload.fromServiceWorker());
        await open();
        for (const id of ['15094003', '14879891', '21273269', '20671724', '11381594', '9279638']) {
            await change(id);
            await tap('#locationInput');
            assert.ok(await page.locator('#locationOptions [role=option]').count());
            await page.keyboard.press('Escape');
        }
        await pick('location', 'PITX');
        await pick('destination', 'Plaza Lawton');
        assert.equal(await page.textContent('#distText'), '11.473 km');
        assert.ok(await page.isVisible('.route-sketch'));
        await ctx.setOffline(false);
        await page.waitForSelector('#routeNotice[hidden]', {state: 'attached'});
        assert.equal(await page.inputValue('#coverageTrip'), '9279638');
        assert.equal(await page.textContent('#distText'), '11.473 km');
        await change('');
        assert.deepEqual(errors, []);
        console.log(mobile ? 'Pixel 7 emulation passed' : 'Desktop passed');
    } finally { await ctx.close(); }
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        await check(browser, false);
        await check(browser, true);
    } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
