# REV-02.08 — Reconciliation and SSMS persistence

Draft for #103 under #89. **Hold cutover.** Ace leads with Rhea and Adelaine. The transferred-data comparison and restart evidence are pending.

## Compare before allowing application writes

Wait for the single #99 commit acknowledgement, revocation of temporary writes and successful read-only SSMS baseline. #173 incorporates the importer from #162. Do not repeat the import. Coordinate with #120 in the same read-only window on the frozen destination.

Use the restricted verifier and protected #99 snapshot outside Git. Confirm the freeze point with the source owner. Check the migration ID, EF Core ProductVersion and both identity counters against the provisioning and transfer records. Verify each counter is at least the maximum imported ID and has room for the planned inserts. Verify the approved manifest, reference hashes and independent connection first.

Run the private transfer runner's reconcile action. Never use the importer as the independent check. Compare every field in both directions across all nine tables and each derived projection. Require zero missing, extra, duplicate or changed rows per dataset. Include exact coordinates, decimal amounts, microseconds, nulls, relationships, trip order, fingerprints, confidence and approval expiry. Retain private differences and report only totals.

| Dataset in report order | Verified source | SQL Server |
|---|---:|---|
| Fare versions / rules / publication entries | 1 / 2 / 0 | Pending |
| Routes / trips / stops / ordered visits | 65 / 65 / 1,152 / 1,642 | Pending |
| Distance readings / service reviews | 26 / 0 | Pending |
| Physical total | 2,953 | Pending |
| Base / reviewed pilot visits | 26 / 26 | Pending |

The manifest excludes 87,853 unrelated records. Keep the legacy publication gap and all estimates unapproved. Compare both pilot directions, every visit in sequence and all timestamps against the frozen reference. Counts alone cannot establish equality.

## Reproduce persistence checks

After #120 and the independent comparison pass, repeat the comparison on one separate acceptance copy. Keep the transfer destination frozen. The application needs its own restricted write identity on the copy. For [the report](Acceptance-103.sql), independently confirm read-only Windows permissions and visibility of every row. The script checks SELECT and direct write permissions on each object. Verify role memberships, row filters and indirect access separately.

Use a new SSMS query window with implicit transactions off. From the repository root the equivalent command is

~~~powershell
sqlcmd.exe -S 'lpc:.\SQLEXPRESS' -E -b -I -d FareLang99_Acceptance -i .\docs\Acceptance-103.sql
if ($LASTEXITCODE) { throw 'Stop and preserve evidence' }
~~~

Require all nine result sets. A STOP message, a missing result or any error invalidates the report, even if sqlcmd exits with zero. The script returns early if a transaction is already open so that the caller retains control of it. In SSMS use the same shared-memory endpoint and copy. Close the dedicated window after recording the results. Initially require the counts above, zero orphans, zero invalid visits or readings, zero reviewed readings and all 26 pilot visits withheld. Expect version 1 with two distinct rules, Traditional 14.00 + 2.00/km and Modern 17.00 + 2.40/km beyond 4 km, combined base 31.00 and rate 4.40. At 7 km compare regular and student quotes against Modern 24.25 / 19.25 and Traditional 20.00 / 16.00. No pilot estimate may qualify as a verified fare.

The report checks the original v1 and its missing audit entry (51403), route coverage including at least two visits per trip and 26,971 forward pairs (51404), and unreviewed evidence (51405) on every run. These checks allow additional drafts and publications. Compare the counts and all nine results against the expected stage, including the initial 1 / 2 / 0 fare counts before edits.

Capture the initial report and #121 cold v1 routes and quotes **before any edits**, including draft creation. On the acceptance copy only, capture a fresh report after each step. Keep detailed outputs, timestamps and revision hashes private.

| Step | Required evidence |
| --- | --- |
| Create and reopen a draft, then restart and reopen it | Two distinct rules, the same saved revision hash, and unchanged v1 prices and audit count. |
| Edit, then retry from a stale session | A successful edit changes the hash and preserves creation time. A stale edit must leave the winning rates, update time and hash intact. |
| Discard and retry | The draft and both child rules disappear. Repeating the request leaves published rows intact. |
| Save and confirm a new draft | Publication clears the revision and adds one audit timestamp. Preserve the legacy v1 audit gap. |
| Restart and sign in again | Recheck both rules per version, effective dates, UTC timestamps, publication history and the effective public matrix. |

### Report regression checks

On a disposable database only, start a transaction and run the report in the same session with XACT_ABORT on, then off in a separate run. Each attempt should stop with XACT_STATE() = 1 and @@TRANCOUNT = 1. End each test transaction yourself. A principal with UPDATE on FareRules must fail the permission check. Compare two draft edits with Traditional/Modern bases 16/20 then 17/19 and rates 2.50/3.00 then 2.60/2.90. The sums stay the same. Require different per-type values and revision hashes.

On a disposable synthetic fixture, first require all nine results for v1 alone, then with a draft and with a later publication. Test each fault separately. Swap the v1 rates or add a v1 audit entry and expect 51403. Change four non-pilot visit counts from `[6, 6, 33, 33]` to `[1, 13, 28, 36]` while retaining all stops. The same 78 visits and 1,086 pairs must still trigger 51404. Add an independent source to one estimate and expect 51405. Require no results on these failures.

Earlier LocalDB checks against the migration at `df5079e` covered the per-vehicle report, transaction guard and object-permission check on synthetic data. The new checks and named Windows session still require SQL Server execution. Record the integrated commit, UTC times, redacted before/after aggregates, discrepancies and reviewer before sign-off.

On any mismatch freeze writes, preserve evidence, keep the prior source authoritative and escalate. Resolve any divergent writes before switching back. Recover only to a fresh isolated destination from a proven backup. Never repair the original or replay into a populated target.
