# #124 handoff for Andrey

**Use the four screenshots below for the [#157 build at fab7a7f](https://github.com/Lanceace5432/FareLang/commit/fab7a7facba763cdbd2db2cc6b85a5f3727fa5f2).** The earlier [19 captures](README.md) document previous versions. The standalone quote, history and comparison screens in those images have changed. Keep the build labels with the screenshots.

## Administrator keyboard check on fab7a7f

Chrome 159.0.8154.59 on Windows, Playwright Core 1.66.0, Development application, fresh isolated SQL Server LocalDB catalog with sample fares. The phone used touch emulation. The candidate contains revision `8eb1452`. This report predates integration. See the [current verification and open release checks](../README.md) for the merged application.

| Result | Desktop 1366 × 768 | Phone 375 × 812 |
| --- | --- | --- |
| Protected editor redirected to login. A failed login cleared the password and focused the generic error. Correcting the credentials opened the account. | [Login feedback](candidate-login-1366.png) | [Login feedback](candidate-login-375.png) |
| The skip link focused the editor. An invalid hidden rate brought its vehicle group back into view. After correction both controls were visible at the bottom of the page. | [Editor](candidate-editor-1366.png) | [Editor](candidate-editor-375.png) |

### Reproduce without publishing

1. On an isolated test instance, open `/Admin/FareMatrix/Manage` while signed out. Check login feedback with a temporary test account, then sign in and choose **Manage published fares**.
2. Activate **Skip to main content**. Tab to Jeepney type and select Modern. Supply a valid future date, source and reason. Enter zero for Modern minimum fare, then switch to Traditional.
3. With the invalid value still present, check confirmation and press Enter on **Save changes**. The browser blocked submission, restored Modern and focused its minimum fare. The test also intercepted the save endpoint as a safeguard and observed zero requests to it.
4. Correct the Modern minimum to 17. The form became valid. Clear confirmation. Tab to **Save changes** and scroll to the bottom. At 375 × 812 the button ended at y=717 and navigation began at y=742. The earlier overlap was not present at this position.
5. Shift+Tab to **Cancel** and press Enter. Both runs reached `/FareMatrix/Traditional`. The desktop check initially expected the shorter route. The controller accepts both paths. After correcting the test expectation, the return path passed. Return through the account link or phone Admin tab, sign out and revisit Manage. Both runs returned to login.

**Both widths passed.** No page overflow at capture, local HTTP errors or uncaught page errors. Counts stayed at one version, two rules, zero drafts and zero audits. No fare was saved or published. Login inputs and the account label were masked. This verifies keyboard use and button clearance at the tested scroll position. It does not establish physical-device touch behavior.

## Evidence ready to reuse

| Need | Evidence | Limit |
| --- | --- | --- |
| #124 team and Git evidence | [Branch, PR and contributor index](https://github.com/Lanceace5432/FareLang/blob/75fbd41/docs/rev124/README.md) and [#163](https://github.com/Lanceace5432/FareLang/pull/163) | Individual sign-off stays with each contributor. |
| #105 rider layout and keyboard | [Merged checks](https://github.com/Lanceace5432/FareLang/blob/8eb1452/docs/rev105/README.md) and [our demo walkthrough](README.md) | Frontend demo, synthetic stops, no authenticated rider data. |
| #114 offline, reconnect and missing data | [Candidate results](https://github.com/Lanceace5432/FareLang/blob/fab7a7f/docs/rev90/merge-checks.md) and [offline screenshots](https://github.com/Lanceace5432/FareLang/blob/fab7a7f/docs/rev107/README.md) | Andrey reported 65 directions, 46 calculator handoffs, empty-route quotes and offline recovery. The non-pilot example used bundled data. |
| #122 navigation | Login → account → editor → Cancel → Traditional → account → logout was exercised above. [Shared navigation](https://github.com/Lanceace5432/FareLang/blob/fab7a7f/FareLang/FareLang/Views/Shared/_PublicNavigation.cshtml) has a main-content target on the account, editor, conflict, calculator and guide views. | Static review found no links to retired account-request, review, standalone quote or history pages in the candidate Razor views. The [role inventory](https://github.com/Lanceace5432/FareLang/issues/122#issuecomment-7839776603) covers the remaining candidate paths. |
| #123 writes, persistence and recovery | [Pilot browser and SSMS evidence](https://github.com/Lanceace5432/FareLang/blob/8f8f09d/docs/rev123/README.md), [#160 SQL checkpoints](https://github.com/Lanceace5432/FareLang/pull/160), [#161 competing sessions](https://github.com/Lanceace5432/FareLang/pull/161) and [#165 publication checks](https://github.com/Lanceace5432/FareLang/pull/165) | The pilot and SQL fixtures are separate from the approved import. #161 used SQLite. |

## Follow-up recorded on the candidate build

**Later evidence.** Andrey’s [workflow report and 12 screenshots](https://github.com/Lanceace5432/FareLang/blob/d6db262/docs/rev114/README.md) cover the SQL pilot and navigation inventory. The corrected-rate feedback fix in `12bf0c8` passed at 1440 × 900 and 390 × 844. The external LTFRB destination returned 403. Our four captures predate the fix.

**Can proceed before migration.** Review #157 and #158, gather the remaining personal walkthrough and team sign-offs, and finish the private-history review. The repository still returned HTTP 404 signed out. Only the owner can decide visibility. Recheck signed-out access before submission.

**Requires the approved import.** For #123, verify a non-default imported route in the browser against redacted SSMS results after #106 and #120 using the [read-only coverage query](https://github.com/Lanceace5432/FareLang/blob/8f8f09d/docs/rev123/verify-coverage.sql). The ten pilot checkpoints matched, but the pilot had no imported visits for the non-default example. The bundled route and synthetic pilot cannot substitute for this check. Reconcile changed routes after integration and finish the team review before the final revision-to-main PR.
