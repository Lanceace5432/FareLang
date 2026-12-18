// Read-only Chrome check. Run against the local SQL pilot or the Frontend profile.
const assert = require('node:assert/strict');
const { chromium } = require('playwright-core');
const baseURL = process.argv[2] || 'http://localhost:5020';
const api = new URL('/api/routes', baseURL).href;

async function check(browser, width, height) {
    const context = await browser.newContext({ baseURL, viewport: {width, height}, reducedMotion: 'reduce' });
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.setDefaultTimeout(30000);
    const notice = page.locator('#routeNotice');
    const retry = page.locator('#retryRoutes');
    const status = value => page.locator('#dataStatus').filter({hasText: value}).waitFor();
    const read = () => page.evaluate(() =>
        JSON.parse(localStorage.getItem('farelang.routes.v1.' + document.body.dataset.routeSource)));
    const savedNotice = async () => {
        await status('Offline · Fares may be outdated');
        assert(await retry.isVisible() && await retry.isEnabled());
        assert.equal(await page.textContent('#dataStatus'), 'Offline · Fares may be outdated');
        assert.match(await page.getAttribute('#dataStatus', 'title'), /Saved .+\nFares may be outdated/);
        assert(await notice.evaluate(el => el.nextElementSibling.matches('.complaint') &&
            getComputedStyle(el).backgroundColor === 'rgba(0, 0, 0, 0)'));
    };
    const waitForVersion = version => page.waitForFunction(v => JSON.parse(localStorage.getItem(
        'farelang.routes.v1.' + document.body.dataset.routeSource)).data.version === v, version);
    const shot = async name => {
        assert(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
        if (process.env.RIDER_SCREENSHOTS)
            await page.screenshot({path: 'docs/rev107/' + name + '-' + width + '.png'});
    };
    const reloadOffline = async () => {
        await context.setOffline(true);
        await page.waitForFunction(() => !navigator.onLine);
        const response = await page.reload({waitUntil: 'domcontentloaded'});
        assert(response.fromServiceWorker());
        assert.equal(await page.locator('[name=__RequestVerificationToken]').count(), 0);
    };
    try {
        // Hold the first request while the anonymous shell installs, then try each failure.
        let pending;
        await page.route(api, route => { pending = route; }, {times: 1});
        await page.goto('/Calculator', {waitUntil:'domcontentloaded'});
        assert(await notice.isHidden());
        await page.waitForFunction(() => !!navigator.serviceWorker?.controller);
        assert(await page.locator('#locationInput').isDisabled());
        await pending.fulfill({json: {stops: [], journeys: []}});
        await status('No routes available');
        await page.route(api, route => route.fulfill({status:503, json:{type:'urn:farelang:no-fares'}}), {times:1});
        await retry.click();
        await status('Fares unavailable');
        const fareRequests = [];
        page.on('request', request => {
            if (new URL(request.url()).pathname === '/api/fares') fareRequests.push(request.url());
        });
        await page.route(api, route => route.fulfill({status:503, json:{type:'urn:farelang:no-routes'}}), {times:1});
        await retry.click();
        await status('No routes available');
        assert.deepEqual(fareRequests, []);
        assert(await page.isDisabled('#locationInput'));
        await page.route(api, route => route.fulfill({status:503, body:'temporary failure'}), {times:1});
        await retry.click();
        await status('Routes and fares unavailable');
        assert.equal(await read(), null);
        await reloadOffline();
        await status('Connect to load');
        assert(await retry.isHidden());
        assert.equal(await page.locator('#openDistance, #distanceDialog, #distanceKm').count(), 0);
        await shot('no-data');

        const [response] = await Promise.all([page.waitForResponse(api), context.setOffline(false)]);
        assert.equal(response.status(), 200);
        assert(!response.fromServiceWorker());
        await notice.waitFor({state:'hidden'});
        const initial = await read();
        assert.deepEqual(initial.data, await response.json());
        const pilot = initial.data.source === 'database';
        await reloadOffline();
        await savedNotice();
        assert.deepEqual(await read(), initial);
        if (width < 900) await page.click('#sheetToggle');
        const from = pilot ? 'Plaza Lawton' : 'Cubao';
        await page.fill('#locationInput', from);
        await page.fill('#destinationInput', pilot ? 'PITX (arrival)' : 'Quiapo');
        await page.locator('#fareAmount').filter({hasText:/\d+\.\d{2}/}).waitFor();
        await shot('saved');
        const price = () => page.locator('#fareAmount').innerText();
        const firstPrice = await price();
        assert.equal(await page.locator('#distText').evaluate(el => el.closest('button, a')), null);

        // An online failure must preserve all saved prices. Then supply a changed
        // route label and price only inside this browser, leaving the server untouched.
        await page.route(api, route => route.fulfill({json:{stops:[]}}), {times:1});
        await Promise.all([page.waitForResponse(api), context.setOffline(false)]);
        await status(/^Fares may be outdated$/);
        assert.deepEqual(await read(), initial);
        assert.equal(await price(), firstPrice);
        const changed = structuredClone(initial.data);
        changed.version++;
        changed.stops.find(s => s.name === from).name = 'Updated stop';
        if (pilot) {
            const rates = changed.estimateFares.Traditional;
            rates.regular = rates.regular.map(amount => amount + 1);
        } else {
            for (const trip of changed.journeys) {
                if (trip.vehicle === 'Traditional' && trip.regularFare !== null) trip.regularFare += 1;
            }
        }
        await page.route(api, route => route.fulfill({json:changed}), {times:1});
        await retry.click();
        await waitForVersion(changed.version);
        assert(await notice.isHidden());
        assert.equal(await page.inputValue('#locationInput'), 'Updated stop');
        assert.deepEqual((await read()).data, changed);
        assert.equal(await price(), '₱' + (Number(firstPrice.slice(1)) + 1).toFixed(2));
        await context.setOffline(true);
        await savedNotice();
        await context.setOffline(false);
        await waitForVersion(initial.data.version);
        assert.equal(await price(), firstPrice);
        assert.equal(await page.inputValue('#locationInput'), from);
        const refreshed = await read();
        assert.deepEqual(refreshed.data, initial.data);
        assert(refreshed.savedAt > initial.savedAt);

        // A second reconnect must not wait for an earlier stalled refresh.
        await context.setOffline(true);
        await savedNotice();
        let obsolete;
        await page.route(api, route => { obsolete = route; }, {times:1});
        await Promise.all([page.waitForRequest(api), context.setOffline(false)]);
        assert.doesNotMatch(await notice.innerText(), /Updating/);
        await context.setOffline(true);
        await page.waitForFunction(() => !navigator.onLine && !document.querySelector('#retryRoutes').disabled);
        await savedNotice();
        const [latest] = await Promise.all([page.waitForResponse(api), context.setOffline(false)]);
        assert.equal(latest.status(), 200);
        await page.waitForFunction(() => !document.querySelector('#retryRoutes').disabled);
        assert(await notice.isHidden());
        await obsolete.fulfill({json:changed});
        assert.deepEqual((await read()).data, initial.data);

        // A real form carries a token. Only the anonymous calculator can be
        // restored from the service worker, even after visiting that form.
        await page.goto('/Admin/Account/Login');
        assert(await page.locator('[name=__RequestVerificationToken]').count());
        const html = await page.evaluate(async () => {
            const pages = [];
            for (const name of await caches.keys()) {
                const cache = await caches.open(name);
                for (const request of await cache.keys()) {
                    const path = new URL(request.url).pathname;
                    if (/^\/(Admin|api)\b/i.test(path)) throw Error('Unexpected cache entry: ' + path);
                    const response = await cache.match(request);
                    if (response.headers.get('content-type')?.includes('text/html')) {
                        if ((await response.text()).includes('__RequestVerificationToken')) throw Error('Cached token');
                        pages.push(path);
                    }
                }
            }
            return pages;
        });
        assert.deepEqual(html, ['/Calculator/Offline']);
        await context.setOffline(true);
        for (const path of ['/Admin/Account/Login', '/Admin/FareMatrix/Manage', '/']) {
            await assert.rejects(page.goto(path, {waitUntil:'domcontentloaded'}), /net::ERR_/);
        }
        assert.deepEqual(errors, []);
        console.log('Passed', width, height, initial.data.source);
    } finally {
        await context.close();
    }
}

(async () => {
    const browser = await chromium.launch({channel:'chrome'});
    try {
        console.log('Chrome', browser.version());
        await check(browser, 390, 844);
        await check(browser, 1440, 900);
    } finally {
        await browser.close();
    }
})().catch(error => {console.error(error); process.exitCode = 1;});
