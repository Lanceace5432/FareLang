# SQL Server workflow check for #123

The single editor from [#157](https://github.com/Lanceace5432/FareLang/pull/157) is now on revision. [#171](https://github.com/Lanceace5432/FareLang/pull/171) also verified the editor on desktop and phone. Prices below are test values. The approved transit import is still pending under #120.

## Calculator resize retest

After pulling [revision at 611b515](https://github.com/Lanceace5432/FareLang/commit/611b51542a1abdfb63e85568cd2d6fe6cbf6dd3b), the pilot passed all ten [SQL checkpoints](results.txt). The smaller sample and full-size sample also passed against the calculator follow-up in [the frontend branch](https://github.com/Lanceace5432/FareLang/commit/0b6d002e00f79f3e8b68c14b350f1d7e5fa101a3). The latest full-size screenshots below show the new layout with the route picker and distance estimate on the map. The interactive site stayed on port 5126 while the automated publication ran on 5124 in a separate database.

To repeat the combined check before the frontend PR merges, start in the frontend checkout and run `node <path-to-158-checkout>/scripts/check-sql-123.cjs --full-sample`. The script builds the app from the current directory. Run `node scripts/check-calculator-layout.cjs http://127.0.0.1:5126` against a separate interactive preview for the resizing and focus checks.

The read-only [sample verification query](verify-bundled-sample.sql) ran again through sqlcmd. It reproduced 38 estimated visits, zero approvals, the single v2 publication and the restored v1 draft. The SSMS images below document the earlier sample run. Live transfer verification remains open under #99 and #120.

## Integrated SQL retest

All three modes passed all ten [checkpoints](results.txt) on [revision at a12ff18](https://github.com/Lanceace5432/FareLang/commit/a12ff1809c581aa1026e38a4101102c1b4b39841). After restart, version 2 remained effective at ₱18 with one publication record. Restoring version 1 created a ₱14 draft. The test databases contained the following records.

| Database | Routes | Trips | Stops | Ordered visits | Visits exposed for 15094000 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Pilot | 2 | 2 | 25 | 26 | 0 |
| Pilot plus synthetic trips | 6 | 6 | 28 | 38 | 0 |
| Bundled coverage sample | 65 | 65 | 1,152 | 1,642 | 38 |

All three runs preserved the 14 outbound and 12 return pilot visits. The approved transfer and a non-pilot direction exposed by the actual SQL view still need separate verification. See the [transfer status](https://github.com/Lanceace5432/FareLang/issues/103#issuecomment-7840789567).

## Full-size sample for #90 and #123

The [test loader](../../scripts/samples/seed-transit.cjs) reads the six bundled map files from `wwwroot/coverage`. It retains the pilot keys and assigns local stop IDs to the other records. These are sample records derived from the bundled files. The counts do not establish equivalence to the approved source.

The isolated [test view](../../scripts/samples/coverage.sql) exposes only the two pilots and one extra Modern direction, Baclaran → Sucat Exit. The extra 38 visits yield 703 forward stop pairs. All were labeled Estimated with no fare eligibility. The service and distance review tables stayed empty. The application and deployed database views are unchanged.

| Evidence | Result |
| --- | --- |
| [SSMS coverage](ssms-coverage-sample.png) | 65 directions loaded, 38 visits for 15094000, 13.316 km and no service approval. |
| [Desktop before publication](coverage-v1.png) · [Phone after restart](coverage-v2.png) | Selecting the sample stops through the SQL-backed calculator gave ₱39.25 regular and ₱31.50 discounted. Offline reload and reconnect passed at 1440 × 900 and 390 × 844. The test publication changed only Traditional rates. |
| [SSMS publication history](ssms-checkpoints-sample.png) | Invalid input and stale edits left published rates intact. The audit count stayed at one through restart and restore. |

From the repository root with the prerequisites below, run `node scripts/check-sql-123.cjs --full-sample`. In SSMS, select the printed `FareLangFullSample_` database and run [the read-only evidence query](verify-bundled-sample.sql). Capture only the results grids. The checked-in captures exclude the server, database name, account and query tab.

For a manual walkthrough, run `node scripts/check-sql-123.cjs --serve-full-sample` and open [the landing page](http://127.0.0.1:5126/). Choose Calculate fare, Modern, **Sample Baclaran** and **Sample Sucat Exit**. Use the stop inputs so the trip comes from the SQL response. The mapped-trip explorer has a separate file-based selection path. Stop the server with Ctrl+C.

## Work with the smaller synthetic sample

From the repository root, run the following in PowerShell with .NET 10, Node.js 22+, sqlcmd and MSSQLLocalDB installed. If #158 is in a separate worktree, pass its script path while keeping your current revision checkout as the working directory.

~~~powershell
node scripts/check-sql-123.cjs --serve-sample
~~~

Open [the landing page](http://127.0.0.1:5125/), choose Calculate fare, and enter the names below in Details. The interactive terminal prints a temporary administrator login for this run. Keep it out of screenshots. Ctrl+C stops the server. A new run starts with the original rates.

| Origin | Destination | Distance | Traditional regular / discounted | Modern regular / discounted |
| --- | --- | --- | --- | --- |
| Sample Market | Sample Campus | 4 km | ₱14.00 / ₱11.25 | ₱17.00 / ₱13.50 |
| Sample Market | Sample Terminal | 7 km | ₱20.00 / ₱16.00 | ₱24.25 / ₱19.25 |
| Sample Terminal | Sample Market | 8 km | ₱22.00 / ₱17.50 | ₱26.50 / ₱21.25 |

Each run creates a separate `FareLangSample_<random ID>` LocalDB database using the existing migrations and version 1 fares. The [fixture](../../scripts/samples/transit.sql) adds four synthetic trips to the two pilot trips. The calculator receives 157 pilot journeys and 12 sample journeys through the SQL-backed API. The 65-trip explorer uses its own bundled data.

The sample database keeps the pilot view under `farelang.pilot_reviewed_route_stops`. A local wrapper exposes its results plus the sample distances as estimates. The service and distance review tables stay empty. The runner checks the connection before migration and the fixture refuses to run directly or on a populated database. The database stays available for inspection in SSMS after shutdown. Remove only the disposable database printed by that run when finished.

### Test the sample and switch to the real data

After installing Playwright as shown below, run `node scripts/check-sql-123.cjs --sample`. Both `--sample` and `--full-sample` run on port 5124 with a fresh database. Run them one at a time. The interactive previews on 5125 and 5126 can stay open. The smaller sample checks both jeepney types and passenger rates on desktop and phone, offline recovery, and all ten admin checkpoints. Screenshots and the SQL report go to the temporary directory printed at the end, separate from the pilot evidence.

For integration, stop the sample launcher and start the normal backend with `ConnectionStrings__FareLangSqlServer` pointing at the approved acceptance database. Use the normal site port and a fresh browser profile to exclude cached sample data. No sample tables, views, test logins or scripts need to move with the connection. Follow the approved-import checks below before reporting real coverage for #90 or #123.

The sample run against #157 at `12bf0c8` passed all ten checkpoints. Sample Market → Sample Terminal cost [₱20 on v1 at 1440 × 900](sample-rider-v1.png) and [₱24 on v2 at 390 × 844](sample-rider-v2.png) after publication and restart. Both viewports reloaded offline with the saved price and cleared the warning on reconnect. These are simulated trips. The approved-data checks remain open.

The [LocalDB loader](../../scripts/samples/seed-transit.cjs) is shared with the optional `--sample` run in #171. Each test creates its own database. The desktop and phone tests keep an anonymous rider offline while an administrator publishes, then compare the refreshed local cache with the live SQL response. The pilot-only and sample runs both passed all ten SQL checkpoints after sharing the loader.

## Repeat the pilot-only check

Use .NET 10, Node.js 22 or later, Chrome, sqlcmd and a running MSSQLLocalDB instance. Leave port 5123 free. Run these commands in PowerShell from the repository root. Set `QA_EVIDENCE` to an empty output directory to preserve the previous screenshots. Use a different output directory for each test mode.

~~~powershell
npm install --prefix "$env:TEMP/fl123-tools" playwright-core
$env:NODE_PATH = "$env:TEMP/fl123-tools/node_modules"
$previousEvidence = $env:QA_EVIDENCE
try {
    $env:QA_EVIDENCE = Join-Path $env:TEMP "fl123-pilot-$(New-Guid)"
    node scripts/check-sql-123.cjs
} finally {
    $env:QA_EVIDENCE = $previousEvidence
}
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
