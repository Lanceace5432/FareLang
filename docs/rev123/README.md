# SQL Server workflow check for #123

Tested against the single editor in [PR #157](https://github.com/Lanceace5432/FareLang/pull/157) on Windows with Chrome, SQL Server LocalDB and the two directions in PilotMap.json. Prices are test values. The approved transit import is still pending under #120.

## Repeat the check

Use a checkout containing #157 and this script, .NET 10, Node.js 22 or later, Chrome, sqlcmd and a running MSSQLLocalDB instance. Leave port 5123 free. Run these commands in PowerShell from the repository root.

~~~powershell
npm install --prefix "$env:TEMP/fl123-tools" playwright-core
$env:NODE_PATH = "$env:TEMP/fl123-tools/node_modules"
node scripts/check-sql-123.cjs
~~~

The script creates a unique local database with a FareLang123_ prefix and an ephemeral test administrator. It starts the Development profile, signs in, and submits authenticated requests from Chrome for the backend draft operations. The public editor has one Save changes form. The script uses that form for publication, validation and stale edits. It stops the test server and leaves the database available for inspection. Select the printed database in SSMS and run [verify.sql](verify.sql). The first result shows snapshots collected after each operation. The second reads the final versions, rates and publication count directly from the application tables. Remove the disposable database after review.

## Results for #114 and #115

| Step | Observed result |
| --- | --- |
| Insert, edit, stale discard, discard | The draft changed from ₱15 to ₱16. The older revision returned 409. Discard with the current revision removed the draft. Version 1 stayed at ₱14. |
| [Invalid input](invalid.png) | A zero base fare produced a field error. No draft or publication was written. |
| [Save changes](saved.png) and [stale tab](conflict.png) | Publishing ₱18 created version 2 and one audit record. The older tab returned 409 with a reload link. |
| Restart | The [desktop guide](guide.png) and [mobile calculator](calculator.png) both showed version 2 and ₱18. |
| [Restore](restored.png) | Version 1's ₱14 rate returned as a new draft. The effective rate stayed at ₱18. |

The SSMS captures show [all ten checkpoints](ssms-checkpoints.jpg) and [the final version and audit rows](ssms-versions.jpg). A zero in DraftBase means no draft exists when Drafts is zero.

See the [SQL results](results.txt). Desktop checks used 1440 × 900 and mobile checks used 390 × 844. The script uses a synthetic account and excludes publisher identity, passwords, tokens and connection details from the evidence.

## Approved-import evidence still needed

The ten SQL checkpoint rows were reproduced on #157 at fab7a7f. The original pilot captures above remain labeled as pilot evidence.

1. Wait for the single transfer under #99 and #120. Coordinate with #103 and #121 so the v1 comparison finishes before any test publication. Use a separate approved acceptance copy for browser writes. Do not run the pilot seeder against the transferred database.
2. Select the acceptance copy in SSMS and run [verify-coverage.sql](verify-coverage.sql). It reads only counts, public route and trip IDs, stop names and visit totals. The approved scope expects 65 routes, 65 trips, 1,152 stops and 1,642 ordered visits. Confirm the independent nine-table and two-view comparison with #103.
3. On a fresh browser profile, compare the return direction PITX departure → Plaza Lawton (9279638) with the ordered SQL results and the database response at `/api/routes`. Check the selected route, distance, eligibility and prices against the active matrix. Repeat after restart. Capture only the calculator and the result grids.
4. Check a direction outside the pilot separately. The example in the query is Baclaran → Sucat Exit (15094000). Record the imported visits and the visits exposed to the application. Verify the direction is actually present in the database-backed response before using it as browser evidence. The [current SQL view](https://github.com/Lanceace5432/FareLang/blob/fab7a7f/FareLang/FareLang/Migrations/SqlServer/20261217190243_InitialSqlServer.cs#L268-L273) pins only the two pilot fingerprints. A bundled explorer selection can work even when that direction has zero SQL visits. If the requested non-pilot direction remains unavailable, report the gap for the route owner to review. Preserve the existing review and eligibility rules.

On the isolated pilot, the read-only query returned 2 routes, 2 trips, 25 stops and 26 visits. Outbound had 14 imported and 14 reviewed visits. Return had 12 and 12. The non-pilot example had 0 and 0. Keep #123 open for the approved copy and redacted evidence.
