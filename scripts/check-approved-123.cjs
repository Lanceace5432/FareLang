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
const instance = '(localdb)\\MSSQLLocalDB';

function localSql(database, output) {
    return function sql(query, target = database) {
        const file = path.join(output, 'check.sql');
        fs.writeFileSync(file, 'SET NOCOUNT ON;\n' + query);
        // Allow a slow LocalDB login without retrying a batch that may contain writes.
        return execFileSync('sqlcmd', ['-S', instance, '-E', '-l', '60', '-d', target, '-b', '-x', '-I', '-W', '-h', '-1',
            '-s', '|', '-f', '65001', '-i', file], { encoding: 'utf8', windowsHide: true }).trim();
    };
}

const database = 'FareLang123_' + randomUUID().replaceAll('-', '');
const baseURL = 'http://127.0.0.1:5123';
const editor = '/Admin/FareMatrix/';
const evidence = path.join(output, 'evidence');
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
function restore() {
    assert.equal(process.argv.length, 3, 'Provide the path to the frozen #99 backup');
    const backup = path.resolve(process.argv[2]);
    const digest = require('node:crypto').createHash('sha256').update(fs.readFileSync(backup)).digest('hex');
    assert.equal(digest, '62b48c47e481a1fc8c6368d83da42d74c37d1d68f0eac98de8f427dfea0716a0', 'Expected frozen #99 backup');
    const literal = file => "N'" + file.replaceAll("'", "''") + "'";
    sql("RESTORE DATABASE [" + database + "] FROM DISK=" + literal(backup) +
        " WITH CHECKSUM, MOVE 'FareLang99_Frozen' TO " + literal(path.join(output, database + '.mdf')) +
        ", MOVE 'FareLang99_Frozen_log' TO " + literal(path.join(output, database + '.ldf')), 'master');
    console.log('Isolated database', database);
    assert(dotnet([dll, '--check-database']).trim().endsWith('Database ' + database));
    assert.equal(sql('SELECT COUNT(*), MAX(VersionNumber), MAX(Status) FROM farelang.FareMatrixVersions'), '1|1|1');
    const coverage = sql(fs.readFileSync(path.join(__dirname, 'approved-123.sql'), 'utf8'));
    console.log(coverage);
    assert.deepEqual(coverage.split(/\r?\n/), ['65|65|1152|1642|26|0', '38|0']);
    sql('ALTER DATABASE [' + database + '] SET READ_WRITE', 'master');
    return coverage;
}

async function rider(version) {
    const viewport = version === 1 ? {width:1440,height:900} : {width:390,height:844};
    const context = await browser.newContext({baseURL, viewport});
    const page = await context.newPage();
    const response = page.waitForResponse(r => r.url() === baseURL + '/api/routes');
    await page.goto('/Calculator', {waitUntil:'domcontentloaded'});
    const data = await (await response).json();
    assert.equal(data.source, 'database');
    assert.equal(data.version, version);
    assert.equal(data.journeys.length, 157);
    assert(data.journeys.every(j => !j.fareEligible && !j.isMatrixFare &&
        j.regularFare === null && j.discountedFare === null && j.routeId !== 'MJ_OSM_15094000'));
    if (version === 2) await page.click('#sheetToggle');
    await page.check('#vehicleModern');
    assert.deepEqual(data.modernMapRates, {baseCents:1700, extraCents:240});
    for (const [route, from, to, count] of [
        ['MJ_OSM_9279677', 'Plaza Lawton', 'PITX (arrival)', 14],
        ['MJ_OSM_9279638', 'PITX (departure)', 'Plaza Lawton', 12]
    ]) {
        const ids = sql("SELECT stop_id FROM farelang.reviewed_route_stops WHERE route_id='" + route +
            "' ORDER BY stop_sequence").split(/\r?\n/);
        assert.equal(ids.length, count);
        assert.deepEqual(data.paths[route].stopIds, ids);
        const trip = data.journeys.find(j => j.routeId === route && j.originId === ids[0] && j.destinationId === ids.at(-1));
        const km = trip.mapEstimate.distanceKm;
        await page.fill('#locationInput', from);
        await page.fill('#destinationInput', to);
        assert.equal(await page.textContent('#routeText'), from + ' → ' + to);
        assert.equal(await page.textContent('#distText'), km + ' km');
        assert.equal(await page.textContent('#fareLabel'), 'ESTIMATED FARE');
        const cost = 1700000 + Math.max(0, Math.round(km * 1000) - 4000) * 240;
        for (const [type, percent] of [['Regular',100], ['Discounted',80]]) {
            await page.check('#passenger' + type);
            const fare = '₱' + (Math.round(cost * percent / 2500000) / 4).toFixed(2);
            assert.equal(await page.textContent('#fareAmount'), fare);
            console.log(version, route, km, type, fare);
        }
    }
    await page.mouse.move(1, 1);
    await page.focus('#fareAmount');
    await page.locator('#fareLabel').scrollIntoViewIfNeeded();
    await page.screenshot({path:path.join(evidence, 'return-v' + version + '.png'), animations:'disabled'});
    await context.close();
}

async function run() {
    assert.equal(await fetch(baseURL).then(() => true, () => false), false, baseURL + ' in use');
    dotnet(['build', 'FareLang.csproj', '-o', output, '-p:UseAppHost=false']);
    env.Admin__PasswordHash = dotnet([dll, '--hash-admin-password'], password + '\n').trim();
    const coverage = restore();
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
    check('Baseline', 1, 0);
    fs.mkdirSync(evidence, {recursive: true});
    const { chromium } = require('playwright-core');
    browser = await chromium.launch({channel: 'chrome'});
    await rider(1);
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
    await rider(2);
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
    assert.equal(sql(fs.readFileSync(path.join(__dirname, 'approved-123.sql'), 'utf8')), coverage);
    const history = sql(fs.readFileSync(path.join(__dirname, 'verify-approved-123.sql'), 'utf8'));
    assert.deepEqual(history.split(/\r?\n/).slice(-3), ['1|Published|14.00|0', '2|Published|18.00|1', '3|Draft|14.00|0']);
    fs.writeFileSync(path.join(evidence, 'results.txt'), [
        'Routes|Trips|Stops|Visits|VisibleVisits|Eligible',
        coverage.split(/\r?\n/)[0],
        '15094000 ImportedVisits|VisibleVisits',
        coverage.split(/\r?\n/)[1],
        'Step|Action|Published|Drafts|LiveBase|DraftBase|Audits',
        ...history.split(/\r?\n/).slice(0, 10),
        'Version|State|Traditional|AuditRows',
        ...history.split(/\r?\n/).slice(10)
    ].join('\n') + '\n');
    console.log('Checks passed. Evidence:', evidence);
}
run().catch(e => {console.error(e.stack, e.stdout?.slice(-400) ?? "");process.exitCode=1;}).finally(async () => {
    await browser?.close();
    await stop();
});
