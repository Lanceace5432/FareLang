# PR 157 verification

Refs #90

The standard run passed 332 .NET tests and 42 JavaScript tests. A separate run passed all eight SQL Server LocalDB publication and migration checks.

## SQL Server publication

The two-connection test starts with version 1. Session A reads the current publication. Before its next database read, session B publishes version 2 with a ₱20 Modern base fare. A submits the older rates with a later effective date. The locked comparison rejects A with HTTP 409. Versions 2 and 1 remain, with B's audit entry and no leftover draft.

The publication tests also cover a failed audit write, recovery after restart, and a database seeded with fares and zero trips. The last case returns HTTP 503 from `/api/routes` while `/api/fares` supplies 500 price steps per passenger class for each vehicle.

## Chrome checks

| Check | Viewports in CSS pixels | Result |
| --- | --- | --- |
| Public calculator and both guides | 1366 × 900 and 412 × 839 | 50 rows per guide, both pilot directions, Traditional estimates, missing fares and reconnect passed. |
| Fresh client with zero trips | 1366 × 900 and 412 × 839 | The 7 km manual quotes matched the guides. Traditional was ₱20.00 regular and ₱16.00 discounted. Modern was ₱24.25 and ₱19.25. |
| Mapped trips | 1366 × 900 | 65 directions, 46 calculator handoffs, 42,848 prices checked and 5,459 unpriced stop pairs. |
| Keyboard handoff | 412 × 839 | Baclaran → Sucat Exit (15094000) transferred 13.316 km and focused the fare. Modern showed ₱39.25 regular and ₱31.50 discounted, including after offline reload. |
| Recovery and keyboard navigation | 1440 × 900 and 390 × 844 | Saved time, warning, retry, refresh after reconnect, anonymous cache, skip link, passenger controls and both fare guides passed. |

The SQL pilot contains 25 stops and 157 directed journeys. The non-pilot handoff uses the bundled map files and published rates. Approved-import browser and redacted SSMS evidence for a non-default route remains outstanding.

## Sample SQL retest

With the fixture in #158, the public check still requires all 25 pilot stops and 157 pilot journeys. The `--sample` option also checks 3 named sample stops and 12 additional journeys. The regular Traditional estimates were ₱20 for 7 km outbound and ₱22 for 8 km back. Chrome passed at 1366 × 900 and 412 × 839, including both 50-row guides and offline reload. The separate offline checks passed at 1440 × 900 and 390 × 844.

The pilot-only and zero-trip runs also passed on both widths. [Desktop and phone retests](https://github.com/Lanceace5432/FareLang/blob/3520b19/docs/rev114/README.md#sample-sql-retest-for-104-106-107-and-122) show an offline rider receiving the new fare when reconnecting after a publication. The report links issued the expected GET without a query, body or referrer. The external LTFRB page returned HTTP 403. No complaint was submitted.

To repeat with the #158 fixture, run `node scripts/check-sql-123.cjs --serve-sample`. In a second terminal run `node scripts/check-public-site.cjs http://localhost:5125 --sample`. The offline, mapped fare and LTFRB scripts accept the same URL without a flag. The sample covers application behavior only.

## Reproduce

Run the following from the repository root with .NET 10, Node.js and SQL Server LocalDB. The filtered SQL tests create isolated databases and remove them on completion.

```powershell
dotnet test FareLang/FareLang.Tests
node --test FareLang/FareLang.Tests/*.test.mjs scripts/*.test.mjs
$env:FARELANG_TEST_SQL_INSTANCE = '(localdb)\MSSQLLocalDB'
dotnet test FareLang/FareLang.Tests --filter 'FullyQualifiedName~PublicationSqlServerTests|FullyQualifiedName~SqlServerMigrationIntegrationTests'
```

Use Chrome with `playwright-core` available to Node. Pass the running local URL to each script. Use the SQL pilot with the initial published rates for the first three checks.

```powershell
node scripts/check-public-site.cjs http://localhost:5157
node scripts/check-mapped-fares.cjs http://localhost:5157
node scripts/check-offline-107.cjs http://localhost:5157
```

Run `node scripts/check-rhea-124.cjs http://localhost:5158` against the Frontend profile. For the empty route case, use a separate disposable database initialized with `--migrate` and no route import, then run `node scripts/check-public-site.cjs http://localhost:5160 --no-trips`.
