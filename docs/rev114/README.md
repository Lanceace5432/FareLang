# Rider and administrator regression results

## Post-merge verification

Tested [revision at 84116cf](https://github.com/Lanceace5432/FareLang/commit/84116cf1fd4b34aff37b4fa8ab484ed6539bc20a) after #157 and #170 merged. Chrome 159.0.8154.59 ran on Windows with SQL Server LocalDB. The application tree matched revision. The screenshots below are from the earlier candidate runs and use masked account details.

| Check | Viewports in CSS pixels | Post-merge result |
| --- | --- | --- |
| Pilot and both guides | 1440 × 900, 390 × 844, 1366 × 900, 412 × 839 | The SQL API supplied 157 journeys. All 24 manual comparisons and both 50-row guides passed. |
| Admin and navigation | 1440 × 900, 390 × 844 | Passed on fresh isolated databases. Login, preview, validation, confirmed publication, stale HTTP 409, reload and sign-out worked. |
| Offline and mapped trips | 1440 × 900, 390 × 844, 1366 × 900, 412 × 839 | Missing and cached data, retry, reconnect, keyboard transfer and all 46 priced handoffs passed. The explorer checked 42,848 prices and 5,459 unpriced pairs. |
| Optional sample publication | 1440 × 900, 390 × 844 | Passed using the #158 fixture from a separate checkout. The saved discount estimate changed from ₱16 to ₱19.25 on reconnect and the selected trip stayed intact. |
| External reporting | 1366 × 900, 412 × 839 | The four handoffs sent the expected GET without query, body or referrer. LTFRB returned HTTP 403. Its external form remains unverified. |

The earlier pilot screenshots used fab7a7f and the administrator retest used 12bf0c8. Each admin walkthrough uses a new LocalDB database, a temporary administrator and synthetic fares.

## #104 · Trip selection and fare checks

The 1440 × 900 test compared 24 manual quotes with the active v1 guide rows for Regular, Student, Senior Citizen and PWD. Both 50-row guides and the 7 km quotes also passed at 1366 × 900 and 412 × 839.

| Fare class | 4 km | 7 km | 50 km |
| --- | --- | --- | --- |
| Traditional regular / discounted | ₱14.00 / ₱11.25 | ₱20.00 / ₱16.00 | ₱106.00 / ₱84.75 |
| Modern regular / discounted | ₱17.00 / ₱13.50 | ₱24.25 / ₱19.25 | ₱127.50 / ₱102.00 |

| Scenario | Expected outcome | Observed |
| --- | --- | --- |
| Distance validation | Accept 1 and 4.5 km. Reject 0.99, 50.01 and 4.55 km. | Passed. Invalid input hid the previous result and explained the range and step. [Distance quote](104-distance-1440.png) |
| Directed Modern trips | Use the matching path and apply the discount before rounding. | Passed. Plaza Lawton → PITX arrival was 11.997 km at ₱36.25 / ₱29.00. PITX departure → Plaza Lawton was 11.473 km at ₱35.00 / ₱28.00. [Phone result](trip-390.png) |
| Traditional and reversed stops | Match the forward path at Traditional rates. Reject the reversed arrival pair. | Passed. The unmatched Traditional fare cleared and the warning appeared. Modern explained its straight-line estimate. Identical stops prompted for two different stops. |
| Matrix eligibility | Reserve the matrix label for eligible verified journeys. | Passed. Both pilot directions were estimates. A browser-only verified 7 km fixture showed the matrix label. The fixture made no database changes. |
| Complaint link | Send only an anonymous GET from both quote flows. | Passed locally. No query, body or referrer was sent. The external site returned 403 on desktop and 307 then 403 on phone. The external form remains unverified. No complaint was submitted. |

## #106 and #114 · Administrator regression

| Scenario | Expected outcome | Observed at 1440 × 900 and 390 × 844 |
| --- | --- | --- |
| Login and recovery | Redirect protected pages to login. Reject incorrect credentials and clear the password. | Passed. Retrying reached the account and editor. [Desktop](login-error-1440.png) · [Phone](login-error-390.png) |
| Hidden Modern minimum | Submitting with zero on the hidden Modern form should focus the invalid amount before any write. | Passed. The Modern group reopened, the field received focus and no save request was sent. |
| Server validation | Reject a zero rate even if browser validation is disabled. | Passed after [12bf0c8](https://github.com/Lanceace5432/FareLang/commit/12bf0c8). On fab7a7f, a corrected rate kept its old warning. With two invalid rates, correcting one now leaves the other warning visible. Correcting both clears the summary. [Desktop](invalid-rate-1440.png) · [Phone](invalid-rate-390.png) |
| Confirmation | Keep both rates in one form and expose Save changes above the phone tabs. | Passed. [Desktop](confirm-1440.png) · [Phone](confirm-390.png) |
| Publication | Publish the corrected minimum and show confirmation. | Passed. The guide identified the new rates as app-published and omitted the audited PDF. [Desktop](published-1440.png) · [Phone](published-390.png) |
| Stale save | Refuse the older editor and provide a keyboard-accessible recovery path. | Passed. HTTP 409, functional skip link and reload with the winning ₱18.00 minimum. [Desktop](stale-1440.png) · [Phone](stale-390.png) |
| Sign-out | End the session and challenge further access. | Passed. Login reopened and the editor returned HTTP 302 to login. |

The separate [#123 SQL workflow](https://github.com/Lanceace5432/FareLang/blob/c3ad9a5/docs/rev123/README.md) reproduced all ten checkpoint rows on fab7a7f. Insert, edit, stale discard, discard, invalid save, publication, stale save, restart and restore all matched the original pilot evidence. After restart the calculator and guide showed v2. Restoring v1 created a draft and left v2 and its single audit row intact. These backend operations remain separate from the single Save changes page.

## #122 · Navigation and action inventory

| Role and page | Control and expected destination or result | Observed |
| --- | --- | --- |
| Visitor · Home | Logo / Home → top. Hero links → calculator or guide. How it works → steps. Ride chapters → guides or external sources. Sign in → login. | Internal links and fragments passed. External articles are references. |
| Visitor · Privacy and Error | Header, mobile navigation, skip link and Privacy footer → corresponding destinations. | Passed on both widths. |
| Rider · Calculator | Details → sheet. Selected Route → details. Origin / Destination → matching field. Location control hides in the expanded phone sheet. Passenger and vehicle controls update the quote. | Passed at 390 × 844. [Keyboard checks](https://github.com/Lanceace5432/FareLang/blob/fab7a7f/docs/rev105/README.md) also cover the two passenger groups. |
| Rider · Mapped trips | Open picker → select board and exit → use in calculator → focus price. Clear route resets the fare. | 65 directions present. All 46 priced handoffs passed. The remaining pairs without reliable paths were unpriced. Baclaran → Sucat Exit used bundled map data. |
| Rider · Distance and guides | Enter distance → inline dialog. Guide link → matching matrix. Jeepney selector → other guide. Close → calculator. | Passed. The standalone quote route returned 404. The LTFRB destination is reported above. |
| Rider · Offline | Empty client → explanation. Saved client → timestamp, warning and retry. Reconnect → fresh data, warning clears. | Passed at 390 × 844 and 1440 × 900. Only the anonymous calculator shell was cached. A separate database with no trips still supplied manual rates. |
| Signed out · Protected and retired paths | Protected pages → login. No request or approval navigation. Retired request paths → 404. | Passed for account, editor, preview pages, both request URL prefixes and the former request detail path. |
| Admin · Account and published fares | Manage published fares → editor. Cancel → public guide. Administrator link → account. Log out → login. | Passed. The HTML editor root redirects to Manage. Save changes posts the confirmed rates and reports success or errors. |
| Admin · Development preview | Traditional / Modern → preview editor → preview result. No publication. | Passed. Preview showed the development message and did not change the ₱14 minimum. No separate workflow pages were restored. |

## Sample SQL retest for #104, #106, #107 and #122

Tested on Windows in Chrome 159.0.8154.59 with `revision` at `8eb1452`, the #157 application at `12bf0c8` and the #158 fixture. The fixture adds 12 synthetic journeys to the 157 pilot journeys. Each administrator run used its own database.

| Issue | Expected outcome | Observed |
| --- | --- | --- |
| #104 | Live manual quotes match both guides. The return trip uses the return distance. | All 24 comparisons passed at 1440 × 900. Both 50-row guides passed at 1366 × 900 and 412 × 839. Sample Market → Sample Terminal cost ₱20 for 7 km and the return cost ₱22 for 8 km. The check waits for a live price on repeat visits. |
| #106 | Invalid input stays unpublished. One confirmed save wins and the older editor can recover. | Passed at 1440 × 900 and 390 × 844. Login, cancel, preview, validation, Save changes, stale HTTP 409, reload and sign-out passed. The separate pilot and sample runs each passed all ten #123 SQL checkpoints. |
| #107 | A rider offline during publication keeps the earlier quote. Reconnecting updates it without changing the stops or passenger type. | The saved discount fare stayed at ₱16. Reconnecting fetched v2 and showed ₱19.25 on the same trip with a ₱24 regular fare. The saved response matched the live API, and the warning cleared. [Desktop](sample-reconnected-1440.png) · [Phone](sample-reconnected-390.png) |
| #122 | Internal links, fragments and form controls work. Protected pages require sign-in and retired paths stay unavailable. | Passed on both widths. Both reporting paths sent the expected external GET without a query, body or referrer. LTFRB returned 403 on desktop and after a 307 on mobile. Its form remains unverified. |

The standard run below works independently of #158. For the optional sample test, run `node scripts/check-workflows-114.cjs --sample` when the fixture is present. If #158 is in a separate checkout, pass its directory as the next argument, for example `node scripts/check-workflows-114.cjs --sample ../FareLang-sql`. The application always builds from the current repository. Only the sample loader and SQL fixture come from that checkout.

For read-only rider tests, start `node ../FareLang-sql/scripts/check-sql-123.cjs --serve-sample` from the current repository and run these in a second terminal.

~~~powershell
node scripts/check-rider-104.cjs http://localhost:5125
node scripts/check-public-site.cjs http://localhost:5125 --sample
node scripts/check-mapped-fares.cjs http://localhost:5125
node scripts/check-offline-107.cjs http://localhost:5125
node scripts/check-ltfrb.cjs http://localhost:5125
~~~

## Reproduce

Use Chrome, Node.js with Playwright Core, .NET 10, SQL Server LocalDB and sqlcmd. Restore the solution first. The admin script creates and removes its own test databases. The rider script expects the initial two-direction SQL pilot served locally. It only reads data. Set `RIDER_SCREENSHOTS=1` to capture rider evidence.

~~~powershell
dotnet restore FareLang/FareLang.slnx
node scripts/check-workflows-114.cjs
node scripts/check-rider-104.cjs http://localhost:5157
node scripts/check-public-site.cjs http://localhost:5157
node scripts/check-mapped-fares.cjs http://localhost:5157
node scripts/check-offline-107.cjs http://localhost:5157
~~~

The optional LTFRB check in #157 uses Playwright Core and opens the external page. It never submits a complaint. [Calculator, offline and SQL reproduction steps](https://github.com/Lanceace5432/FareLang/blob/fab7a7f/docs/rev90/merge-checks.md) include the separate zero-trip setup.

## Cross-checks

The combined solution with #157 at 12bf0c8 and [#170](https://github.com/Lanceace5432/FareLang/pull/170) passed 362 .NET tests, including the 30 new NUnit input cases. The [two-context test in #161](https://github.com/Lanceace5432/FareLang/blob/776e8ac/FareLang/FareLang.Tests/DraftChangeNUnitTests.cs#L120-L150) checked a teammate's edge case. Both an edit and a discard from the stale tracked context preserved the winning draft. The browser retest covered a stale publication separately.

For #124, this is dreinotfound's walkthrough. [Adelaine's four matching captures](https://github.com/Lanceace5432/FareLang/blob/e6528e2/docs/rev124/adelaine/HANDOFF.md) independently cover login and the hidden-rate case on fab7a7f at 1366 × 768 and 375 × 812. Her other 19 screenshots cover earlier builds.

## Separate import verification

The integrated workflow retest is complete. The approved-import checks in #90 and #123 still need #120 and the matching browser and redacted SSMS evidence. A separate read-only database check must confirm a non-default imported route. The bundled explorer and sample data cannot establish that.
