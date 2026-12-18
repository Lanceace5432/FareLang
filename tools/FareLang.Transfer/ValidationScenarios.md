# REV-02.04 · Offline validation cases

Run `dotnet run --project tools/FareLang.Transfer.Offline` from the repository root. The [456 offline checks](../FareLang.Transfer.Offline) exercise the importer sources without its entry point. They need no database connection, credentials or private manifest. Use these patterns for formal #113 coverage in FareLang.Tests.

## Starting fixtures

- Pass synthetic lines directly to `RouteSelection.Parse`. Use a temporary file for `FromFile` checks. The file entry point requires 65 IDs. Operational commits also require the original manifest digest from [#120](../../docs/REV-02.11.md).
- [Approved snapshot checks](../FareLang.Transfer.Offline/ApprovedSnapshotChecks.cs) extend the two public pilot directions with synthetic rows matching the approved counts. Verify the per-table counts, forward pairs, version date, per-vehicle rates, unreviewed estimates and pilot ordering. The offline checks use no private source data.
- Create one table per `TransferMapping.Tables` entry in its declared column order. Use `DBNull.Value` for absent fields and UTC instants with ticks divisible by 10. Call `SnapshotValidation.Validate` with a fixed Manila calendar date.
- Use a published version effective on that date, two positive rules for distinct vehicle types and no publication audit. Add an audit and a draft with a separate version number, revision GUID and its own pair of rules for mutation cases.
- Use one synthetic route and trip. Visit two case-distinct stop IDs in the order `x, X, x` at sequences `1, 3, 4`. Keep a candidate reading with all three review fields absent. Include a verified reading with distinct sources and a separate active eligible Electric service review.
- For the full pilot check, use the two public directions and exact stop metadata from `FareLang/FareLang/Data/PilotMap.json` and the pins in `docs/route-stops.sql`. Supply synthetic reviews and distances separately. The public map is a fixture for visit identity and geometry only.

## Expected checks

Change one field or relationship at a time. Expect a validation failure before opening the destination for invalid source cases. Preserve the original values on successful cases.

| Area | Accept | Reject |
|---|---|---|
| Selection | Exact ordinal match, distinct case variants, 200 UTF-16 units | Missing, malformed, empty, partial, oversized, padded, duplicate or unmatched input |
| Keys and relationships | Gaps, repeated stops at different positions, nullable route description | Duplicate each of the nine primary keys separately, break each of the five foreign keys, or omit a required field |
| Numeric values | Exact fare and distance limits, redundant trailing zeros | Non-finite values, negative or zero fares, overflow and any nonzero digit beyond scale 2 or 9, including fractions too small for .NET decimal |
| Time and geography | UTC microseconds, valid coordinates | Local or unspecified review instants, fractional microseconds, non-midnight effective dates, non-finite or out-of-range coordinates |
| Fares | Legacy publication gap, valid draft and revision | Missing or duplicate vehicle rules, unknown status, multiple drafts, invalid revisions or a publication for a draft |
| Evidence | Expired and future windows, old fingerprints, unreviewed candidates | Bad hash or confidence, incomplete review fields, reversed or empty interval, missing independent verified source, invalid service eligibility or incorrect pinned visit |
| Pilot | Two paths, 26 visits and 157 journeys | Missing visits, changed stop metadata or output inconsistent with its observation instant |

## Review clock boundary

Give each synthetic distance the interval `[T, T + 2 days)` and each service the interval `[T, T + 3 days)`. Call `PilotComparison.CheckOutput` separately for each observation. At T the complete series is visible. At day two distances must be null and confidence must be `Not verified` while eligibility remains true. At day three eligibility must also be false. A missing, historical-only or non-increasing reading withholds the whole direction. The evidence rows themselves remain unchanged.

These cases cover validation logic only. Testing database rollback, interrupted bulk copy, identity counters and duplicate rejection requires a disposable migrated target.


## Phase D · Isolated transaction rehearsal

The default is a rollback rehearsal. All rollback modes use the separate `FARELANG_REHEARSAL_TARGET` setting. They require a local, disposable user database named `FareLang99_Rehearsal`. Reserve that database exclusively for this test. Use a separate test login with access only to that disposable target. The importer checks the configured and connected database names and the server machine. It never creates, drops, truncates or reseeds a database.

For a later authorized run, provision a fresh schema-only copy from REV-02.02 for each independent exercise. Supply an isolated PostgreSQL fixture with the required selection and pilot data. Keep connection settings and any operational manifest outside Git. Use only the [synthetic manifest](fixtures/routes.fixture.txt) for the [local fixture procedure](fixtures/README.md).

| Mode | Expected behavior |
|---|---|
| No arguments | Validate, load all nine tables, reconcile both views and roll back. |
| `--rehearse-transit-failure` | Copy Routes then Trips, fail before identity writes, roll back and compare the complete baseline. |
| `--rehearse-failure` | Stop after copying both fare identity tables, roll back and return a failure. An earlier preflight failure does not exercise this checkpoint. |
| `--commit-fixture` | Use only `FARELANG_FIXTURE_COMMIT_TARGET` on `FareLang99_CommitTest`. A repeat must fail on the populated target. |
| `--commit` and `--commit-package` | Operational modes only. Reject both fixture databases, `FareLang99_Acceptance`, `FareLang119_Demo` and `FareLang99_LocalDemo` before connecting and again on the connected database. Never use either flag in a fixture exercise. |

Record the mode, checkpoint, aggregate counts, rollback acknowledgement and both identity change flags. A rollback can undo rows while leaving allocations behind. Treat this as a changed target even when the tables are empty. Stop and use a fresh migrated copy for the next rehearsal. Never reset an operational counter to make a retry pass.

If commit or rollback is unconfirmed, stop. Independently inspect migration history, all nine table counts, both counters and the last successful reconciliation before deciding how to recover. Never replay an operational import. Only the synthetic commit test deliberately repeats a successful fixture load to check rejection before writing.

Database checks above are pending. Offline transaction simulations exercise control flow only.
