// Run with the Frontend profile. See docs/rev105/README.md.
const { chromium } = require('playwright-core');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const baseURL = process.env.RIDER_URL || 'http://localhost:5105';
async function check(browser, width, height) {
    const phone = width < 900;
    const page = await browser.newPage({baseURL, viewport: {width, height}, reducedMotion: 'reduce'});
    page.setDefaultTimeout(6000);
    const key = k => page.keyboard.press(k);
    const shot = async name => {
        assert(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), name + ' overflow');
        await page.screenshot({path: 'docs/rev105/' + name + '-' + width + '.png'});
    };
    await page.goto('/Calculator');
    await page.waitForSelector('#locationInput:enabled', {state: 'attached'});
    await key('Tab');
    assert.equal(await page.locator(':focus').innerText(), 'Skip to main content');
    await key('Enter');
    if (phone) {
        await key('Tab');
        assert(await page.locator('#sheetToggle:focus').count());
        await key('Enter');
    }
    await page.fill('#locationInput', 'Unknown stop');
    await key('Tab');
    assert.equal(await page.getAttribute('#locationInput', 'aria-invalid'), 'true');
    assert(await page.locator('#locationInputError').isVisible());
    await page.fill('#locationInput', 'Cubao');
    await page.fill('#destinationInput', 'Quiapo');
    await page.focus('#vehicleTraditional');
    await key('ArrowRight');
    assert(await page.isChecked('#vehicleModern'));
    await page.focus('#passengerRegular');
    await key('ArrowRight');
    assert(await page.isChecked('#passengerDiscounted'));
    assert.match(await page.innerText('#fareAmount'), /25\.00/);
    await shot('trip');
    if (phone) {
        await key('Escape');
        assert(await page.locator('#sheetToggle:focus').count());
        await page.click('.mobile-tabs [aria-label="LTFRB matrix"]');
    } else await page.goto('/FareMatrix/Traditional');
    assert.equal(await page.locator('tbody tr').count(), 50);
    await page.focus('.matrix-table-scroll');
    await key('End');
    await page.waitForFunction(() => document.querySelector('.matrix-table-scroll').scrollTop > 0);
    await shot('guide');
    await page.focus('summary');
    await key('Enter');
    await key('Tab');
    await key('Tab');
    await key('Enter');
    await page.waitForURL('**/FareMatrix/EJeep');
    assert.equal(await page.locator('tbody tr').count(), 50);
    if (phone) {
        await page.click('.mobile-tabs [aria-label="Calculate fare"]');
        await page.waitForURL('**/Calculator');
    }
    await page.goto('/FareQuote');
    await page.selectOption('#Type', {index: 1});
    await page.selectOption('#PassengerType', {index: 1});
    await page.fill('#DistanceKm', '51');
    await key('Enter');
    assert(await page.locator('#DistanceKm:invalid').count());
    await page.fill('#DistanceKm', '5');
    await key('Enter');
    await page.waitForSelector('#fare-result');
    await shot('quote');
    await page.close();
    console.log('Passed', width, height);
}
(async () => {
    fs.mkdirSync('docs/rev105', {recursive: true});
    const browser = await chromium.launch({channel: 'chrome'});
    try {
        await check(browser, 390, 844);
        await check(browser, 1440, 900);
    } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exitCode = 1; });
