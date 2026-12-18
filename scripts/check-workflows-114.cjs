// Run from the integrated repository root. All writes use a fresh LocalDB database.
const assert = require('node:assert/strict');
const { execFileSync, spawn } = require('node:child_process');
const { randomUUID } = require('node:crypto');
const { once } = require('node:events');
const fs = require('node:fs');
const path = require('node:path');
const { setTimeout: delay } = require('node:timers/promises');
const { chromium } = require('playwright-core');

const app = path.resolve('FareLang/FareLang');
const [mode, sampleRoot] = process.argv.slice(2);
assert(process.argv.length === 2 || (mode === '--sample' && process.argv.length <= 4),
    'Usage: node scripts/check-workflows-114.cjs [--sample [path-to-158-checkout]]');
const sample = mode === '--sample';
// The app under test always comes from the current checkout, even if the fixture lives in a separate one.
const loader = path.resolve(sampleRoot || '.', 'scripts/samples/seed-transit.cjs');
if (sample && !fs.existsSync(loader)) {
    throw new Error('Sample data requires the #158 fixture. Pass --sample followed by its checkout directory.');
}
const fixture = sample ? require(loader) : null;
const output = fs.mkdtempSync(path.join(require('node:os').tmpdir(), 'fl114-'));
const evidence = path.resolve(process.env.QA_EVIDENCE || (sample ? path.join(output, 'sample') : 'docs/rev114'));
const dll = path.join(output, 'FareLang.dll');
const instance = '(localdb)\\MSSQLLocalDB';
const baseURL = 'http://127.0.0.1:5114';
const login = '/Admin/Account/Login', editor = '/Admin/FareMatrix/Manage';
const email = 'qa@example.invalid', password = randomUUID();
const env = { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development', DOTNET_ENVIRONMENT: 'Development',
    Admin__Email: email, FARELANG_SECRETS_DIR: '' };
const dotnet = (args, input) => execFileSync('dotnet', args, {env, cwd: app, input, encoding:'utf8', windowsHide:true});
const sql = query => execFileSync('sqlcmd', ['-S', instance, '-E', '-b', '-d', 'master', '-Q', query],
    {windowsHide: true, encoding: 'utf8'});

