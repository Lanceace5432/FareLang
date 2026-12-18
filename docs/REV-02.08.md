# REV-02.08 — Reconciliation and SSMS persistence

Draft for #103. **Hold cutover.** Adelaine prepared the source comparison and acceptance procedure. Rhea is continuing the independent SQL Server checks. The transferred-data comparison and restart evidence are pending.

## Compare before allowing application writes

Use the restricted verifier and protected #99 snapshot outside Git. Confirm the freeze point with the source owner. Record the target migration ID, EF Core ProductVersion and both identity counters against the #99 baseline before transfer. An empty table can still have an allocated identity. Verify the approved manifest, reference hashes and independent connection first. Run the private transfer runner's reconcile action on the frozen destination after a confirmed commit. Never use the importer as the independent check. Require zero missing, extra, duplicate or changed keys and values for each dataset. Compare exact coordinates, decimal amounts, microseconds, nulls, relationships, trip order, fingerprints, confidence and approval expiry. Compare both derived projections separately. Retain private differences and report only totals.

| Dataset in report order | Verified source | SQL Server |
|---|---:|---|
| Fare versions / rules / publication entries | 1 / 2 / 0 | Pending |
| Routes / trips / stops / ordered visits | 65 / 65 / 1,152 / 1,642 | Pending |
| Distance readings / service reviews | 26 / 0 | Pending |
| Physical total | 2,953 | Pending |
| Base / reviewed pilot visits | 26 / 26 | Pending |

The manifest excludes 87,853 unrelated records. Keep the legacy publication gap and all estimates unapproved. Compare both pilot directions, every visit in sequence and all timestamps against the frozen reference. Counts alone cannot establish equality.

## Reproduce persistence checks

After #100–102 integration and verified reconciliation, independently confirm an isolated acceptance copy matches the transferred data. Keep the transfer destination separate from the CRUD copy. The application needs its own restricted write identity on the copy. For [the report](Acceptance-103.sql), independently confirm read-only Windows permissions and visibility of every row. The script checks SELECT and direct write permissions on each object. Verify role memberships, row filters and indirect access separately.

Use a new SSMS query window with implicit transactions off. From the repository root the equivalent command is

~~~powershell
sqlcmd.exe -S 'lpc:.\SQLEXPRESS' -E -b -I -d FareLang99_Acceptance -i .\docs\Acceptance-103.sql
if ($LASTEXITCODE) { throw 'Stop and preserve evidence' }
~~~

Require all nine result sets. A STOP message, a missing result or any error invalidates the report, even if sqlcmd exits with zero. The script returns early if a transaction is already open so that the caller retains control of it. In SSMS use the same shared-memory endpoint and copy. Close the dedicated window after recording the results. Initially require the counts above, zero orphans, zero invalid visits or readings, zero reviewed readings and all 26 pilot visits withheld. Expect version 1 with two distinct rules, Traditional 14.00 + 2.00/km and Modern 17.00 + 2.40/km beyond 4 km, combined base 31.00 and rate 4.40. At 7 km compare regular and student quotes against Modern 24.25 / 19.25 and Traditional 20.00 / 16.00. No pilot estimate may qualify as a verified fare.

Run the #121 v1 route and quote checks before publishing. On the acceptance copy only, capture a fresh report after each step. Keep detailed outputs, timestamps and revision hashes private.

| Step | Required evidence |
| --- | --- |
| Create and reopen a draft | Two distinct rules, a revision hash, and unchanged v1 prices and audit count. |
| Edit, then retry from a stale session | A successful edit changes the hash and preserves creation time. A stale edit must leave the winning rates, update time and hash intact. |
| Discard and retry | The draft and both child rules disappear. Repeating the request leaves published rows intact. |
| Save and confirm a new draft | Publication clears the revision and adds one audit timestamp. Preserve the legacy v1 audit gap. |
| Restart and sign in again | Recheck both rules per version, effective dates, UTC timestamps, publication history and the effective public matrix. |

### Report regression checks

On a disposable database only, start a transaction and run the report in the same session with XACT_ABORT on, then off in a separate run. Each attempt should stop with XACT_STATE() = 1 and @@TRANCOUNT = 1. End each test transaction yourself. A principal with UPDATE on FareRules must fail the permission check. Compare two draft edits with Traditional/Modern bases 16/20 then 17/19 and rates 2.50/3.00 then 2.60/2.90. The sums stay the same. Require different per-type values and revision hashes.

LocalDB checks against the migration at `df5079e` reproduced the original identical totals and verified the new report, transaction guard and object-permission check separately on synthetic data. The named instance and actual Windows accounts still require verification. Record the integrated commit, UTC times, redacted before/after aggregates, discrepancies and reviewer before sign-off.

On any mismatch freeze writes, preserve evidence, keep the prior source authoritative and escalate. Resolve any divergent writes before switching back. Recover only to a fresh isolated destination from a proven backup. Never repair the original or replay into a populated target.
