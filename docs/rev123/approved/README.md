# SQL Server verification on the approved data

On 19 December 2026, all ten browser and database checkpoints passed on [revision 1068283](https://github.com/Lanceace5432/FareLang/commit/106828339680ba3e718791398b8af3b1d739d452). Chrome 159 ran on Windows against SQL Server LocalDB. The application includes [#182](https://github.com/Lanceace5432/FareLang/pull/182). This run covers [#90](https://github.com/Lanceace5432/FareLang/issues/90) and [#123](https://github.com/Lanceace5432/FareLang/issues/123).

## Baseline

[Issue #99](https://github.com/Lanceace5432/FareLang/issues/99#issuecomment-7845183874) completed the one-time transfer. [PR #184](https://github.com/Lanceace5432/FareLang/pull/184) documented [10,763 matching values](https://github.com/Lanceace5432/FareLang/blob/b9f60787ebb164d7f12066df2fd316e012a38a38/docs/REV-02.08.md), [transit coverage](https://github.com/Lanceace5432/FareLang/blob/b9f60787ebb164d7f12066df2fd316e012a38a38/docs/REV-02.11.md) and [SQL-only app checks](https://github.com/Lanceace5432/FareLang/blob/b9f60787ebb164d7f12066df2fd316e012a38a38/docs/REV-02.12.md). We used those results as the reference. This run did not repeat the import or the full source comparison.

The private v1 backup matched its saved SHA-256 and passed SQL Server verification. A separate, disposable restore [passed the baseline](baseline.txt) with 2,953 physical rows across nine tables, 26 rows per view and all 26 pilot readings withheld. Only that restore received the publication test. A second read-only restore supported the public UI checks. The frozen target and shared application database stayed unchanged.

## Route coverage

The [coverage query](../verify-coverage.sql) returned [65 routes, 65 trips, 1,152 stops and 1,642 visits](coverage.txt). The database response at `/api/routes` contained 25 stops and 157 journeys. None qualified for a verified fare.

| Direction | Stored visits | Visits in reviewed view | API journeys | Browser result |
| --- | ---: | ---: | ---: | --- |
| Plaza Lawton → PITX | 14 | 14 | 91 | Outbound pilot estimate |
| PITX departure → Plaza Lawton | 12 | 12 | 66 | 11.473 km. Traditional rose from ₱29 to ₱33. Modern stayed at ₱35 regular and ₱28 discounted. |
| Baclaran → Sucat Exit | 38 | 0 | 0 | 13.316 km. Modern stayed at ₱39.25 regular and ₱31.50 discounted. |

The non-pilot estimate uses [bundled geometry and published SQL rates](https://github.com/Lanceace5432/FareLang/blob/106828339680ba3e718791398b8af3b1d739d452/docs/coverage-plan.md#modern-estimates). The earlier synthetic fixture exposed 703 journeys for this direction. The real SQL view exposes none. The browser result establishes mapped pricing only. The owner accepted this two-direction SQL scope for the non-pilot check. No review, eligibility or service rules changed.

| Chrome viewport | Pilot | Non-pilot |
| --- | --- | --- |
| Desktop 1440 × 900 before publication | [v1 fare](pilot-v1.png) | [v1 mapped estimate](bundled-v1.png) |
| Phone 390 × 844 after restart | [v2 fare](pilot-v2.png) | [v2 mapped estimate](bundled-v2.png) |

Both viewports loaded the saved pilot offline, warned about stale data and refreshed on reconnect. The guide and [4 km calculator](calculator.png) showed the new ₱18 base after restart.

## Publication and recovery

The [ten checkpoints and final version rows](checkpoints.txt) came from [verify.sql](../verify.sql) in a fresh `sqlcmd` session. The earlier SSMS screenshots in the [sample report](../README.md) cover different databases. The SSMS installation drive was unavailable. The owner accepted the redacted `sqlcmd` results in place of SSMS screenshots for this run under #90 and #123.

- An authenticated browser session created a ₱15 draft, changed it to ₱16 and rejected an outdated discard with HTTP 409. A current discard removed the draft.
- A zero rate triggered validation. The published v1 base remained ₱14 with no audit row.
- The editor published ₱18. A stale tab received HTTP 409. The restart retained v2 and exactly one audit row.
- Restoring v1 created draft v3 at ₱14. Published v2 stayed effective. Draft and restore operations used authenticated requests separate from the editor's **Save changes** action.

## Reproduce on a new disposable copy

1. Use a clean checkout of [the tested revision](https://github.com/Lanceace5432/FareLang/tree/106828339680ba3e718791398b8af3b1d739d452) with .NET 10, Node.js 22 or later, Playwright Core, Chrome, LocalDB and `sqlcmd`. Copy the [verification runner](https://github.com/Lanceace5432/FareLang/blob/fef3140bd762eb637eac389297c7e64e9681caa3/scripts/check-sql-123.cjs) and its [helpers](https://github.com/Lanceace5432/FareLang/tree/fef3140bd762eb637eac389297c7e64e9681caa3/scripts/samples) into the same paths there. The runner at `7dd96e2` supports samples only.
2. Generate a unique name in PowerShell with `$env:QA_TRANSIT_COPY = 'FareLang90_' + [guid]::NewGuid().ToString('N')`. Restore the verified v1 backup under that name using new files and no overwrite. Enable writes only on this disposable copy. Never rerun the importer or seed the restore.
3. Confirm [verify-import-99.sql](https://github.com/Lanceace5432/FareLang/blob/106828339680ba3e718791398b8af3b1d739d452/docs/verify-import-99.sql) returns `PASS | 2953 | 26` and compare [verify-coverage.sql](../verify-coverage.sql) with the counts above. Stop on a mismatch.
4. From the checkout root, with port 5123 free, run `node scripts/check-sql-123.cjs --transit-copy`. It checks the database name and restore history before writing. Each run requires a fresh restore.
5. Run [verify.sql](../verify.sql) on that same copy. Compare the ten rows and three versions. Share only aggregate results and redacted browser captures.
