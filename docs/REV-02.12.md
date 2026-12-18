# REV-02.12 - SQL Server independence and persistence (#121)

**Pending live verification.** Wait for #99, #120, #101, #102 and #103 evidence as applicable. Use the final reviewed application revision. Record the integrated commit before starting.

## Controlled setup

1. After the approved target matches the nine tables and two views, have the DBA prepare a separate private copy named FareLang99_Acceptance on .\SQLEXPRESS. Confirm the copy matches before any CRUD action. Never edit the verified source or transfer target. Use a dedicated app identity with only the necessary application grants, no DDL and no access to the transfer target. Keep a separate independent SSMS reader.
2. Use an isolated client without access to PostgreSQL or hosted backend services. Leave shared services unchanged. Use a new local Windows profile without user secrets for Supabase, a fresh PowerShell process and a fresh browser profile. Provide only authorized local Admin:Email and Admin:PasswordHash settings through private configuration for application sign-in. No plaintext passwords or screenshots containing account details. Use a trusted local HTTPS developer certificate.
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

From a second Windows PowerShell 5.1 terminal in the repository docs directory run

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Check-121.ps1
```

## Evidence before publication

- Require a fresh uncached 200 response from /api/routes, database source, published version 1 effective 2026-09-28, 25 pilot stops, two paths and 157 forward journeys (91 and 66). The script rejects demo fallback, fare eligibility and non-null approved distances or prices. An optional mapEstimate is separate. Confirm the departure and arrival order in both directions against the approved reference. The API is a pilot projection, not all 65 routes.
- In SSMS on the acceptance copy use the local shared-memory endpoint and read-only verifier from #103. Run docs/Acceptance-103.sql from that change. Initial version 1 must have two distinct rules, 31.00 combined base and 4.40 combined rate, no publication entry, zero orphan counts and 26 withheld visits. Record only aggregates. Correlate the app session with the exact database using the SQL Server connection report or a DBA-observed FareLang121 session during a request. Do not grant server monitoring privileges to the app.
- In the quote form, Version 1 at 7 km gives Modern regular 24.25 and Student 19.25, Traditional regular 20.00 and Student 16.00. Compare matrix, quote and correct rounding. Test route lookup with optional external map requests blocked via browser developer tools. Record any remote tile provider, links or optional resources. Inspect server configuration too. No hosted API may supply core business data.
- Confirm /Admin requires sign-in. Check invalid sign-in leaves no session, then sign in privately. Create a draft with two rules and a distinctive approved test change. Query the copy independently and record the revision presence and sums. Stop the backend, close the browser, restart it with only the same local SQL settings and repeat the uncached check. Verify the draft persists, the public price stays unchanged and the editor reopens the saved values.
- From two separate sessions save an edit in one and reject stale update/discard in the other. Confirm no partial child updates. Discard, verify both children are gone and verify repeat discard leaves published rows intact. Create another test draft, publish according to the approved effective-date workflow, verify one associated publication and preserve the legacy audit gap. Observe the expected effective version across restart. Use the version-1 API assertion only before the new version takes effect. Confirm the published row cannot be discarded. Run Acceptance-103.sql after each change.
- Negative control before publication: stop the app, use a fresh process with the same SQL Server settings except a DBA-confirmed nonexistent database and a login without database-creation rights. Do not supply any migration flags. Expect database check failure. If the backend starts, require a fresh route request to fail closed with no demo response and no cached page. Restore the original process-only settings. No deliberate outages or changes to shared instances.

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
