// Run against a local app with route data. Resize a single page to exercise layout changes.
const assert = require('node:assert/strict');
const { chromium } = require('playwright-core');
const baseURL = new URL(process.argv[2] || 'http://127.0.0.1:5126');
assert.ok(['localhost', '127.0.0.1'].includes(baseURL.hostname));

async function check(browser) {
    const page = await browser.newPage({baseURL: baseURL.origin, serviceWorkers: 'block'});
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.route('https://tile.openstreetmap.org/**', route => route.abort());
    await page.goto('/Calculator', {waitUntil: 'domcontentloaded'});
    await page.waitForSelector('#locationInput:enabled', {state: 'attached'});
    await page.waitForSelector('#map.leaflet-container');
    await page.evaluate(() => document.fonts.ready);
    assert.equal(await page.locator('#coverageTrip, .details-heading select, #exploreTrips, #coverage, #coverageUse, datalist, #openDistance, #distanceDialog, #distanceKm').count(), 0);
    assert.equal(await page.locator('.panel [role=combobox]').count(), 2);
    assert.doesNotMatch(await page.innerText('body'), /Explore 65 mapped trips|Enter distance/i);

    // Pause a warm request so even a brief update banner would be visible.
    let resume;
    const held = new Promise(resolve => { resume = resolve; });
    await page.route('**/api/routes', async route => {
        await held;
        await route.continue();
    }, {times: 1});
    const response = page.waitForResponse('**/api/routes');
    await page.reload({waitUntil: 'domcontentloaded'});
    assert(await page.isEnabled('#locationInput'));
    assert(await page.isHidden('#routeNotice'));
    resume();
    assert((await response).ok());
    await page.waitForSelector('#map.leaflet-container');
    await page.evaluate(() => document.fonts.ready);

    const settle = () => page.evaluate(() => Promise.all(
        document.getAnimations().filter(a => a.effect.getTiming().iterations !== Infinity)
            .map(a => a.finished.catch(() => {}))));

    async function fits(name, desktop) {
        const issues = await page.evaluate(desktop => {
            const box = s => document.querySelector(s).getBoundingClientRect();
            const root = document.documentElement, panel = document.querySelector('.panel');
            const banner = box('.map-banner'), bottom = box('.map-bottom');
            const locate = box('#locateBtn'), tabs = box('#mobileTabs');
            const layers = box('.leaflet-control-layers-toggle');
            const problems = [];
            if (root.scrollHeight > innerHeight || root.scrollWidth > innerWidth) problems.push('page overflow');
            if (desktop && panel.scrollHeight > panel.clientHeight + 1) problems.push('desktop panel scroll');
            if (banner.bottom > bottom.top || bottom.bottom > innerHeight) problems.push('clipped map cards');
            if (layers.top < banner.bottom || layers.bottom > bottom.top) problems.push('street layer overlaps cards');
            if (locate.height && layers.bottom > locate.top && layers.left < locate.right && layers.right > locate.left)
                problems.push('street layer overlaps location');
            if (locate.height && (locate.top < banner.bottom || locate.bottom > bottom.top)) problems.push('location overlap');
            if (tabs.height && !document.body.classList.contains('fare-expanded') && box('.panel').bottom > tabs.top)
                problems.push('navigation overlap');
            return problems;
        }, desktop);
        assert.deepEqual(issues, [], name);
    }
    for (const [width, height] of [[1440,826], [1366,768], [1280,720], [1024,600], [1920,1080],
        [390,844], [390,880], [375,667], [320,568], [768,1024], [844,390], [568,320], [1440,826]]) {
        const size = width + '×' + height;
        await page.setViewportSize({width, height});
        await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
        await fits(size, width > 900);
        await page.click('#distText');
        assert.equal(await page.locator('dialog[open]').count(), 0);
        assert.equal(await page.locator('#distText').evaluate(el => !!el.closest('button, a')), false);
        if (width <= 900 && height > width) {
            for (const field of ['locationInput', 'destinationInput']) {
                await page.click('[data-details=' + field + ']');
                assert.equal(await page.getAttribute('#sheetToggle', 'aria-expanded'), 'true');
                assert(await page.isHidden('#locateBtn'));
                await settle();
                await page.waitForFunction(id => {
                    const input = document.getElementById(id), rect = input.getBoundingClientRect();
                    return document.activeElement === input && rect.top >= document.getElementById('sheetToggle').getBoundingClientRect().bottom &&
                        rect.bottom <= document.querySelector('.panel').getBoundingClientRect().bottom;
                }, field);
                await fits(size + ' expanded');
                await page.keyboard.press('Escape');
                await settle();
            }
        }
        console.log(size, 'passed');
    }
    assert.deepEqual(errors, []);
}

(async () => {
    const browser = await chromium.launch({channel: 'chrome'});
    try { await check(browser); }
    finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
