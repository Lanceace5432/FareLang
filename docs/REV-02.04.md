# REV-02.04 · Populate SQL Server with existing FareLang data

[Issue #99](https://github.com/Lanceace5432/FareLang/issues/99) · [Source inventory](REV-02-03-supabase-inventory.md) · [Approved datasets](REV-02.11.md) · [SSMS verification](verify-import-99.sql)

**18 December 2026 · Transfer pending.** The team verified a 2,953-row snapshot during a rehearsal and then rolled back every row. The remaining work is one authorized load into the designated fresh local SQL Server database, independent comparison and application checks on a separate copy.

## What the handoff establishes

| Stage | Evidence reported by the team |
|---|---|
| Source | The 07:07:50.205646 UTC snapshot matched all 2,924 selected transit rows in the archive. A restricted reader checked all nine tables and two derived views in the isolated PostgreSQL copy. The private logical backup passed readability and selected-data checks. |
| Destination | Two schema passes matched the reference. The team verified account isolation and reported that the designated writer still had read-only access. |
| Rehearsal | The team staged and compared all 2,953 rows and both 26-row projections in a separate transaction. It reported zero missing, extra, duplicate or changed rows. The verifier found zero rows after rollback. |
| Strict rollback check | **Failed** with exit 1 and SQL error 51004. Of 132 baseline lines, 130 matched. The version and rule identity counters advanced from NULL to 1 and 2. Keep the rehearsal target out of use. Record its disposition and retirement of temporary write access separately. |

These results predate this branch's additional source checks. The [original synthetic lab report](https://github.com/Lanceace5432/FareLang/blob/57c9d88d67ffa8cffe941761ba7f44664e24d1df/docs/REV-02.04.md) covers a separate 535-row fixture, including successful commit, duplicate rejection and identity drift after rollback.

## Check the build without database access

Run from the repository root with the .NET 10 runtime and SDK 10 or later.

```powershell
dotnet build tools/FareLang.Transfer/FareLang.Transfer.csproj
if ($LASTEXITCODE) { throw 'Transfer build failed' }
dotnet run --project tools/FareLang.Transfer.Offline
if ($LASTEXITCODE) { throw 'Offline checks failed' }
```

The [offline checks](../tools/FareLang.Transfer/ValidationScenarios.md) use synthetic data. Before opening SQL Server, the approved snapshot check requires at least two visits per trip and exactly 26,971 forward pairs across all 65 trips. The regression changes four trip lengths while keeping both the visit and pair totals fixed. It accepts a two-visit trip and rejects a one-visit trip, matching SSMS error 51993.

The [fixture lab](../tools/FareLang.Transfer/fixtures/README.md) is optional. Its credentials, database names and rehearsal modes are reserved for synthetic cases.

## Record the empty destination before enabling writes

Use an independent read-only session on the designated database. Run the [schema report](verify-sql-server-schema.sql). Keep its output private. Require a single history row for `20261217190243_InitialSqlServer` and zero rows in all nine application tables and both views. Record the actual `ProductVersion` alongside the provisioning build. The rehearsal reported `10.0.15` while the stock project references EF Core `10.0.14`. Resolve any difference with the provisioner before proceeding. The post-load report checks the migration ID alone.

Check the identity counters separately. Require exactly two rows, `FareMatrixVersions.Id` and `FareRules.Id`, both with a NULL `last_value`. Stop if metadata is missing or either counter has advanced, even if the tables are empty.

```sql
SELECT OBJECT_NAME(object_id) AS TableName, name AS ColumnName, last_value
FROM sys.identity_columns
WHERE OBJECT_SCHEMA_NAME(object_id) = N'farelang';
```

## One-time transfer

1. Confirm one executor and the authoritative snapshot with its custodian. Preserve the original service, private backup and approved manifest. Record the freeze time and account for later writes. If the approved dataset has changed, reconcile it and review the baseline before continuing.
2. Confirm the team's recovery decision and release authorization. Full archive restoration remains unverified. The revised issue scopes the local transfer separately from disaster recovery. The handoff records no approved exception to the operational hold. Keep any decision, private launch materials and account details outside the repository.
3. Confirm the local instance and restricted accounts privately. If provisioning is needed, follow the [schema guide](REV-02.02.md) with `--schema-only`. Sample seeding occupies the destination. [Record the empty destination](#record-the-empty-destination-before-enabling-writes) before granting temporary writes.
4. For the approved run, supply the following variables to the importer process only. Clear all fixture and rehearsal settings. The importer reads the verified PostgreSQL subset using a read-only repeatable-read transaction. Raw CSV files and Markdown reports cannot serve as the database connection.

| Variable | Value |
|---|---|
| `FARELANG_SOURCE` | Restricted Npgsql reader connection to the approved source clone |
| `FARELANG_ROUTE_IDS_FILE` | Path to the original UTF-8 file containing the 65 approved IDs, with the exact bytes documented in [#120](REV-02.11.md) |
| `FARELANG_TARGET` | Restricted writer connection to the designated local SQL Server database |

5. With temporary rights active for the designated executor, run the reviewed build **once** from the repository root with `dotnet run --project tools/FareLang.Transfer --no-build -- --commit`. Record the build, UTC start and end, exit code and acknowledgement. Require exit 0 and `Import committed and acknowledged.` Revoke temporary write access and confirm source clone shutdown. Keep application writes frozen.
6. On any failure or uncertain acknowledgement, stop and preserve the evidence. Check the destination independently before taking any recovery action. Never replay the command, reseed identities or overwrite existing rows.

## Verify before using the data

- In a fresh SSMS session as the independent reader, confirm the selected destination and run [verify-import-99.sql](verify-import-99.sql) in full. Require all eleven counts to match and the final `PASS` row with 2,953 physical rows and 26 withheld visits. The script checks published rates, route coverage, pilot order, distance progression and eligibility.
- For [#103](https://github.com/Lanceace5432/FareLang/pull/166), compare every source and destination key and field in both directions using the protected reference. Check exact stop sequences for all 65 trips, nulls, precision, timestamps, review state, both views and identity headroom. Aggregate checks alone cannot prove equality. Record the 87,853 excluded rows and any discrepancies under [#120](REV-02.11.md).
- After equality is confirmed, run [#121](https://github.com/Lanceace5432/FareLang/pull/167) and the #103 CRUD checks on a separately verified acceptance copy. Before edits expect 25 pilot stops, two directions, 157 forward journeys and zero eligible estimates. At 7 km check Modern regular/student 24.25/19.25 and Traditional 20.00/16.00. Verify sign-in, draft changes, stale writes, discard, publication and persistence after restart.
- Attach redacted results to #99. Keep credentials, raw rows, hashes of private data and machine identifiers private. Application cutover and source retirement require separate decisions.

### Reproduce the metadata and fingerprint checks

Use a disposable synthetic database matching the 2,953-row baseline. Require `PASS` first. Apply each change separately, rerun the report in a fresh window and restore the synthetic baseline between cases.

- Set any one of v1's `CreatedBy`, `CreatedAtUtc` or `UpdatedAtUtc` fields to a non-null value. Expect error 51992. All three fields must retain their original nulls.
- Replace one reading's `trip_fingerprint` with 64 zeros. Repeat for the other direction. Expect error 51994 in each case, even when all eleven counts match. Each estimate must carry the fingerprint pinned for its route and trip in the migration.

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

The importer checks the original manifest digest, table counts, published rules, visit pairs and unreviewed estimates before opening SQL Server. It checks the schema, locks the nine empty tables in a fixed order and verifies both identities in a serializable transaction. It copies parents first with constraints enabled, preserves IDs and nulls, then reads back every mapped field, both views and identity headroom before committing. Errors during staging trigger rollback and inspection.
