# REV-02.12 - SQL Server independence and persistence (#121)

**Pending live verification.** Ace leads the SQL-only checks with Rhea and Adelaine. Start after #99 and #120 and the independent #103 baseline comparison. Record the integrated commit, confirm #100–102 are present and coordinate the v1 checks with #103 before creating or editing a draft.

## Controlled setup

1. After the approved target matches the nine tables and two views, have the DBA prepare a separate private copy named FareLang99_Acceptance on .\SQLEXPRESS. Confirm the copy matches before any CRUD action. Never edit the verified source or transfer target. Use a dedicated app identity with only the necessary application grants, no DDL and no access to the transfer target. Keep a separate independent SSMS reader.
2. Use an isolated client without access to PostgreSQL or hosted backend services. Leave shared services unchanged. Use a new local Windows profile without user secrets for Supabase, a fresh PowerShell process and a fresh browser profile. Provide only authorized local Admin:Email and Admin:PasswordHash settings through private configuration for application sign-in. No plaintext passwords or screenshots containing account details. Use a trusted local HTTPS developer certificate. Use a clean browser profile for **each** restart and negative control. Closing a tab can leave saved routes and service worker data available.
3. Use the backend from a reviewed build. Rely on no hosted services. Do not run migrations, seed, switch to Frontend, change shared appsettings, disable TLS checks or modify firewall rules. Verify the resolved server and database before continuing. In the application checkout:

```powershell
if (Get-ChildItem Env: | Where-Object Name -match '^(PG|SUPABASE|FARELANG_|ConnectionStrings__|SQLCONNSTR_|CUSTOMCONNSTR_)') { throw 'Use a clean client process' }
$env:ConnectionStrings__FareLangSqlServer='Server=.\SQLEXPRESS;Database=FareLang99_Acceptance;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Application Name=FareLang121'
dotnet build FareLang/FareLang -m:1
if($LASTEXITCODE){throw 'Build failed'}
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --check-database
if($LASTEXITCODE){throw 'Stop before app startup'}
```

