// Opt-in browser check for the frontend fixtures and the BE-04 pilot. See docs/BE-06.md.
const assert = require('node:assert/strict');
const { chromium } = require('playwright');

async function check(browser, url, mobile, pilot) {
    const context = await browser.newContext({
        viewport: mobile ? { width: 390, height: 844 } : { width: 1366, height: 900 },
        isMobile: mobile, hasTouch: mobile, reducedMotion: 'reduce', permissions: []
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
        await page.goto(new URL('/Calculator', url).href, { waitUntil: 'domcontentloaded' });
        await page.waitForSelector('#locateBtn:enabled');
        await page.click('#locateBtn');
        await page.getByText(/Could not get your location/).waitFor();
        await page.evaluate(() => navigator.serviceWorker.ready.then(() => true));
        assert.equal(await page.locator('body').getAttribute('data-route-source'), pilot ? 'database' : 'demo');
        const from = pilot ? 'Plaza Lawton' : 'Cubao';
        const to = pilot ? 'PITX (arrival)' : 'Quiapo';
        const route = pilot ? 'MJ_OSM_9279677' : 'DEMO-M';
        const checkQuote = async () => {
            assert.ok((await text('routeLabel')).includes(route));
            assert.equal(await text('routeText'), from + ' → ' + to);
            assert.ok(await page.locator('#routeText').evaluate(el => el.scrollWidth <= el.clientWidth));
            assert.equal(await text('distLabel'), pilot ? 'Not verified' : 'Estimated');
            if (pilot) return unavailable();
            assert.match(await text('distanceStatus'), /Estimated 10 km.*Fare may vary/);
            assert.equal(await text('fareAmount'), '₱25.00');
            assert.equal(await text('fareBreakdown'), 'Regular ₱31.50 · Discount ₱6.50');
        };

        await toggle();
        await page.check('#vehicleModern');
        await toggle();
        // Select both points on the real map, including the overlapping PITX markers.
        await page.locator('#map [aria-label="' + from + '"]').click();
        await page.locator('#map [aria-label="' + to + '"]').click();
        if (pilot) await page.getByRole('button', { name: to, exact: true }).click();
        assert.equal(await text('fareAmount'), pilot ? '—' : '₱31.50');
        assert.match(await text('dataStatus'), /v1 effective 2026-09-28/);
        await toggle();
        await page.check('#passengerDiscounted');
        await checkQuote();
        assert.equal(await page.locator('.complaint a').getAttribute('href'), 'https://ltfrb.gov.ph/complaints/');
        await select(to, from);
        await unavailable();
        assert.match(await text('distanceStatus'), /No matching modern trip/);
        if (pilot) {
            await select('PITX (departure)', from);
            assert.match(await text('routeLabel'), /MJ_OSM_9279638/);
            assert.equal(await text('distLabel'), 'Not verified');
            await unavailable();
            await page.check('#vehicleTraditional');
            assert.match(await text('distanceStatus'), /No matching traditional trip/);
            await unavailable();
        } else {
            await select(from, 'Divisoria');
            assert.equal(await text('distLabel'), 'Not verified');
            await unavailable();
        }

        await context.setOffline(true);
        await page.reload({ waitUntil: 'domcontentloaded' });
        await page.waitForSelector('#retryRoutes:enabled');
        assert.match(await text('dataStatus'), /Saved .*May be outdated/);
        assert.equal(await page.locator('#locationInput').inputValue(), '');
        assert.equal(await page.locator('[name=__RequestVerificationToken], .leaflet-container').count(), 0);
        await toggle();
        await select(from, to);
        await page.check('#vehicleModern');
        await page.check('#passengerDiscounted');
        await checkQuote();
        await context.setOffline(false);
        await page.waitForSelector('#retryRoutes', { state: 'hidden' });
        await page.waitForSelector('#map .leaflet-interactive');
        assert.doesNotMatch(await text('dataStatus'), /Saved/);
        await checkQuote();
        assert.deepEqual(errors, []);
        console.log('Passed', pilot ? 'BE-04 pilot' : 'demo', mobile ? 'mobile' : 'desktop');
    } finally {
        await context.close();
    }
}

async function main() {
    const urls = process.argv.slice(2);
    assert.ok(urls.length === 1 || urls.length === 2, 'Pass the frontend origin and optionally the BE-04 backend origin');
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        for (const [index, url] of urls.entries()) {
            for (const mobile of [false, true]) await check(browser, url, mobile, index === 1);
        }
    } finally {
        await browser.close();
    }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
