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