Confirm the local instance and exact acceptance name. Then start the backend in that window:

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --urls https://localhost:7044
```

From a second Windows PowerShell 5.1 terminal in the repository docs directory run the [pilot response check](Check-121.ps1) and the [v1 quote check](Check-121Quotes.ps1). Keep the reviewed application and scripts in the same checkout.

```powershell
powershell.exe -NoProfile -File .\Check-121.ps1
if ($LASTEXITCODE) { throw 'Pilot check failed' }
powershell.exe -NoProfile -File .\Check-121Quotes.ps1
if ($LASTEXITCODE) { throw 'Quote check failed' }
```

Use the integrated #157 calculator and the quote controller with `Cache-Control: no-store` on its JSON responses. The checker gets a fresh anonymous token and cookie from `/Calculator`, confirms the database profile, reads both public matrices and posts four calculations to `/FareQuote/Calculate`. It requires HTTP 200 and `no-store` on every response. It accepts LTFRB and App-published guide labels and checks each 7 km row against v1 effective September 28, 2026. Repeat both checks after restarting with an unpublished draft. Keep the browser and SQL session checks below.

## Evidence before publication

- Require a fresh uncached 200 response from /api/routes, database source, published version 1 effective 2026-09-28, 25 pilot stops, two paths and 157 forward journeys (91 and 66). The script rejects demo fallback, fare eligibility and non-null approved distances or prices. An optional mapEstimate is separate. The check compares each path with the ordered stop IDs in [the application pilot](../FareLang/FareLang/Data/PilotMap.json) and consumes each expected forward pair exactly once. It rejects missing or repeated IDs, missing paths and reversed journeys. Independently compare stop order with the approved source in #103. The API is a pilot projection, not all 65 routes.
- In SSMS on the acceptance copy use the local shared-memory endpoint and read-only verifier from #103. Run docs/Acceptance-103.sql from that change. Initial version 1 must have two distinct rules, 31.00 combined base and 4.40 combined rate, no publication entry, zero orphan counts and 26 withheld visits. Compare the per-vehicle values and revision hashes from #166 as well. Record only redacted aggregates. Correlate the app session with the exact database using the SQL Server connection report or a DBA-observed FareLang121 session during a request. Do not grant server monitoring privileges to the app.
- In **Calculator → Enter distance**, compare the v1 prices at 7 km with the matrices and JSON quotes. Expect Modern regular 24.25 and Student 19.25, Traditional regular 20.00 and Student 16.00. Verify the JSON vehicle, passenger, distance, discount percentage, discount amount and final fare.
- Confirm /Admin requires sign-in. Check invalid sign-in leaves no session, then sign in privately. Create a draft with two rules and a distinctive approved test change. Query the copy independently and record the revision fingerprint, timestamps and per-vehicle rates. Stop the backend, close the browser, restart it with only the same local SQL settings and repeat the uncached check. Sign in again because the server ticket store is in memory. Verify the draft persists, the public price stays unchanged and the editor reopens the saved values.
- From two separate sessions save an edit in one and reject stale update/discard in the other. Confirm no partial child updates. Discard, verify both children are gone and verify repeat discard leaves published rows intact. Create another test draft, publish according to the approved effective-date workflow, verify one associated publication and preserve the legacy audit gap. Observe the expected effective version across restart. Use the version-1 API assertion only before the new version takes effect. Confirm the published row cannot be discarded. Run Acceptance-103.sql after each change.
- Negative control before publication: stop the app, use a fresh process with the same SQL Server settings except a DBA-confirmed nonexistent database and a login without database-creation rights. Do not supply any migration flags. Expect database check failure. If the backend starts, request `/api/routes` directly without `currentFareVersion`. Require HTTP 503 and no demo or saved response. A 204 cannot establish a fresh read. Restore the original process-only settings. No deliberate outages or changes to shared instances.

## Frontend and dependency checks

- The Manage form posts to `SaveChanges` and publishes on confirmation. Use an authenticated MVC client with fresh anti-forgery tokens for draft-only `Save`, `Discard` and `Restore` checks if those controls are missing. Distinguish HTTP test results from actions completed in the browser.
- Inspect the browser Network panel and server configuration. On `a12ff18`, Leaflet, fonts and coverage files are local. OpenStreetMap serves optional map tiles. Fare guide PDFs, route sources and news links open external sites. Block external requests and repeat route lookup, quotes and admin workflows. Record any loss of functionality and confirm core reads and writes use local SQL Server.

## Local regression evidence

From the docs directory, run `powershell.exe -NoProfile -File .\Test-121Quotes.ps1` to replay the calculator, matrices and JSON responses offline. The test checks all four quotes and rejects demo data, a missing token, caching, redirects, malformed responses and changes to the expected fields. For a disposable development fixture, `Check-121Quotes.ps1 -Origin http://127.0.0.1:5123` selects a loopback port. Use the default HTTPS endpoint for acceptance.

On the `df5079e` migration, a disposable LocalDB database with fares and no transit data returned HTTP 503 through TestServer. A fresh host with the repository pilot fixture returned 200 with no-store, 25 stops and 157 journeys. The 7 km quote service results matched the four expected fares above.

Windows PowerShell 5.1 replayed that response with the request replaced by a local fixture. The valid response passed. Each independent mutation failed the updated check. Repeat with a duplicate stop, duplicate journey, reversed pair, missing origin, null path, reversed path order, malformed date, demo source, missing no-store directive or non-null public fare. This local regression does not verify the actual transfer, browser, named SQL instance, network isolation or missing-database control.

## Sign-off record

Record revision, time, fresh-session identifier, SQL profile evidence, counts and differences, before/after report hashes, pilot direction counts, quote outputs, admin access result, draft/publish persistence, negative control, optional dependency list and reviewer. Redact credentials, private fields and local machine names. Retain the independent reports outside Git. Any unexplained difference blocks cutover.

## Evidence still required

Attach the redacted #103 comparison for 2,953 physical rows and two 26-row views. Record the 87,853 excluded rows separately. Require zero unexpected key, order, timestamp, amount or publication differences. No cutover recommendation until all checks below have evidence.

| Check | Result |
|---|---|
| Final build and local SQL connection correlation | Pending |
| Cold route request, both directions and fare quotes | Pending |
| Sign-in, draft editing, restart and publication | Pending |
| Missing database control and external resource audit | Pending |
