// Run against the frontend profile with node scripts/check-mobile-tabs.cjs [local URL].
const assert = require('node:assert/strict');
const { chromium } = require('playwright-core');

const baseURL = new URL(process.argv[2] || 'http://localhost:5020');
assert.ok(['localhost', '127.0.0.1'].includes(baseURL.hostname));

async function check(browser, width, reducedMotion) {
    const page = await browser.newPage({
        baseURL: baseURL.origin, viewport: { width, height: 844 },
        isMobile: true, hasTouch: true, reducedMotion, serviceWorkers: 'block'
    });
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    // Reproduce a hosted page whose tab stylesheet arrives after the browser checks for opt-in.
    await page.route('**/css/mobile-tabs.css*', async route => {
        await new Promise(resolve => setTimeout(resolve, 500));
        await route.continue();
    });
    // Inspect actual cross-document animations before they finish, even on a slow machine.
    await page.addInitScript(() => {
        addEventListener('pagereveal', ({ viewTransition }) => {
            window.motion = viewTransition?.ready.then(() => {
                const next = document.querySelector('#mobileTabs a:not([aria-current])');
                const box = next.getBoundingClientRect();
                const hit = document.elementFromPoint(box.x + box.width / 2, box.y + box.height / 2);
                return {
                    canSwitch: next.contains(hit),
                    layers: document.getAnimations().map(a => a.effect.pseudoElement)
                };
            });
        });
    });

    await page.goto('/');
    const tabs = page.locator('#mobileTabs');
    const selected = tabs.locator('[aria-current="page"]');
    const bar = await tabs.boundingBox();
    for (const name of ['Calculate fare', 'LTFRB matrix', 'Admin login', 'Home']) {
        const link = tabs.getByRole('link', { name, exact: true });
        await link.tap();
        await link.and(selected).waitFor();
        assert.equal(await selected.count(), 1);
        await page.waitForFunction(() => 'motion' in window);
        const motion = await page.evaluate(() => window.motion);
        if (reducedMotion === 'reduce') {
            assert.equal(motion, undefined);
        } else {
            assert.ok(motion?.canSwitch, name + ' should allow another tap during navigation');
            assert.ok(motion.layers.includes('::view-transition-new(tab-content)'), name + ' page transition');
            assert.ok(motion.layers.includes('::view-transition-group(tab-pill)'), name + ' tab transition');
        }
        await page.evaluate(() => document.activeViewTransition?.finished);
        assert.deepEqual(await tabs.boundingBox(), bar);
        assert.ok((await selected.boundingBox()).height >= 44);
    }
    await page.setViewportSize({ width: 1024, height: 768 });
    assert.ok(await tabs.isHidden());
    assert.deepEqual(errors, []);
    await page.close();
    console.log(width, reducedMotion, 'passed');
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        await check(browser, 390, 'no-preference');
        await check(browser, 320, 'reduce');
    } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
