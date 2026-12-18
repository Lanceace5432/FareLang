# REV-03.06 on the approved SQL Server import

All ten [SQL checkpoints](results.txt) passed on revision `1068283` using an isolated restore of the [#99](https://github.com/Lanceace5432/FareLang/issues/99) backup reconciled under #103 and #120. This run extends the pilot and sample checks in [#158](https://github.com/Lanceace5432/FareLang/pull/158). Prices are test values.

## Findings for #114 and #115

| Browser action | SQL Server result |
| --- | --- |
| Create a ₱15 draft, edit to ₱16, discard with an old revision, then discard with the current revision | The stale discard returned 409 and preserved ₱16. The current discard removed the draft. The live Traditional base stayed ₱14. |
| [Submit zero](invalid.png) | Validation rejected the amount. No draft or publication appeared. |
| [Save changes](saved.png) then [submit an older tab](conflict.png) | One publication changed the base to ₱18. The stale tab returned 409 and offered a reload. |
| Restart the app | The [guide](guide.png) and [4 km calculator](calculator.png) both showed v2 and ₱18. |
| [Restore v1](restored.png) | Version 3 appeared as a ₱14 draft. Version 2 remained live with the only audit record. |

Draft and restore requests use the signed-in browser session. Publication uses the editor’s Save changes button. The invalid submission bypasses client validation to exercise server feedback.

## Imported and visible routes

Before and after the workflow the database held 65 routes, 65 trips, 1,152 stops and 1,642 visits. The SQL view exposed 26 visits with zero fare approvals. On [desktop before publication](return-v1.png) and [mobile after restart](return-v2.png), the database response contained 157 forward journeys. Both directions matched the stop IDs in SQL sequence order. The Modern rates stayed unchanged.

| Modern direction | Visits | Mapped distance | Regular estimate | Discounted estimate |
| --- | ---: | ---: | ---: | ---: |
| Plaza Lawton → PITX arrival | 14 | 11.997 km | ₱36.25 | ₱29.00 |
| PITX departure → Plaza Lawton | 12 | 11.473 km | ₱35.00 | ₱28.00 |

**Coverage gap for #90** — Baclaran → Sucat Exit (`MJ_OSM_15094000`) has 38 imported visits, zero in the reviewed view and no journeys in `/api/routes`. SQL-backed browser verification of this direction remains unavailable pending route review. The bundled map explorer is a separate data source. No review or eligibility rules changed.

## Repeat on Windows

Use .NET 10, Node.js 22+, Chrome, sqlcmd, running MSSQLLocalDB and a free port 5123. Set `FARELANG_99_BACKUP` to the private frozen backup path. From the repository root run in PowerShell:

~~~powershell
npm install --prefix "$env:TEMP/fl123-tools" playwright-core
$env:NODE_PATH = "$env:TEMP/fl123-tools/node_modules"
node scripts/check-approved-123.cjs "$env:FARELANG_99_BACKUP"
~~~

The runner checks the backup digest and restores with checksum verification to a random database with unique files. Only the restore becomes writable after baseline checks. It runs the Development profile without migration, import or seeding. The runner leaves the database and temporary evidence folder available for review. Keep the backup, database files and logs private.

The results here were collected with sqlcmd. For independent inspection select the printed `FareLang123_` database in SSMS and run the [coverage query](../../scripts/approved-123.sql) and [checkpoint and history query](../../scripts/verify-approved-123.sql). Compare both grids with [results.txt](results.txt). After review remove only that disposable database before deleting its temporary directory.
