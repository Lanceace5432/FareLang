// Run from the repository root after integrating #157. Requires Chrome and SQL Server LocalDB.
const { chromium } = require('playwright-core');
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
const database = 'FareLang123_' + randomUUID().replaceAll('-', '');
const baseURL = 'http://127.0.0.1:5123';
const editor = '/Admin/FareMatrix/';
const evidence = 'docs/rev123';
const password = randomUUID();
const env = {
    ...process.env, ASPNETCORE_ENVIRONMENT: 'Development', DOTNET_ENVIRONMENT: 'Development',
    ConnectionStrings__FareLangSqlServer: 'Server=' + instance + ';Database=' + database + ';Integrated Security=true;TrustServerCertificate=true',
    Admin__Email: 'tester@example.invalid'
};
delete env.FARELANG_SECRETS_DIR;
function dotnet(args, input) {
    return execFileSync('dotnet', args, { cwd: app, env, input, encoding: 'utf8', windowsHide: true });
}
function sql(query, target = database) {
    const file = path.join(output, 'check.sql');
    fs.writeFileSync(file, 'SET NOCOUNT ON;\n' + query);
    return execFileSync('sqlcmd', ['-S', instance, '-E', '-d', target, '-b', '-I', '-W', '-h', '-1',
        '-s', '|', '-f', '65001', '-i', file], { encoding: 'utf8', windowsHide: true }).trim();
}
let server, browser;
async function start() {
    server = spawn('dotnet', [dll, '--urls', baseURL], { cwd: app, env, windowsHide: true, stdio: 'ignore' });
    for (let i = 0; i < 90; i++) {
        assert.equal(server.exitCode, null, 'Server exited during startup');
        if (await fetch(baseURL).then(r => r.ok, () => false)) return;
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
async function run() {
    assert.equal(await fetch(baseURL).then(() => true, () => false), false, 'Port 5123 in use');
    fs.mkdirSync(evidence, {recursive: true});
    dotnet(['build', 'FareLang.csproj', '-o', output, '-p:UseAppHost=false']);
    env.Admin__PasswordHash = dotnet([dll, '--hash-admin-password'], password + '\n').trim();
    sql('CREATE DATABASE [' + database + ']', 'master');
    console.log('Isolated database', database);
    dotnet([dll, '--migrate']);
    const pilot = fs.readFileSync(path.join(app, 'Data/PilotMap.json'), 'utf8').replaceAll("'", "''");
    sql("DECLARE @map nvarchar(max)=N'" + pilot + "';\n" + [
        "SELECT t.routeId,t.tripId,CONVERT(int,j.[key])+1 seq,s.id,s.name,s.lat,s.lng INTO #visits",
        "FROM OPENJSON(@map,'$.trips') WITH(routeId nvarchar(200),tripId nvarchar(200),stops nvarchar(max) AS JSON) t",
        "CROSS APPLY OPENJSON(t.stops) j CROSS APPLY OPENJSON(j.value) WITH(id nvarchar(200),name nvarchar(max),lat float,lng float) s;",
        "INSERT farelang.Routes(route_id,route_long_name) SELECT DISTINCT routeId,'Pilot' FROM #visits;",
        "INSERT farelang.Trips(trip_id,route_id) SELECT DISTINCT tripId,routeId FROM #visits;",
        "INSERT farelang.Stops(stop_id,stop_name,stop_lat,stop_lon) SELECT DISTINCT id,name,lat,lng FROM #visits;",
        "INSERT farelang.StopTimes(trip_id,stop_sequence,stop_id) SELECT tripId,seq,id FROM #visits;",
        "CREATE TABLE dbo.Check123 (Step int IDENTITY, ActionName varchar(30), Published int, Drafts int, LiveBase decimal(9,2), DraftBase decimal(9,2), Audits int);"
    ].join('\n'));
    function check(action, version, draft) {
        const row = sql("INSERT dbo.Check123 SELECT '" + action + "'," +
            "MAX(CASE WHEN Status=1 THEN VersionNumber ELSE 0 END), SUM(CASE WHEN Status=0 THEN 1 ELSE 0 END)," +
            "MAX(CASE WHEN Status=1 AND VersionNumber=latest THEN BaseFare ELSE 0 END),MAX(CASE WHEN Status=0 THEN BaseFare ELSE 0 END)," +
            "(SELECT COUNT(*) FROM farelang.FarePublications) FROM farelang.FareMatrixVersions v JOIN farelang.FareRules r ON v.Id=r.FareMatrixVersionEntityId CROSS JOIN (SELECT MAX(VersionNumber) latest FROM farelang.FareMatrixVersions WHERE Status=1) p WHERE JeepneyType=0;" +
            "SELECT Published,Drafts,LiveBase,ISNULL(DraftBase,0),Audits FROM dbo.Check123 WHERE Step=SCOPE_IDENTITY();");
        console.log(action, row);
        assert.deepEqual(row.split('|').map(Number), [version, Number(!!draft), version === 1 ? 14 : 18, draft, version - 1]);
    }
    check('Seed', 1, 0);
    await start();
    browser = await chromium.launch({channel: 'chrome'});
    const context = await browser.newContext({baseURL, viewport: {width:1440,height:900}});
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
    await page.goto('/FareMatrix/Traditional');
    assert.match(await page.innerText('body'), /Matrix version 2/);
    assert.match(await page.innerText('tbody tr:first-child'), /18\.00/);
    await shot('guide');
    await page.setViewportSize({width:390,height:844});
    await page.goto('/Calculator', {waitUntil:'domcontentloaded'});
    await page.click('#sheetToggle');
    await page.click('#openDistance');
    await page.fill('#distanceKm','4');
    assert.match(await page.innerText('#distanceTotal'), /18\.00/);
    assert.match(await page.innerText('#distanceVersion'), /v2/);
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
}
run().catch(e => {console.error(e.message, e.stdout?.slice(-400) ?? "");process.exitCode=1;}).finally(async () => {
    await browser?.close();
    await stop();
});
