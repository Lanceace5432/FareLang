// Opt-in browser check. Follow the report links without touching the external form.
const assert = require('node:assert/strict');
const { chromium, devices } = require('playwright-core');

const base = new URL(process.argv[2] || 'https://localhost:7044');
assert.ok(base.protocol === 'https:' || (base.protocol === 'http:' && base.hostname === 'localhost'));
const destination = 'https://ltfrb.gov.ph/complaints/';

async function check(browser, mobile, path) {
    const label = (mobile ? 'Pixel 7 emulation' : 'Desktop') + ' ' + path;
    const context = await browser.newContext({
        baseURL: base.origin, reducedMotion: 'reduce',
        ...(mobile ? devices['Pixel 7'] : { viewport: { width: 1366, height: 900 } })
    });
    try {
        const page = await context.newPage();
        page.setDefaultTimeout(60000);
        const entry = await page.goto('/Calculator', { waitUntil: 'domcontentloaded' });
        assert.equal(entry.status(), 200);
        if (mobile) await page.click('#sheetToggle');
        if (path === 'stops') {
            await page.fill('#locationInput', 'Plaza Lawton');
            await page.fill('#destinationInput', 'PITX (arrival)');
        } else {
            await page.click('#openDistance');
            await page.fill('#distanceKm', '7');
            await page.waitForSelector('#distanceResult:visible');
            await page.keyboard.press('Escape');
        }
        const link = page.getByRole('link', { name: 'Report a problem to LTFRB', exact: true });
        assert.equal(await link.getAttribute('href'), destination);
        assert.ok((await link.getAttribute('rel')).split(/\s+/).includes('noreferrer'));
        assert.match(await page.locator('#reportHint').innerText(), /requires internet access/i);

        const statuses = [];
        page.on('response', response => {
            const r = response.request();
            if (r.isNavigationRequest() && r.frame() === page.mainFrame()) statuses.push(response.status());
        });
        const [request] = await Promise.all([
            page.waitForRequest(r => r.isNavigationRequest() && r.frame() === page.mainFrame()),
            link.click({ noWaitAfter: true })
        ]);
        assert.equal(request.url(), destination);
        assert.equal(request.method(), 'GET');
        assert.equal(request.postData(), null);
        assert.equal(await request.headerValue('referer'), null);
        console.log(label, 'fixed GET, no query, body or referrer');

        const response = await request.response();
        if (!response) {
            console.warn(label, 'LTFRB unavailable', request.failure()?.errorText);
            return false;
        }
        // A successful redirect or a generic search form isn't proof that a
        // passenger can file a complaint. Check the final page itself.
        await page.waitForURL(url => url.origin !== base.origin, { waitUntil: 'domcontentloaded' });
        console.log(label, 'LTFRB HTTP', statuses.join(' → '));
        if (statuses.at(-1) >= 400) return false;
        const target = new URL(page.url());
        assert.equal(target.protocol, 'https:');
        assert.match(target.hostname, /(^|\.)ltfrb\.gov\.ph$/);
        const form = page.locator('form:visible').filter({ hasText: /complaint|concern/i })
            .filter({ has: page.locator('textarea:visible, input[type=email]:visible') });
        try {
            await form.first().waitFor({ timeout: 12000 });
        } catch (error) {
            if (error.name !== 'TimeoutError') throw error;
            console.warn(label, 'No visible complaint form at', target.origin + target.pathname,
                '— check for an embedded or changed form manually.');
            return false;
        }
        console.log(label, 'LTFRB complaint form visible, left untouched');
        return true;
    } finally {
        await context.close();
    }
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        console.log(base.origin, 'Chrome', browser.version());
        for (const mobile of [false, true]) {
            for (const path of ['stops', 'distance']) {
                try {
                    if (!await check(browser, mobile, path)) process.exitCode ||= 2;
                } catch (error) {
                    process.exitCode = 1;
                    console.error(mobile ? 'Pixel 7 emulation' : 'Desktop', path, error.message);
                }
            }
        }
    } finally {
        await browser.close();
    }
})().catch(error => { console.error(error.message); process.exitCode = 1; });
