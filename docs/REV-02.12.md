# REV-02.12 · Local SQL Server operation

[Issue #121](https://github.com/Lanceace5432/FareLang/issues/121) · [REV-02](https://github.com/Lanceace5432/FareLang/issues/89) · [Coverage](REV-02.11.md) · [Independent comparison and persistence](REV-02.08.md)

**The local application passed the SQL-only checks.** The [#99 destination](REV-02.04.md) is a frozen local SQL Server database. The [launcher](../scripts/Start-Local.ps1) opens a separate local application copy. Keep the test publication below out of both databases.

## Recorded results

The 18 December 2026 run used the Release backend at `97427b7` on a third, independently verified restore in a dedicated LocalDB instance. The production environment excluded development user secrets. The process received a local SQL connection and temporary local administrator settings, with no PostgreSQL configuration, Supabase credentials or external secrets directory. The app login had no server administration, database creation, schema creation or transit update rights. The SQL session matched the server process ID, login, application name and expected database.

| Check | Result |
|---|---|
| Missing database, 15:54 UTC | The connection check exited 1. Both `/api/routes` and `/api/fares` returned 503 with `no-store`. No fallback data appeared. |
| Before edits | Uncached 200 for `/api/routes`, source `database`, v1 effective 2026-09-28. Both paths matched the [ordered pilot](../FareLang/FareLang/Data/PilotMap.json). The 25 stops produced exactly 91 + 66 forward journeys. All 157 withheld verified distance and price. |
| Browser | Clean Chrome contexts with service workers disabled and external requests blocked showed 11.997 km outbound and 11.473 km inbound as estimates. Both vehicle types matched the 7 km calculator and guide prices. |
| Sign-in | Anonymous access redirected to login. A wrong password left the dashboard protected. Local sign-in succeeded. Restart invalidated prior tickets and a fresh sign-in worked. |
| Draft restart | The editor returned the same two rules, timestamps and revision. Both matrices, all routes and all v1 quotes remained unchanged. |
| Publication restart, 15:59 UTC | v2 effective 2026-12-18, no draft, one new audit. All 157 route pairs retained their order and eligibility. The SQL report matched the pre-restart publication exactly. |

### 7 km fares in pesos

The checks compared both public matrix rows and four anti-forgery protected JSON quotes per stage. They verified vehicle, passenger, distance, matrix version, effective date, regular amount, discount percentage and amount, and final price.

| Version | Modern regular | Modern student | Traditional regular | Traditional student |
|---|---:|---:|---:|---:|
| v1 before edits and after draft restart | 24.25 | 19.25 | 20.00 | 16.00 |
| v2 after publication on the test instance | 29.00 | 23.25 | 24.00 | 19.25 |

## Repeat without an import

1. Follow the [#103 isolation procedure](REV-02.08.md#repeat-on-an-isolated-copy). Start with an independently verified restore of v1. Use the full backend, local HTTPS and a dedicated restricted login. Set the SQL connection and temporary admin email and hash privately for this process only. Keep the Frontend profile, sample seeding, hosted credentials and `FARELANG_SECRETS_DIR` out of the run. Run `--check-database` and correlate the actual app session through an independent operator.
2. For the negative control, use the same restricted login and a confirmed absent catalog in a fresh process. Require connection failure and both 503 responses above. Restore the correct process settings before continuing.
3. From the repository root run the following Windows PowerShell 5.1 checks against the dedicated test origin **before edits** and again after restarting with the draft. Use fresh browser storage at every restart.

```powershell
$origin = Read-Host 'Test HTTPS origin including the local port'
powershell.exe -NoProfile -File .\docs\Check-121.ps1 -Origin $origin
if ($LASTEXITCODE) { throw 'Pilot check failed' }
powershell.exe -NoProfile -File .\docs\Check-121Quotes.ps1 -Origin $origin
if ($LASTEXITCODE) { throw 'Quote check failed' }
```

4. Follow the [SQL checkpoints](REV-02.08.md#recorded-persistence-checks). Use Chrome for the calculator and login. For draft-only operations use an authenticated MVC client with the session cookie and a fresh anti-forgery token. Read `/Admin/FareMatrix` with `Accept: application/json`. POST the two bases, two rates, effective date, source and change note to `/Admin/FareMatrix/Save`. Omit the revision on create and include it on edit. Submit the revision to `Discard` or `Publish`, with `confirmed=true` for publication. The Manage form combines save and publication. Use two independent sessions for the stale edit.
5. Restart after publishing the test rates, sign in again and repeat the checks with the actual effective date. Require the v2 row above.

```powershell
$date = Read-Host 'Effective date of test v2 (yyyy-MM-dd)'
powershell.exe -NoProfile -File .\docs\Check-121.ps1 -Origin $origin -ExpectedVersion 2 -ExpectedEffectiveDate $date
if ($LASTEXITCODE) { throw 'Published pilot check failed' }
powershell.exe -NoProfile -File .\docs\Check-121Quotes.ps1 -Origin $origin -PublishedEffectiveDate $date
if ($LASTEXITCODE) { throw 'Published quotes failed' }
```

## Network and regression checks

The browser run exposed an automatic OpenStreetMap request. This change makes street tiles opt-in under **Layers → Street map (online)**. Leaflet, fonts, stop markers, pilot lines and the bundled mapped-trip files load locally. SQL supplies the pilot and effective rates. The 65-trip explorer also uses bundled geometry, so its presence alone cannot prove SQL coverage. External links include the LTFRB form, guide PDFs, news and map credits. They are optional. The app requires no hosted database or transfer package at runtime.

On `3230c91`, Chrome 159 passed the public checks at 1366 × 900 and in Pixel 7 emulation at 412 × 839 against a separate read-only v1 restore. The default view made zero tile requests. Enabling the layer triggered tile requests, which the test intercepted. Turning it off left the fare unchanged. Both profiles passed offline reload, the stale-data warning and reconnection with the selected route intact.

Run the browser check against a read-only v1 test server with Chrome and Playwright Core. The two PowerShell replay scripts need no running application.

```powershell
node scripts/check-public-site.cjs $origin
powershell.exe -NoProfile -File .\docs\Test-121.ps1
powershell.exe -NoProfile -File .\docs\Test-121Quotes.ps1
```

The Release build had zero warnings and errors. All 369 standard .NET tests, six explicit SQL Server tests and 42 JavaScript tests passed. The PowerShell checks rejected 16 route faults, stale v1 after publication, 19 invalid v1 quote responses and 20 invalid v2 responses.

For [REV-04](https://github.com/Lanceace5432/FareLang/issues/91), the [NUnit SQL restart tests](../FareLang/FareLang.Tests/SqlServerRestartTests.cs) exercise fresh application hosts against disposable synthetic databases. See the [test commands](../README.md#run-the-tests), [draft tests](../FareLang/FareLang.Tests/DraftChangeNUnitTests.cs) and [fare workflow evidence](REV-04.05.md) for success, validation, missing records and conflicts.
