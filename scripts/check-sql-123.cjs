// Run from the repository root. Requires Chrome and SQL Server LocalDB.
const { execFileSync, spawn } = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const { randomUUID } = require('node:crypto');
const assert = require('node:assert/strict');
const { once } = require('node:events');
const { setTimeout: wait } = require('node:timers/promises');
const app = path.resolve('FareLang/FareLang');
const output = fs.mkdtempSync(path.join(require('node:os').tmpdir(), 'fl123-'));
const dll = path.join(output, 'FareLang.dll');
const { instance, localSql, seedTransit } = require('./samples/seed-transit.cjs');
const mode = process.argv[2];
assert(process.argv.length <= 3 && [undefined, '--sample', '--serve-sample', '--full-sample', '--serve-full-sample'].includes(mode),
    'Usage: node scripts/check-sql-123.cjs [--sample | --serve-sample | --full-sample | --serve-full-sample]');
const sample = Boolean(mode);
const full = mode === '--full-sample' || mode === '--serve-full-sample';
const database = (full ? 'FareLangFullSample_' : sample ? 'FareLangSample_' : 'FareLang123_') + randomUUID().replaceAll('-', '');
// Keep the publication tests separate from both interactive sample servers.
const ports = { '--sample': 5124, '--full-sample': 5124, '--serve-sample': 5125, '--serve-full-sample': 5126 };
const baseURL = 'http://127.0.0.1:' + (ports[mode] ?? 5123);
const editor = '/Admin/FareMatrix/';
const evidence = process.env.QA_EVIDENCE || (sample ? path.join(output, 'sample-evidence') : 'docs/rev123');
const password = randomUUID();
const env = {
    ...process.env, ASPNETCORE_ENVIRONMENT: 'Development', DOTNET_ENVIRONMENT: 'Development',
    ConnectionStrings__FareLangSqlServer: 'Server=' + instance + ';Database=' + database + ';Integrated Security=true;TrustServerCertificate=true',
    Admin__Email: 'tester@example.invalid',
    FARELANG_SECRETS_DIR: ''
};
function dotnet(args, input) {
    return execFileSync('dotnet', args, { cwd: app, env, input, encoding: 'utf8', windowsHide: true });
}
const sql = localSql(database, output);
let server, browser;
async function start() {
    server = spawn('dotnet', [dll, '--urls', baseURL], { cwd: app, env, windowsHide: true, stdio: 'ignore' });
    for (let i = 0; i < 90; i++) {
        assert.equal(server.exitCode, null, 'Server exited during startup');
        if (await fetch(baseURL, {signal:AbortSignal.timeout(5000)}).then(r => r.ok, () => false)) return;
        await wait(500);
    }
    throw Error('Server unavailable');
}
async function stop() {
    if (server && server.exitCode === null) {
        const closed = once(server, 'exit');
        server.kill();
        await closed;
    }
}
async function checkSavedTrip(page) {
    await page.waitForFunction(() => !navigator.onLine &&
        !document.querySelector('#locationInput').disabled && !document.querySelector('#retryRoutes').disabled);
    await page.waitForSelector('#retryRoutes:enabled');
    assert.equal(await page.textContent('#dataStatus'), 'Offline · Fares may be outdated');
}
async function checkCoverageTrip(page, data, version) {
    const trips = data.journeys.filter(j => j.routeId === 'MJ_OSM_15094000');
    assert.equal(trips.length, 38 * 37 / 2);
    assert.equal(data.journeys.length, 157 + trips.length);
    assert(trips.every(j => j.confidence === 'Estimated' && !j.fareEligible && !j.isMatrixFare &&
        j.regularFare === null && j.discountedFare === null));
    const from = 'Sample Baclaran', to = 'Sample Sucat Exit';
    const id = name => data.stops.find(s => s.name === name)?.id;
    const route = trips.find(j => j.originId === id(from) && j.destinationId === id(to));
    assert.equal(route?.distanceKm, 13.316);
    assert(!trips.some(j => j.originId === id(to) && j.destinationId === id(from)));
    // Use only the SQL-backed stop list. The explorer has a separate bundled handoff.
    async function select() {
        if (version === 2) await page.click('#sheetToggle');
        await page.fill('#locationInput', from);
        await page.fill('#destinationInput', to);
        await page.check('#vehicleModern');
        await page.check('#passengerRegular');
        assert.equal(await page.textContent('#routeText'), from + ' → ' + to);
        assert.equal(await page.textContent('#distText'), '13.316 km');
        assert.equal(await page.textContent('#fareLabel'), 'ESTIMATED FARE');
        assert.equal(await page.textContent('#fareAmount'), '₱39.25');
        await page.check('#passengerDiscounted');
        assert.equal(await page.textContent('#fareAmount'), '₱31.50');
    }
    await select();
    await page.waitForFunction(() => Boolean(navigator.serviceWorker.controller));
    await page.mouse.move(1, 1);
    await page.focus('#fareAmount');
    await page.locator('#fareLabel').scrollIntoViewIfNeeded();
    await page.screenshot({path:path.join(evidence, 'coverage-v' + version + '.png'), animations:'disabled'});
    await page.context().setOffline(true);
    const response = await page.reload({waitUntil:'domcontentloaded'});
    assert(response.fromServiceWorker());
    await select();
    await checkSavedTrip(page);
    const live = page.waitForResponse(r => r.url() === baseURL + '/api/routes' && r.ok());
    await page.context().setOffline(false);
    assert.equal((await (await live).json()).version, version);
    await page.locator('#routeNotice').waitFor({state:'hidden'});
    assert.equal(await page.textContent('#fareAmount'), '₱31.50');
    console.log('Coverage sample v' + version, '703 forward journeys, 13.316 km, ₱39.25 / ₱31.50, offline reload and reconnect passed');
}
async function checkSampleRider(version) {
    const viewport = version === 1 ? {width:1440, height:900} : {width:390, height:844};
    const rider = await browser.newContext({baseURL, viewport});
    rider.setDefaultTimeout(30000);
    const page = await rider.newPage();
    const response = page.waitForResponse(r => r.url() === baseURL + '/api/routes');
    await page.goto('/Calculator', {waitUntil:'domcontentloaded'});
    const data = await (await response).json();
    assert.equal(data.source, 'database');
    assert.equal(data.version, version);
    if (full) {
        await checkCoverageTrip(page, data, version);
        await rider.close();
        return;
    }
    assert.equal(data.journeys.filter(j => j.routeId.startsWith('SAMPLE-')).length, 12);
    assert.equal(data.journeys.filter(j => j.routeId.startsWith('MJ_OSM_')).length, 157);
    if (viewport.width < 600) await page.click('#sheetToggle');
    const money = n => '₱' + n.toFixed(2);
    const choose = id => page.check('#' + id);
    async function trip(from, to, direction, km, traditional, modern) {
        await page.fill('#locationInput', 'Sample ' + from);
        await page.fill('#destinationInput', 'Sample ' + to);
        for (const [vehicle, fares] of [['Traditional', traditional], ['Modern', modern]]) {
            const route = 'SAMPLE-' + vehicle[0] + '-' + direction;
            const row = data.journeys.find(j => j.routeId === route &&
                j.originId === 'SAMPLE-' + from.toUpperCase() && j.destinationId === 'SAMPLE-' + to.toUpperCase());
            assert(row, 'Missing SQL journey for ' + route);
            assert.equal(row.confidence, 'Estimated');
            assert.equal(row.isMatrixFare, false);
            assert.deepEqual([row.distanceKm, row.regularFare, row.discountedFare], [km, ...fares]);
            await choose('vehicle' + vehicle);
            await choose('passengerRegular');
            assert.equal(await page.textContent('#distText'), km + ' km');
            assert.equal(await page.textContent('#fareLabel'), 'ESTIMATED FARE');
            assert.equal(await page.textContent('#fareAmount'), money(fares[0]));
            await choose('passengerDiscounted');
            assert.equal(await page.textContent('#fareAmount'), money(fares[1]));
        }
    }
    await trip('Market', 'Campus', 'OUT', 4, version === 1 ? [14, 11.25] : [18, 14.50], [17, 13.50]);
    await trip('Terminal', 'Market', 'BACK', 8, version === 1 ? [22, 17.50] : [26, 20.75], [26.50, 21.25]);
    await trip('Market', 'Terminal', 'OUT', 7, version === 1 ? [20, 16] : [24, 19.25], [24.25, 19.25]);
    await choose('vehicleTraditional');
    await choose('passengerRegular');
    console.log('Sample rider v' + version, 'prices matched, checking offline reload');
    await page.waitForFunction(() => Boolean(navigator.serviceWorker.controller));
    await page.screenshot({path: path.join(evidence, 'sample-rider-v' + version + '.png'), animations:'disabled'});
    await rider.setOffline(true);
    await checkSavedTrip(page);
    await choose('passengerDiscounted');
    assert.equal(await page.textContent('#fareAmount'), money(version === 1 ? 16 : 19.25));
    await page.reload({waitUntil:'domcontentloaded'});
    if (viewport.width < 600) await page.click('#sheetToggle');
    await page.fill('#locationInput', 'Sample Market');
    await page.fill('#destinationInput', 'Sample Terminal');
    await choose('vehicleTraditional');
    await choose('passengerRegular');
    assert.equal(await page.textContent('#fareAmount'), money(version === 1 ? 20 : 24));
    await checkSavedTrip(page);
    const refresh = page.waitForResponse(r => r.url() === baseURL + '/api/routes' && r.ok());
    await rider.setOffline(false);
    await refresh;
    await page.waitForFunction(() => document.querySelector('#dataStatus').textContent === '');
    assert(await page.isHidden('#retryRoutes'));
    await rider.close();
    console.log('Sample rider v' + version, viewport, 'both directions, fares, discounts, offline reload and reconnect passed');
}
async function run() {
    assert.equal(await fetch(baseURL).then(() => true, () => false), false, baseURL + ' in use');
    dotnet(['build', 'FareLang.csproj', '-o', output, '-p:UseAppHost=false']);
    env.Admin__PasswordHash = dotnet([dll, '--hash-admin-password'], password + '\n').trim();
    sql('CREATE DATABASE [' + database + ']', 'master');
    console.log('Isolated database', database);
    assert(dotnet([dll, '--check-database']).trim().endsWith('Database ' + database),
        'Unexpected database target. Stopped before migrations.');
    dotnet([dll, '--migrate']);
    seedTransit({app, database, output});
    sql("CREATE TABLE dbo.Check123 (Step int IDENTITY, ActionName varchar(30), Published int, Drafts int, LiveBase decimal(9,2), DraftBase decimal(9,2), Audits int);");
    function check(action, version, draft) {
        const row = sql("INSERT dbo.Check123 SELECT '" + action + "'," +
            "MAX(CASE WHEN Status=1 THEN VersionNumber ELSE 0 END), SUM(CASE WHEN Status=0 THEN 1 ELSE 0 END)," +
            "MAX(CASE WHEN Status=1 AND VersionNumber=latest THEN BaseFare ELSE 0 END),MAX(CASE WHEN Status=0 THEN BaseFare ELSE 0 END)," +
            "(SELECT COUNT(*) FROM farelang.FarePublications) FROM farelang.FareMatrixVersions v JOIN farelang.FareRules r ON v.Id=r.FareMatrixVersionEntityId CROSS JOIN (SELECT MAX(VersionNumber) latest FROM farelang.FareMatrixVersions WHERE Status=1) p WHERE JeepneyType=0;" +
            "SELECT Published,Drafts,LiveBase,ISNULL(DraftBase,0),Audits FROM dbo.Check123 WHERE Step=SCOPE_IDENTITY();");
        console.log(action, row);
        assert.deepEqual(row.split('|').map(Number), [version, Number(!!draft), version === 1 ? 14 : 18, draft, version - 1]);
    }
    await start();
    if (mode === '--serve-sample' || mode === '--serve-full-sample') {
        console.log('Local sample at', baseURL, full ? '— Sample Baclaran to Sample Sucat Exit (Modern).' :
            '— Sample Market to Sample Terminal.', 'Ctrl+C to stop.');
        if (process.stdout.isTTY) console.log('Temporary login:', env.Admin__Email, password);
        process.once('SIGINT', () => server.kill());
        await once(server, 'exit');
        return;
    }
    check('Seed', 1, 0);
    fs.mkdirSync(evidence, {recursive: true});
    const { chromium } = require('playwright-core');
    browser = await chromium.launch({channel: 'chrome'});
    if (sample) await checkSampleRider(1);
    const context = await browser.newContext({baseURL, viewport: {width:1440,height:900}});
    context.setDefaultTimeout(30000);
    context.setDefaultNavigationTimeout(60000);
    const page = await context.newPage();
    const shot = name => page.screenshot({path: evidence + '/' + name + '.png', fullPage: true});
    async function login() {
        await page.goto('/Admin/Account/Login');
        await page.fill('#Email', env.Admin__Email);
        await page.fill('#Password', password);
        await page.click('.login-submit');
        await page.waitForURL('**/Admin');
    }
    await login();
    await page.goto(editor + 'Manage');
    await page.fill('#Source', 'Local test');
    await page.fill('#ChangeNote', 'Check publication');
    await page.check('[name=confirmed]');
    const form = await page.locator('.matrix-editor-form').evaluate(f => Object.fromEntries(new FormData(f)));
    const post = async (action, changes, status) => {
        const response = await page.evaluate(async ({action, data}) => {
            const result = await fetch('/Admin/FareMatrix/' + action, {method:'POST', body:new URLSearchParams(data)});
            return result.status;
        }, {action, data:{...form, ...changes}});
        assert.equal(response, status, action);
    };
    const revision = () => page.evaluate(async () => (await (await fetch('/Admin/FareMatrix', {headers:{Accept:'application/json'}})).json()).revision);
    await post('Save', {TraditionalBaseFare:'15'}, 200);
    check('Insert', 1, 15);
    const old = await revision();
    await post('Save', {Revision:old, TraditionalBaseFare:'16'}, 200);
    check('Update', 1, 16);
    await post('Discard', {Revision:old}, 409);
    check('Stale discard', 1, 16);
    await post('Discard', {Revision:await revision()}, 200);
    check('Discard', 1, 0);
    async function submit(amount) {
        return Promise.all([page.waitForResponse(r => r.url().endsWith('/SaveChanges')),
            page.locator('.matrix-editor-form').evaluate((f, amount) => {
                f.elements.TraditionalBaseFare.value = amount;
                f.noValidate = true;
                f.requestSubmit();
            }, amount)]).then(([r]) => r.status());
    }
    assert.equal(await submit('0'), 200);
    await page.waitForSelector('.validation-summary-errors');
    await shot('invalid');
    check('Invalid', 1, 0);
    await page.check('[name=confirmed]');
    const stale = await page.context().newPage();
    await stale.goto(baseURL + editor + 'Manage');
    await stale.fill('#ChangeNote','Older tab');
    await stale.check('[name=confirmed]');
    await page.fill('#TraditionalBaseFare','18');
    await page.click('button[type=submit].matrix-editor-primary');
    await page.waitForSelector('.alert-success');
    await shot('saved');
    check('Publish', 2, 0);
    const [conflict] = await Promise.all([stale.waitForResponse(r => r.url().endsWith('/SaveChanges')),
        stale.click('button[type=submit].matrix-editor-primary')]);
    assert.equal(conflict.status(), 409);
    await stale.getByText('Reload latest rates').waitFor();
    await stale.screenshot({path: evidence + '/conflict.png'});
    check('Stale save', 2, 0);
    await stop();
    await start();
    check('Restart', 2, 0);
    if (sample) await checkSampleRider(2);
    await page.goto('/FareMatrix/Traditional');
    assert.match(await page.innerText('body'), /Matrix version 2/);
    assert.match(await page.innerText('tbody tr:first-child'), /18\.00/);
    await shot('guide');
    await page.setViewportSize({width:390,height:844});
    await page.goto('/Calculator', {waitUntil:'domcontentloaded'});
    await page.click('#sheetToggle');
    await page.fill('#locationInput', 'Seaside Boulevard');
    await page.fill('#destinationInput', 'Manila Tytana College');
    assert.equal(await page.innerText('#distText'), '0.407 km');
    assert.equal(await page.innerText('#fareAmount'), '₱18.00');
    assert.equal(await page.locator('#distanceDialog, #openDistance').count(), 0);
    await shot('calculator');
    await page.goto(editor + 'Manage');
    if (page.url().includes('/Account/Login')) {
        await login();
        await page.goto(editor + 'Manage');
    }
    form.__RequestVerificationToken = await page.inputValue('.matrix-editor-form [name=__RequestVerificationToken]');
    await post('Restore', {versionNumber:'1', EffectiveDate:'2099-01-01', note:'Restore original'}, 200);
    check('Restore v1', 2, 14);
    await page.reload();
    assert.equal(await page.inputValue('#TraditionalBaseFare') * 1, 14);
    await page.evaluate(() => window.scrollTo({top: document.body.scrollHeight, behavior: 'instant'}));
    const saveBox = await page.locator('.matrix-editor-primary').boundingBox();
    const tabs = await page.locator('.mobile-tabs').boundingBox();
    assert(saveBox.y + saveBox.height < tabs.y, 'Mobile tabs cover the Save changes button');
    await page.screenshot({path: evidence + '/restored.png'});
    fs.writeFileSync(evidence + '/results.txt', 'Step|Action|Published|Drafts|LiveBase|DraftBase|Audits\n' + sql('SELECT * FROM dbo.Check123 ORDER BY Step') + '\n');
    console.log('Checks passed. Evidence:', evidence);
}
run().catch(e => {console.error(e.message, e.stdout?.slice(-400) ?? "");process.exitCode=1;}).finally(async () => {
    await browser?.close();
    await stop();
});
