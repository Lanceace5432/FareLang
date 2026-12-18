// Run against the local Frontend profile. See docs/rev124/rhea/README.md.
const { chromium } = require('playwright-core');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const base = new URL(process.argv[2] || 'http://localhost:5124');
assert.equal(base.hostname, 'localhost');
assert.equal(base.protocol, 'http:');
assert(!base.username && !base.password);
const output = 'docs/rev124/rhea';

async function walk(browser, width, height, mobile) {
    const page = await browser.newPage({
        baseURL: base.origin, viewport: { width, height }, isMobile: mobile, hasTouch: mobile,
        deviceScaleFactor: 1, reducedMotion: 'reduce', locale: 'en-PH', serviceWorkers: 'block'
    });
    page.setDefaultTimeout(12000);
    const key = name => page.keyboard.press(name);
    const item = selector => page.locator(selector);
    const errors = [];
    page.on('pageerror', err => errors.push(err.message));
    page.on('response', response => {
        const url = new URL(response.url());
        if (url.origin === base.origin && response.status() >= 400)
            errors.push(response.status() + ' ' + url.pathname);
    });
    async function capture(name) {
        await page.evaluate(() => document.fonts.ready);
        assert(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth),
            name + ' has horizontal overflow at ' + width);
        await page.screenshot({ path: output + '/' + name + '-' + width + '.png', animations: 'disabled' });
    }
    async function skip() {
        await key('Tab');
        assert.equal(await item(':focus').innerText(), 'Skip to main content');
        await key('Enter');
        assert(await item('#rider-main:focus').count());
    }

    try {
        const response = await page.request.get('/api/routes');
        assert.equal((await response.json()).source, 'demo');
        await page.goto('/Calculator', { waitUntil: 'domcontentloaded' });
        await item('#locationInput:enabled').waitFor({ state: 'attached' });
        await skip();
        if (mobile) {
            await key('Tab');
            assert(await item('#sheetToggle:focus').count());
            await key('Enter');
        }
        const origin = item('#locationInput');
        await origin.fill('Unknown stop');
        await key('Tab');
        assert.equal(await origin.getAttribute('aria-invalid'), 'true');
        await item('#locationInputError').waitFor();
        await capture('invalid-stop');
        await origin.fill('Cubao');
        await item('#destinationInput').fill('Quiapo');
        await item('#vehicleTraditional').focus();
        await key('ArrowRight');
        await item('#passengerRegular').focus();
        await key('ArrowRight');
        assert(await item('#vehicleModern').isChecked());
        assert(await item('#passengerDiscounted').isChecked());
        assert.notEqual(await origin.getAttribute('aria-invalid'), 'true');
        assert.equal(await item('#locationInputError').innerText(), '');
        assert.match(await item('#distanceStatus').innerText(), /10 km/);
        assert.equal(await item('#eligibilityStatus').innerText(), 'Demo only');
        assert.equal(await item('#fareAmount').innerText(), '₱25.00');
        assert.match(await item('#fareBreakdown').innerText(), /₱31\.50.*₱6\.50/);
        await capture('trip');
        if (mobile) {
            await key('Escape');
            assert(await item('#sheetToggle:focus').count());
            await key('Enter');
        }

        await item('#manualQuote').click();
        await page.waitForURL('**/FareQuote');
        await skip();
        await item('#Type').selectOption('1');
        await item('#PassengerType').selectOption('1');
        const km = item('#DistanceKm');
        await km.fill('51');
        await key('Enter');
        assert(await km.evaluate(input => input.validity.rangeOverflow));
        assert.equal(await item('#fare-result').count(), 0);
        await km.fill('10');
        await key('Enter');
        await item('#fare-result').waitFor();
        assert.match(await item('#fare-result').innerText(), /Modern.*Student.*10 km/i);
        const values = await item('.quote-result tbody td').allInnerTexts();
        assert.deepEqual(values, ['₱31.50', '₱6.50', '₱25.00']);
        await capture('quote');

        await item('.quote-result > a').click();
        await page.waitForURL('**/FareMatrix/EJeep');
        const table = item('.matrix-table-scroll');
        assert.equal(await table.locator('tbody tr').count(), 50);
        assert.deepEqual(await table.locator('tbody tr').nth(9).locator('td').allInnerTexts(),
            [values[0], values[2]]);
        await item('#routeGuideButton').click();
        await item('#guideOrigin').selectOption({ label: 'Cubao' });
        const row = item('#guideRows li').filter({ hasText: 'Quiapo' });
        assert.match(await row.innerText(), /10 km[\s\S]*₱31\.50 regular.*₱25\.00 discounted/);
        await capture('by-stop');
        await key('Escape');
        assert(await item('#routeGuideButton:focus').count());

        await item('.matrix-picker summary').focus();
        await key('Enter');
        await key('Tab');
        await key('Enter');
        await page.waitForURL('**/FareMatrix/Traditional');
        assert.equal(await table.locator('tbody tr').count(), 50);
        assert.deepEqual(await table.locator('tbody tr').last().locator('td').allInnerTexts(),
            ['₱106.00', '₱84.75']);
        await table.focus();
        await key('End');
        await page.waitForFunction(() => {
            const t = document.querySelector('.matrix-table-scroll');
            return t.scrollTop + t.clientHeight >= t.scrollHeight - 1;
        });
        await capture('traditional');
        const back = mobile ? '#mobileTabs [aria-label="Calculate fare"]' : '.header-actions a[href="/Calculator"]';
        await item(back).click();
        await page.waitForURL('**/Calculator');
        await item('#locationInput:enabled').waitFor({ state: 'attached' });
        assert.deepEqual(errors, []);
        console.log('Passed', width, height, 'Cubao to Quiapo', ...values);
    } finally {
        await page.close();
    }
}

(async () => {
    fs.mkdirSync(output, { recursive: true });
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        console.log('Chrome', browser.version());
        await walk(browser, 1440, 900, false);
        await walk(browser, 390, 844, true);
    } finally {
        await browser.close();
    }
})().catch(error => { console.error(error); process.exitCode = 1; });
