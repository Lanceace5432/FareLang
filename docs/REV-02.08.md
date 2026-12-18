# REV-02.08 · SQL Server reconciliation and persistence

[Issue #103](https://github.com/Lanceace5432/FareLang/issues/103) · [Coverage and exclusions](REV-02.11.md) · [Local app checks](REV-02.12.md) · [Inspection query](Acceptance-103.sql)

**Recommendation — use the verified local SQL Server copy for FareLang.** Keep the original [#99 transfer](REV-02.04.md) frozen and retain the backup. The separate test publication below belongs only to an isolated verification instance. No hosted cutover, full PostgreSQL restore or source retirement was performed.

## Independent comparison

On 18 December 2026 UTC, a restricted reader reran the [baseline](verify-import-99.sql), [#120 transit report](../scripts/TransitScope.sql.in) and an independent typed comparison against the read-only #99 result. The same checks passed on a fresh restore of the checksum-verified SQL backup before any app edits. The original #99 verification used the separate custody receipt. This recheck used the previously verified frozen result as the reference for the local handoff files.

| Dataset | Approved | Frozen | Fresh restore |
|---|---:|---:|---:|
| Fare versions / rules / publications | 1 / 2 / 0 | 1 / 2 / 0 | 1 / 2 / 0 |
| Routes / trips | 65 / 65 | 65 / 65 | 65 / 65 |
| Stops / ordered visits | 1,152 / 1,642 | 1,152 / 1,642 | 1,152 / 1,642 |
| Distance readings / service reviews | 26 / 0 | 26 / 0 | 26 / 0 |
| **Physical rows** | **2,953** | **2,953** | **2,953** |
| Base / reviewed view rows | 26 / 26 | 26 / 26 | 26 / 26 |

Both databases returned `PASS 2953 26`. All 10,763 typed values matched in each comparison, with zero missing, extra, duplicate or changed rows. Both identity counters had headroom. All 65 trip sequences, 26,971 forward pairs and all 26 withheld estimates matched. [#120](REV-02.11.md) accounts for the other 87,853 transit records. The original published v1 has no audit entry.

To reproduce the independent comparison, verify the approved ZIP against the separate custody receipt and use its private table and comparison CSVs. In a consistent read transaction, index each file by its complete mapped key, preserving nulls and rejecting duplicates. Read each [mapped SQL object](REV-02.04.md#transfer-contract), remove each matching key exactly once and require an empty index at the end. Compare every column, including exact floating-point coordinates, monetary decimals, UTC timestamps, visit sequences, fingerprints, confidence and approval expiry. Verify the two identity counters against the highest imported IDs. Keep row details and private hashes outside Git.

## Recorded persistence checks

The Release app at `97427b7` ran on SQL Server 2025 LocalDB. Between 15:54 and 15:59 UTC, each checkpoint used a new restricted SqlClient session with pooling disabled. The owner accepted these SQL results in place of interactive SSMS because its installation drive was unavailable. The same query runs in SSMS. All nine result sets were checked at each stage.

| Action | Versions / rules / audits | Observed result |
|---|---:|---|
| Cold start before edits | 1 / 2 / 0 | v1 effective 2026-09-28, Traditional 14 + 2/km and Modern 17 + 2.40/km beyond 4 km. |
| Create, reopen and retry creation | 2 / 4 / 0 | Draft with bases 16 and 20 and rates 2 and 3. Duplicate creation returned 409. |
| Restart and sign in again | 2 / 4 / 0 | Prior ticket rejected. Draft revision, timestamps, rules and public v1 prices unchanged. |
| Save from one session | 2 / 4 / 0 | Traditional base became 18. Revision and update time changed, creation time stayed fixed. |
| Stale save and stale discard from a second session | 2 / 4 / 0 | Both returned 409. The complete winning report stayed identical. |
| Discard, then repeat | 1 / 2 / 0 | Both children disappeared with the draft. Retry returned 409. Both reports matched baseline. |
| New draft, confirm publication and retry discard | 2 / 4 / 1 | v2 effective 2026-12-18, bases 18 and 20, rates 2 and 3. Revision cleared, audit time equalled update time. Discard returned 409. |
| Restart and sign in again | 2 / 4 / 1 | Identical published report, both versions intact, only v2 audited. [Four public quotes](REV-02.12.md) changed as expected. |

Zero orphaned trips, rules or audits, invalid visits or readings, or reviewed readings appeared at any checkpoint. Both views retained 26 visits and all eligibility flags stayed false. The report rejected the frozen catalog with error 51400 and the application login with 51401.

## Repeat on an isolated copy

1. Use a separate private LocalDB instance or local SQL Express and a fresh verified restore named `FareLang99_Acceptance`. Confirm the instance as well as the name. Keep the running app copy and frozen database out of the test. Never rerun the importer.
2. Give the app only the required reads and fare writes on the test copy. Give an independent verifier SELECT and VIEW DEFINITION with no write roles or indirect write access. Confirm unfiltered visibility. Use a fresh SSMS window with implicit transactions off or run the following from the repository root with the restricted Windows verifier.

```powershell
# For LocalDB use the dedicated test instance. For Express use lpc:.\SQLEXPRESS.
$instance = Read-Host 'Verified local test instance'
sqlcmd.exe -S $instance -E -b -I -d FareLang99_Acceptance -i .\docs\Acceptance-103.sql
if ($LASTEXITCODE) { throw 'Stop and preserve evidence' }
```

3. Require all nine results. A STOP message, incomplete output or error invalidates a checkpoint. The report checks the session, v1 and its audit gap, trip coverage and unreviewed readings. Compare all other counts and individual rates against the table above. Capture the [cold v1 checks](REV-02.12.md) before creating a draft. Repeat after each action and restart. Compare revision fingerprints and UTC timestamps privately.
4. For disposable-fixture regression checks, confirm the report refuses an existing transaction without ending it, rejects an UPDATE-capable reader and catches modified v1 rules (51403), a one-visit trip (51404) and a falsely reviewed reading (51405).

**Recovery.** On any unexplained mismatch, stop writes and preserve the reports. Keep the last verified baseline and reconcile any later writes before switching databases. Restore a proven backup to a fresh isolated destination and repeat comparison. Never repair the original in place or replay the transfer.
