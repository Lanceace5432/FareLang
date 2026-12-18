# REV-02.08 — Reconciliation and SSMS persistence

Draft for #103. **Hold cutover.** Only the approved PostgreSQL source has been verified. SQL Server comparisons and application persistence are pending.

## Compare before allowing application writes

Use the restricted verifier and protected #99 snapshot outside Git. Verify the approved manifest, reference hashes and independent connection first. Run the private transfer runner's reconcile action on the frozen destination after a confirmed commit. Never use the importer as the independent check. Require zero missing, extra, duplicate or changed keys and values for each dataset. Compare exact coordinates, decimal amounts, microseconds, nulls, relationships, trip order, fingerprints, confidence and approval expiry. Compare both derived projections separately. Retain private differences and report only totals.

| Dataset in report order | Verified source | SQL Server |
|---|---:|---|
| Fare versions / rules / publication entries | 1 / 2 / 0 | Pending |
| Routes / trips / stops / ordered visits | 65 / 65 / 1,152 / 1,642 | Pending |
| Distance readings / service reviews | 26 / 0 | Pending |
| Physical total | 2,953 | Pending |
| Base / reviewed pilot visits | 26 / 26 | Pending |

The manifest excludes 87,853 unrelated records. Keep the legacy publication gap and all estimates unapproved. Compare both pilot directions, every visit in sequence and all timestamps against the frozen reference. Counts alone cannot establish equality.

## Reproduce persistence checks

After #100–102 integration and verified reconciliation, independently confirm an isolated acceptance copy matches the transferred data. Use a local read-only Windows identity with visibility of every row. From repository root in a fresh session run

~~~powershell
sqlcmd.exe -S 'lpc:.\SQLEXPRESS' -E -b -I -d FareLang99_Acceptance -i .\docs\Acceptance-103.sql
if ($LASTEXITCODE) { throw 'Stop and preserve evidence' }
~~~

In SSMS use the same shared-memory endpoint and copy. Compare each report manually. Initially require the counts above, zero orphans, zero invalid visits or readings, zero reviewed readings and all 26 pilot visits withheld. Expect version 1 with two distinct rules, combined base 31.00 and rate 4.40. At 7 km compare regular and student quotes against Modern 24.25 / 19.25 and Traditional 20.00 / 16.00. No pilot estimate may qualify as a verified fare.

Through the application on this copy only, create a two-rule draft, read it back, edit, attempt a stale edit and discard. Require revision changes on saves, rejection of stale requests, both children removed on discard and no changes to published rows. Publish a new draft and require exactly one new audit entry. Recheck in SSMS after each step and after a cold restart. Verify effective dates and the public matrix. Record the tested commit, UTC times, before/after aggregates, hashes, discrepancies and reviewer here after redaction.

On any mismatch freeze writes, preserve evidence, keep the prior source authoritative and escalate. Resolve any divergent writes before switching back. Recover only to a fresh isolated destination from a proven backup. Never repair the original or replay into a populated target.