async function walk(browser, width, height) {
    const name = (sample ? 'FareLangSample_' : 'FareLang114_') + randomUUID().replaceAll('-', '');
    env.ConnectionStrings__FareLangSqlServer = 'Server=' + instance + ';Database=' + name +
        ';Integrated Security=True;TrustServerCertificate=True';
    assert(!await fetch(baseURL).then(() => true, () => false), 'Port 5114 in use');
    sql('CREATE DATABASE [' + name + ']');
    let server, context, rider;
    try {
        assert(dotnet([dll, '--check-database']).trim().endsWith('Database ' + name));
        dotnet([dll, '--migrate']);
        if (sample) fixture.seedTransit({app, database:name, output});
        server = spawn('dotnet', [dll, '--urls', baseURL], {env, cwd: app, windowsHide:true, stdio:'ignore'});
        for (let i=0; i<90; ++i) {
            assert.equal(server.exitCode, null);
            if (await fetch(baseURL).then(r => r.ok, () => false)) break;
            await delay(400);
        }
        context = await browser.newContext({baseURL, viewport:{width,height}, reducedMotion:'reduce',
            serviceWorkers:'block', isMobile:width < 900, hasTouch:width < 900});
        const errors = [];
        context.on('page', p => p.on('pageerror', e => errors.push(e.message)));
        await context.route('https://tile.openstreetmap.org/**', r => r.abort());
        const page = await context.newPage();
        const seen = new Set();
        const shot = async (label, p = page) => {
            await p.evaluate(() => document.fonts.ready);
            await p.screenshot({path:path.join(evidence, label + '-' + width + '.png'), animations:'disabled',
                maskColor: '#54617e',
                mask: [p.locator('#Email, #Password, .account-name, .sign-in-button bdi, #mobileTabs bdi')]});
        };
        async function audit(p = page) {
            const url = new URL(p.url());
            assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1), url.pathname + ' overflow');
            const links = await p.locator('a[href]').evaluateAll(list => list.map(a => a.href));
            for (const href of links) {
                const dest = new URL(href);
                assert.doesNotMatch(dest.pathname, /request.account|apply|register|signup/i);
                if (dest.origin !== baseURL) continue;
                if (dest.hash && dest.pathname === url.pathname && dest.search === url.search) {
                    assert.ok(await p.evaluate(id => !!document.getElementById(id), dest.hash.slice(1)), href);
                    continue; // A fragment on a POST result stays in that document.
                }
                if (seen.has(href)) continue;
                const r = await p.request.get(href);
                assert.equal(r.status(), 200, href);
                if (dest.hash) assert.ok((await r.text()).includes('id="' + dest.hash.slice(1) + '"'), href);
                seen.add(href);
            }
            assert.equal(await p.locator('form[action*="Request"], a[href*="Request"]').count(), 0);
            assert.equal(await p.locator('input:not([type=hidden]), select, textarea').evaluateAll(inputs =>
                inputs.filter(i => !i.labels?.length && !i.hasAttribute('aria-label') && !i.hasAttribute('aria-labelledby')).map(i => i.id).join(',')), '', url.pathname + ' missing label');
        }
        async function visit(route) {
            const response = await page.goto(route, {waitUntil:'domcontentloaded'});
            assert.equal(response.status(), 200, route);
            await audit();
        }
        console.log(width, height, 'public navigation');
        for (const path of ['/', '/Home/Privacy', '/Home/Error', '/Calculator', '/Calculator/Offline',
            '/FareMatrix', '/FareMatrix/Traditional', '/FareMatrix/EJeep', login]) await visit(path);
        const report = await page.request.get('/Report/Create', {maxRedirects:0});
        assert.equal(report.status(), 302);
        assert.equal(report.headers().location, 'https://ltfrb.gov.ph/complaints/');
        assert.equal(report.headers()['referrer-policy'], 'no-referrer');
        for (const path of ['/Admin', editor, '/Admin/FareMatrix', '/Admin/FareMatrix/Edit', '/Admin/FareMatrix/Updated',
            '/Admin/FareMatrix/Traditional', '/Admin/FareMatrix/EJeep']) {
            const r = await page.request.get(path, {maxRedirects:0});
            assert.equal(r.status(), 302);
            assert.equal(new URL(r.headers().location, baseURL).pathname, login);
        }
        for (const path of ['/Account/Request','/Admin/Account/Request','/Account/RequestFailed',
            '/Admin/Account/RequestFailed','/Account/RequestSubmitted','/Admin/Account/RequestSubmitted',
            '/Admin/Account/Requests/1a7fc4d9-bc95-4e7a-85d7-e63655030ac0','/Account/Register','/FareQuote']) {
            assert.equal((await page.request.get(path)).status(), 404, path);
        }
        await page.focus('#Email');
        await page.keyboard.press('Tab');
        assert.ok(await page.locator('#Password:focus').count());
        await page.fill('#Email', email);
        await page.fill('#Password', 'invalid');
        await page.click('.login-submit');
        await page.locator('[role=alert]').filter({hasText:/email or password is incorrect/i}).waitFor();
        assert.equal(await page.inputValue('#Password'), '');
        await shot('login-error');
        await page.fill('#Email',email);
        await page.fill('#Password', password);
        await page.click('.login-submit');
        await page.waitForURL('**/Admin');
        seen.clear();
        await audit();
        await page.getByRole('link',{name:'Manage published fares'}).click();
        await page.waitForURL('**' + editor);
        await audit();
        assert.equal(await page.locator('form[action$="/SaveChanges"]').count(), 1);
        const redirect = await page.request.get('/Admin/FareMatrix', {maxRedirects:0, headers:{accept:'text/html'}});
        assert.equal(redirect.status(), 302);
        assert.equal(new URL(redirect.headers().location, baseURL).pathname, editor);
        await page.selectOption('#Category', 'Modern');
        assert(await page.isVisible('#ModernBaseFare'));
        await page.selectOption('#Category', 'Traditional');
        assert(await page.isVisible('#TraditionalBaseFare'));
        await page.click('.matrix-editor-cancel');
        assert.match(new URL(page.url()).pathname, /^\/FareMatrix/);
        for (const path of ['/Admin/FareMatrix/Traditional','/Admin/FareMatrix/EJeep','/Admin/FareMatrix/Edit']) {
            await visit(path);
            assert.equal(await page.locator('#main-content').count(), 1);
        }
        await page.click('.matrix-editor-primary');
        await page.locator('#update-title').waitFor();
        await audit();
        assert.match(await page.innerText('main'), /preview/i);
        await visit(editor);
        assert.equal(Number(await page.inputValue('#TraditionalBaseFare')), 14);
        console.log(width, 'admin login, cancel, preview and labels');
        const stale = await context.newPage();
        await stale.goto(editor);
        async function fill(p, note) {
            await p.fill('#ChangeNote', note);
            await p.fill('#Source', 'QA fixture');
            await p.check('[name=confirmed]');
        }
        await fill(stale, 'Previous edit');
        await fill(page, 'Test publication');
        // A hidden invalid amount must bring its vehicle group back before submit.
        await page.selectOption('#Category', 'Modern');
        await page.fill('#ModernBaseFare', '0');
        await page.selectOption('#Category', 'Traditional');
        const requests = [];
        page.on('request', r => { if (r.url().endsWith('/SaveChanges')) requests.push(r.method()); });
        await page.focus('.matrix-editor-primary');
        await page.keyboard.press('Enter');
        await page.waitForSelector('#ModernBaseFare:focus');
        assert.equal(await page.inputValue('#Category'), 'Modern');
        assert.deepEqual(requests, []);
        await page.fill('#ModernBaseFare', '17');
        await page.selectOption('#Category', 'Traditional');
        await page.fill('#TraditionalBaseFare', '0');
        await page.selectOption('#Category', 'Modern');
        await page.fill('#ModernBaseFare', '0');
        await page.selectOption('#Category', 'Traditional');
        await page.locator('.matrix-editor-form').evaluate(f => { f.noValidate = true; f.requestSubmit(); });
        await page.waitForSelector('.validation-summary-errors');
        await shot('invalid-rate');
        await fill(page, 'Test publication');
        await page.fill('#TraditionalBaseFare', '18');
        assert.equal(await page.locator('li[data-field=TraditionalBaseFare]').count(), 0);
        assert.ok(await page.isVisible('li[data-field=ModernBaseFare]'));
        await page.selectOption('#Category', 'Modern');
        await page.fill('#ModernBaseFare', '17');
        assert.ok(await page.isHidden('.validation-summary-errors'));
        assert.equal(await page.locator('[data-rates] input.input-validation-error').count(), 0);
        await page.selectOption('#Category', 'Traditional');
        const save = page.locator('.matrix-editor-primary');
        await save.evaluate(b => b.scrollIntoView({block: 'center', behavior: 'instant'}));
        if (width < 900) {
            const rect = await save.boundingBox(), tabs = await page.locator('#mobileTabs').boundingBox();
            assert.ok(rect.y + rect.height < tabs.y, 'Save overlaps bottom navigation');
        }
        await shot('confirm');
        // #104 / #107: keep an anonymous rider offline while the administrator publishes.
        let trip;
        if (sample) {
            rider = await browser.newContext({baseURL, viewport:{width,height}, reducedMotion:'reduce',
                isMobile:width < 900, hasTouch:width < 900});
            trip = await rider.newPage();
            await trip.goto('/Calculator', {waitUntil:'domcontentloaded'});
            if (width < 900) await trip.click('#sheetToggle');
            await trip.fill('#locationInput','Sample Market');
            await trip.fill('#destinationInput','Sample Terminal');
            assert.equal(await trip.textContent('#fareAmount'), '₱20.00');
            await trip.waitForFunction(() => Boolean(navigator.serviceWorker.controller));
            await rider.setOffline(true);
            await trip.waitForFunction(() => !navigator.onLine && !document.querySelector('#retryRoutes').disabled);
            await trip.locator('#dataStatus').filter({hasText:'Offline · Fares may be outdated'}).waitFor();
        }
        await save.click();
        await page.locator('.alert-success').waitFor();
        await page.evaluate(() => window.scrollTo({top:0,behavior:'instant'}));
        await shot('published');
        if (sample) {
            assert.equal(await trip.textContent('#fareAmount'), '₱20.00');
            await trip.check('#passengerDiscounted');
            assert.equal(await trip.textContent('#fareAmount'), '₱16.00');
            const refresh = trip.waitForResponse(r => r.url() === baseURL + '/api/routes' && r.ok());
            await rider.setOffline(false);
            const live = await (await refresh).json();
            assert.equal(live.version, 2);
            await trip.locator('#fareAmount').filter({hasText:'₱19.25'}).waitFor();
            assert.equal(await trip.textContent('#routeText'), 'Sample Market → Sample Terminal');
            assert.equal(await trip.textContent('#fareLabel'), 'ESTIMATED FARE');
            assert.equal(await trip.textContent('#fareAmount'), '₱19.25');
            assert.equal(await trip.textContent('#regularAmount'), '₱24.00');
            const saved = await trip.evaluate(() => JSON.parse(localStorage.getItem('farelang.routes.v1.database')));
            assert.deepEqual(saved.data, live);
            await trip.locator('#fareLabel').scrollIntoViewIfNeeded();
            await shot('sample-reconnected', trip);
            console.log(width, 'live SQL publication refreshed the cached trip and discount without reselection');
        }
        const [conflict] = await Promise.all([stale.waitForResponse(r => r.url().endsWith('/SaveChanges')),
            stale.click('.matrix-editor-primary')]);
        assert.equal(conflict.status(), 409);
        await stale.getByText('Reload latest rates').waitFor();
        await audit(stale);
        await stale.locator('a[href="#main-content"]').focus();
        await stale.keyboard.press('Enter');
        assert.ok(await stale.locator('#main-content:focus').count());
        await shot('stale', stale);
        await stale.getByText('Reload latest rates').click();
        await stale.waitForURL('**' + editor);
        assert.equal(Number(await stale.inputValue('#TraditionalBaseFare')), 18);
        await visit('/FareMatrix/Traditional');
        assert.match(await page.innerText('.matrix-badge'), /App-published/);
        assert.equal(await page.locator('a[href*="drive.google.com"]').count(), 0);
        await visit('/Admin');
        await page.getByRole('button', {name:'Sign out'}).click();
        await page.waitForURL('**' + login);
        assert.equal((await page.request.get(editor, {maxRedirects:0})).status(), 302);
        assert.deepEqual(errors, []);
        console.log(width, 'hidden rate, invalid, publish, stale save, reload and sign-out passed');
    } finally {
        await rider?.close();
        await context?.close();
        if (server && server.exitCode === null) {
            const done = once(server,'exit');
            server.kill();
            await done;
        }
        sql('DROP DATABASE [' + name + ']');
    }
}
(async () => {
    fs.mkdirSync(evidence, {recursive:true});
    dotnet(['build','FareLang.csproj','--no-restore','-o',output,'-p:UseAppHost=false']);
    env.Admin__PasswordHash = dotnet([dll,'--hash-admin-password'],password + '\n').trim();
    const browser = await chromium.launch({channel:'chrome'});
    try {
        console.log('Chrome',browser.version());
        await walk(browser,1440,900);
        await walk(browser,390,844);
        console.log('Evidence:', evidence);
    } finally { await browser.close(); }
})().catch(err => {console.error(err.message,err.stack?.split('\n').slice(1,3));process.exitCode=1;});
