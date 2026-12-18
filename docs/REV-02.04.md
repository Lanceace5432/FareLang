# REV-02.04 · Repeatable PostgreSQL to SQL Server transfer

**Working draft · 18 December 2026 · [Issue #99](https://github.com/Lanceace5432/FareLang/issues/99) under #89 · target branch `revision`**

The importer loads one consistent snapshot into an empty, migrated SQL Server database. A successful run preserves identifiers, relationships, precision and visit order. It supports neither incremental updates nor overwrites. **The full synthetic rehearsal failed the identity-state check. No operational transfer or cutover has been demonstrated.**

## Scope and dependencies

- [#98 inventory at d2bdedd](https://github.com/Lanceace5432/FareLang/blob/d2bdedd/docs/REV-02-03-supabase-inventory.md) defines source scope. The owner approved the original 65 FareLang routes and associated records. Keep the verified UTF-8 manifest outside Git, one exact, distinct, unpadded ID per line. Verify provenance separately. A count of 65 alone cannot establish approval.
- [#97 schema guide at b233c96](https://github.com/Lanceace5432/FareLang/blob/b233c9682f457743819a6cffe6f0f18b7837628c/docs/REV-02.02.md) defines the destination. [PR #145](https://github.com/Lanceace5432/FareLang/pull/145), [#146](https://github.com/Lanceace5432/FareLang/pull/146) and [#144](https://github.com/Lanceace5432/FareLang/pull/144) are merged into `revision`. The WIP base predates those merges. Use the pinned schema worktree and verify integration separately.
- Exclude unrelated transit, accounts, credentials, private records, requests, tickets and source EF history. The three fare queries read their tables in full. Confirm the approved local extract contains only authorized rows, including audit fields. Resolve missing data with #120. Record actual selected counts for #99 and reconcile with #103. Historical inventory counts and fixture counts are not operational acceptance totals.

## Recovered source verified on 18 December 2026

The authorized PostgreSQL 17.12 snapshot was observed at 07:07:50.205646 UTC. The session was read-only, repeatable read, UTF-8 and on the primary. The client required certificate and hostname verification to the session pooler. PostgreSQL reported backend SSL false. End-to-end TLS through the pooler is unconfirmed.

All 2,924 approved transit rows matched the original BE-04 archive. The [#120 reconciliation](REV-02.11.md) accounts for **2,953 physical rows across nine tables** and 26 rows in each derived view. The two view result sets are comparison evidence only. The 535 selected fixture rows belong to the synthetic test plan below.

All 28 recorded SHA-256 hashes matched. A separate custom-format logical dump completed with exit 0. Its contents list included the nine table data entries, the full archive read passed, and an offline comparison matched every selected field to the dump by key. The two captures used separate snapshots. No isolated restore, SQL Server load or cutover was demonstrated. Keep the dump, raw data and detailed receipts private. Database roles, object storage contents and external project settings need separate recovery coverage.

The restricted package contains exact copies of the nine CSVs, two reference exports, manifest and mapping. The importer reads PostgreSQL. CSVs cannot be passed as `FARELANG_SOURCE`. The approved subset was loaded into a separate PostgreSQL 17 cluster on loopback. A restricted reader independently matched all nine table projections and both regenerated views in read-only repeatable read. The cluster was stopped after verification. Full backup restoration remains pending in an isolated environment with compatible roles and extensions, including `supabase_vault`, which is unavailable on the local Windows installation. Bind `FARELANG_ROUTE_IDS_FILE` to the verified manifest. Never point a synthetic mode at this data or use operational commit as a rehearsal.

## Transfer contract

All destinations use schema `farelang`. [TransferMapping.cs](../tools/FareLang.Transfer/TransferMapping.cs) defines the 54 physical column mappings. The two views are derived by the target migration.

| PostgreSQL source | SQL Server object | Selection or comparison |
|---|---|---|
| `farelang."FareMatrixVersions"` | `FareMatrixVersions` | All versions, original identity IDs and revisions |
| `farelang."FareRules"` | `FareRules` | All rules, original IDs and version links |
| `farelang."FarePublications"` | `FarePublications` | Existing publication history only. Preserve genuine gaps. |
| `public.routes` | `Routes` | Exact match to the parameterized manifest |
| `public.trips` | `Trips` | All trips of selected routes |
| `public.stops` | `Stops` | Referenced stops, including shared stops once |
| `public.stop_times` | `StopTimes` | All selected visits, including gaps and revisits |
| `farelang.trip_distance_readings` | `TripDistanceReadings` | By route, including historical fingerprints and expired readings |
| `farelang.trip_service_reviews` | `TripServiceReviews` | By route, including inactive and expired evidence |
| `farelang.route_stops` | `route_stops` | Read only. Compare pinned directions and ordered visits. |
| `farelang.reviewed_route_stops` | `reviewed_route_stops` | Read only. Evaluate eligibility, distance and confidence at each observation time. |

### Validation and atomicity

1. Load the manifest, then read tables and pilot views in one PostgreSQL read-only, repeatable-read snapshot. Validate exact route membership, keys, nullability, relationships, coordinates, fare rules, revisions and review windows before opening the destination. Reject lossy fares (`decimal(18,2)`), distances (`decimal(18,9)`) and UTC timestamps (`datetime2(6)`). Keep effective dates separate. See [validation cases](../tools/FareLang.Transfer/ValidationScenarios.md).
2. Check the configured and connected destination. In one serializable transaction, lock all nine tables in fixed order with `TABLOCKX, HOLDLOCK`. Reject any existing business row, used identity, incompatible migration, mapping, constraint, key or active row filter.
3. Bulk copy with explicit mappings, checked constraints, preserved identities and nulls. Full runs read back all fields, compare both views and check identity headroom before commit or rehearsal rollback. On failure, roll back and inspect the target independently. A rollback rehearsal writes inside a transaction and can consume identities.

## Reproduce on isolated fixtures

**Start with the [portable teammate guide](../tools/FareLang.Transfer/fixtures/README.md)** for the complete build, private credential prompts, scenario-specific permissions and independent checks. The following is a reference summary. Reuse verified fixtures. Never repeat preparation on a populated database. Use .NET 10, PostgreSQL 17 with `psql`, local SQL Server 2019+ at compatibility level 130 or higher, Windows authentication and `sqlcmd`.

1. On a **new** fixture only, follow the [fixture guide](../tools/FareLang.Transfer/fixtures/README.md) to create UTF-8 `farelang99_fixture` on `127.0.0.1:5432` and restricted `farelang99_reader`. Run [prepare-source.sql](../tools/FareLang.Transfer/fixtures/prepare-source.sql) once as setup owner. It reads public pilot stop geometry and visit metadata, generates synthetic records and includes two view scripts. Four transactions commit separately. Stop on partial failure.
2. On **new** targets only, follow #97 in a separate checkout. Check the connection with `--check-database`, run `--schema-only` twice per target and compare reports. Never use the sample-seeding mode. Require only `20261217190243_InitialSqlServer`, zero business rows and both identity `last_value` fields NULL.
3. Run [verify-source.sql](../tools/FareLang.Transfer/fixtures/verify-source.sql) as the reader and build as the developer. Use the full paths to the PostgreSQL 17 tools if absent from PATH. Stage the verified build and fixture inputs read-only for the appropriate accounts. Keep reports and credentials outside Git.

```powershell
$fixtures = 'tools/FareLang.Transfer/fixtures'
psql -X -W -h 127.0.0.1 -p 5432 -U farelang99_reader -d farelang99_fixture -f "$fixtures/verify-source.sql"
if ($LASTEXITCODE) { throw 'Reader verification failed' }
dotnet build tools/FareLang.Transfer/FareLang.Transfer.csproj
if ($LASTEXITCODE) { throw 'Build failed' }
```

Use a clean process with no operational settings. Supply these settings privately to the importer child process only. Prompt for the reader password without echo and use a connection-string builder. Never print settings, save secrets in scripts or capture environment dumps.

| Process variable | Fixture value |
|---|---|
| `FARELANG_FIXTURE_SOURCE` | Local Npgsql connection as the restricted reader above, no session overrides |
| `FARELANG_FIXTURE_ROUTE_IDS_FILE` | Absolute path to [routes.fixture.txt](../tools/FareLang.Transfer/fixtures/routes.fixture.txt) |
| `FARELANG_REHEARSAL_TARGET` | Integrated Security on `.\SQLEXPRESS`, database `FareLang99_Rehearsal`, rollback modes only |
| `FARELANG_FIXTURE_COMMIT_TARGET` | Integrated Security on the same instance, database `FareLang99_CommitTest`, synthetic commit only |

### Capture and compare

Run [verify-target.sql](../tools/FareLang.Transfer/fixtures/verify-target.sql) as the independent verifier before and after **each** attempt, including errors. Set `$fixtures` to the staged checks directory and `$report` to a new absolute file path outside Git. Use the same output options throughout.

```powershell
$db = 'FareLang99_Rehearsal'
$phase = 'before'  # rollback after rehearsal, committed after fixture commit
if (!$report -or (Test-Path -LiteralPath $report)) { throw 'Choose a new report path' }
sqlcmd -S 'lpc:.\SQLEXPRESS' -E -d $db -I -b -w 65535 -y 0 -v "Phase=$phase" -i "$fixtures/verify-target.sql" -o $report
if ($LASTEXITCODE) { throw 'Preserve the failed report and stop' }
Get-FileHash -Algorithm SHA256 -LiteralPath $report
```

After the baseline passes, launch **one approved mode** from the verified runtime directory under its designated writer. Example child command for E.4.1 with fixture settings injected as above:

```powershell
& .\FareLang.Transfer.exe --rehearse-transit-failure
$importExit = $LASTEXITCODE
```

Record exit status, checkpoint, counts, elapsed times and acknowledgement. Confirm the checkpoint separately from the exit code. Compare rollback reports including history, columns, constraints, keys, indexes, view hashes and both raw identity values. For the duplicate test use `committed` on both sides.

## Observed results through 18 December 2026

| Completed check | Actual evidence |
|---|---|
| Offline build and probes | 113 validation/pilot + 61 guard/transaction + 143 fixture + 37 timing/exception simulations = **354 passed**. The original external compilers emitted CS1701 warnings. The [portable offline project](../tools/FareLang.Transfer.Offline) rebuilt cleanly and passed all 354. Formal NUnit and live transfer tests remain separate. |
| PostgreSQL 17.12 | Operator reported four setup commits and 544 insertions. Separate reader checks passed in read-only repeatable-read transactions, including permissions, row-level security, control exclusion, fingerprints and reviews. Both ended in rollback. |
| SQL Server Express, compatibility 170 | Two schema-only passes per target matched. Nine business tables, two views, 75 columns across them, nine PKs, five FKs, 22 trusted checks, 12 unique and two additional indexes. One migration, empty rows and unused identities. |
| Restricted sessions | Actual Windows sign-ins verified. `FL99_Rehearsal` can insert only Routes and Trips. `FL99_Commit` is currently read-only. Each writer was rejected by the opposite target. `FL99_Verifier` independently reproduced both empty baselines. |

**Verified synthetic selection.** In physical mapping order, reader-visible counts were `3,6,1,66,66,153,218,28,3` (544). Selected counts were `3,6,1,65,65,151,215,27,2` (535), including ten global fare rows. Two public pins and synthetic routes 001–063 were selected. Control 064 excluded one route, one trip, two stops, three visits and one row from each evidence table. Each view returned 26 visits across two directions (157 ordered pairs). The reviewed view showed 14 eligible Estimated visits and 12 ineligible visits with null distances.

### E.4.1 attempt 1 · Intentional failure inconclusive, rollback comparison passed

The importer read 535 physical records and 26 rows per view. Target preflight passed. SQL Server error `-2` interrupted the Routes bulk copy before the post-Trips checkpoint. Exit 1 and rollback acknowledgement were observed. The independent post-check used a separate SQL session under `EXECUTE AS LOGIN` for the verifier. Both reports were 10,358 bytes with identical SHA-256:

```text
778B98EBE81714023377F8CA6E512F324D166771BA132B15F5E3BDDBEAAD3654
```

All measured state matched, including two NULL identity counters. SQL Server recorded `RESOURCE_SEMAPHORE` execution-memory waits of 25,005 ms during key validation and 29,986 ms during Routes bulk copy against the 30-second default. No prolonged lock wait or deadlock was recorded in that window. The underlying memory consumer remains unknown.

[TargetImport.cs](../tools/FareLang.Transfer/TargetImport.cs) now uses a 120-second per-table bulk timeout only for `--rehearse-transit-failure`. It logs preflight and table timing, counts, failures and uncommitted progress. Other timeouts and transaction safeguards are unchanged. The rebuilt version passed offline checks before the later LocalDB run. SQL Server signalled low memory in 27/31 samples and all 11 follow-up samples, with 5–15 MB of regular query-grant space available in the latter. Retain the memory check for future runs.

## Synthetic execution evidence · 18 December 2026

Ace ran the PostgreSQL-to-SQL Server tests at `fdae4e24` against migration `20261217190243_InitialSqlServer` on SQL Server 2025 LocalDB. Each rehearsal used a fresh instance. The commit and duplicate test shared one target. These runs used a single Windows owner and an adapted launcher. They do not verify the named-instance restricted grants or cross-login isolation. No timeout recurred during these runs.

| Scenario | Import exit | Verifier before / after | Observed result |
|---|---:|---:|---|
| E.4.1 transit failure | 1 | 0 / 0 | **Pass.** Staged 65 routes and 65 trips. Injected failure before fare writes. Rollback acknowledged, counters unchanged and reports identical. |
| E.4.2 fare failure | 1 | 0 / 1 | **Partial.** Reached both fare identity tables and rolled back all rows. Both counters advanced. |
| E.4.3 full dry run | 1 | 0 / 1 | **Fail.** Validated 535 rows and both views. All rows rolled back. Expected exit 0 and unchanged state were not achieved. |
| E.4.4 fixture commit | 0 | 0 / 0 | **Pass.** Commit acknowledged, 535 physical rows and 26 visits per view. Control 064 excluded. |
| E.4.5 duplicate | 1 | 0 / 0 | **Pass.** Nonempty target rejected. Both reports match the committed result. |

Both E.4.2 and E.4.3 retained version identity 309 and rule identity 3091, previously NULL. Each verifier reported 51004. The before/after reports show unchanged schema and migration history. Both affected targets were retired without reseeding. Eight of ten supplied reports matched the recorded raw hashes. Only the two reports with redacted server identifiers differed, as disclosed in the handover.

The [#113 evidence](https://github.com/Lanceace5432/FareLang/issues/99#issuecomment-7833572511) at `c521757` records 47 validation tests, five transaction simulations and five LocalDB tests passing. The SQL tests cover duplicate, malformed and orphan trips, post-fare rollback with identity detection, and interruption followed by fresh commit and duplicate rejection. They use synthetic in-memory input. Rejecting reuse on drift is a passing safety test, while the unchanged full rehearsal still fails. These tests are separate from the 354 offline checks.

### Disposable rehearsal policy

Under the delegated team decision, reserve a different fresh database for each identity-consuming run. [Coordination and ownership](https://github.com/Lanceace5432/FareLang/issues/99#issuecomment-7835095047). E.4.1 remains the unchanged-target proof. E.4.2 requires the injected checkpoint after both identity tables. E.4.3 requires full field, view and identity-headroom checks before rollback. Require acknowledged rollback, independently verified empty tables and views, unchanged schema and history, and both before/after identity values. A counter difference still fails the strict check. Record the difference separately and retire the target permanently from use. Never reseed or automatically retry. Any other discrepancy or uncertain transaction outcome blocks progress.

### Named-instance preparation

The migration subtree at revision 8bf2e25 matched b233c96. A first empty target recorded EF Core 10.0.14 instead of the pinned 10.0.15. The gate rejected it before grants or import. It is retired. Use the verified 10.0.15 runtime from the original baseline for this execution. Check the resolved dependency in the build output before provisioning. An identical migration tree alone does not pin the runtime.

Three fresh SQL Server 17 rehearsal destinations (identity failure, full synthetic rollback and approved-source rollback) passed the official schema check and the original empty baseline comparison. All three produced SHA-256 778B98EBE81714023377F8CA6E512F324D166771BA132B15F5E3BDDBEAAD3654. The schema guard also compared 22 check definitions, both view definitions, five trusted foreign keys and two pristine identities. Setup used the provisioning identity. Restricted-session checks and execution on these destinations remain pending. No operational target was provisioned.

Keep the stock fixture guard intact. For same-instance isolation use separately reviewed private builds, each pinned to one unused database, one rehearsal mode and the local Windows-authenticated instance. Match the verification scripts to that exact destination. Never accept an arbitrary target override.

## Operational backup, cutover and recovery · Proposed

1. **Freeze and protect.** Confirm owner approval and whether the verified extract still represents the intended freeze point. Record the freeze point, versions, counts and checksums. Retain the restricted logical backup and prove restoration in isolation. A code backup or checksum alone cannot demonstrate recoverability. Preserve the original dataset unchanged.
2. **Rehearse and reconcile.** Current rollback modes require synthetic fixtures. Define a separately guarded real-extract rehearsal before operational use. Compare selected keys, values, evidence, ordered visits, views and exceptions with #103. Stop on any discrepancy.
3. **Cut over only after sign-off.** Quiesce application writes, confirm the snapshot is current and preserve the prior configuration and recoverable database state. Verify an empty migrated destination. Operational `--commit` requires separate approval, private `FARELANG_SOURCE`, `FARELANG_TARGET` and `FARELANG_ROUTE_IDS_FILE`, with fixture settings absent. Require commit acknowledgement and independent reconciliation before switching to SQL Server. Smoke-test route lookup and fare quotes before reopening writes. Preserve a verified post-cutover backup.
4. **Recover safely.** On failure or uncertain acknowledgement, keep writes stopped. Preserve diagnostics and compare all nine tables, views, history and identity counters. Never retry automatically or append to a populated target. Reconcile any post-cutover writes before reverting application routing or restoring a verified backup into an isolated replacement. Validate recovery before reopening service. Permanent retirement requires verified backups and owner approval.

## Acceptance and handoff

- [x] Synthetic selection, restricted sessions, schema repeatability and empty baselines verified.
- [x] Unexpected timeout rollback compared independently. Offline remediation verified.
- [x] Verified the restricted PostgreSQL source and reviewed the E.4.1, E.4.4 and E.4.5 passes.
- [ ] Capture restricted E.4.2 and E.4.3 evidence under the disposable policy. Verify inherited access on other local instances separately if authorized.
- [x] Confirm #97/#98 merged into `revision`.
- [ ] Verify #99 against the integrated branch, reconcile the SQL Server destination with #120 and track integration of #113.
- [x] Approved manifest, extract provenance, nine source counts, pilot evidence and selected dump values verified.
- [ ] **Operational evidence pending** — isolated restore, guarded real-data rehearsal, authorized SQL Server transfer and #103 reconciliation.
- [ ] **Release evidence pending** — cutover and rollback sign-offs, sanitized report links and final review for #99.
