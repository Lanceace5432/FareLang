// Public map previews only. Run with Playwright and Chrome after starting the app.
const { chromium, devices } = require('playwright');
const assert = require('node:assert/strict');
const baseURL = new URL(process.argv[2] ?? 'http://localhost:5020').origin;

async function check(browser, mobile) {
    const ctx = await browser.newContext({ baseURL, reducedMotion: 'reduce',
        ...(mobile ? devices['Pixel 7'] : { viewport: { width: 1366, height: 900 } }) });
    const page = await ctx.newPage();
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    async function open() {
        if (mobile) await page.locator('#sheetToggle').click();
        await page.locator('#exploreTrips').click();
        await page.waitForSelector('#coverageDetails');
        assert.equal(await page.locator('#coverageTrip option').count(), 65);
        assert.match(await page.textContent('#coverageDistance'), /Estimated · 11.997 km/);
        assert.ok(await page.locator('#coverage').evaluate(el => el.scrollWidth <= el.clientWidth));
    }

    try {
        await page.goto('/Calculator', { waitUntil: 'domcontentloaded' });
        await page.waitForFunction(() => !!navigator.serviceWorker.controller);
        await open();
        await page.locator('#coverageBoard').selectOption('1');
        assert.equal(await page.locator('#coverageExit option').count(), 12);
        await page.locator('#coverageExit').selectOption('2');
        assert.equal(await page.locator('#coverageStops li').count(), 2);
        await ctx.setOffline(true);
        const reload = await page.reload({ waitUntil: 'domcontentloaded' });
        assert.ok(reload.fromServiceWorker());
        await open();
        const ids = ['15094003', '14879891', '21273269', '20671724', '11381594', '9279638'];
        for (const id of ids) {
            await page.locator('#coverageTrip').selectOption(id);
            await page.waitForSelector('#coverageDetails');
            assert.match(await page.textContent('#coverageDate'), /Offline/);
            if (id === '21273269') {
                assert.match(await page.textContent('#coverageDistance'), /Not verified/);
                assert.ok(await page.locator('#coveragePath').isHidden());
            }
        }
        assert.match(await page.textContent('#coverageDistance'), /Estimated · 11.473 km/);
        await ctx.setOffline(false);
        await page.waitForFunction(() => !document.querySelector('#coverageDate').textContent.includes('Offline'));
        assert.equal(await page.inputValue('#coverageTrip'), '9279638');
        await page.locator('#coverage button').first().click();
        assert.equal(await page.inputValue('#locationInput'), '');
        assert.equal(await page.inputValue('#destinationInput'), '');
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
