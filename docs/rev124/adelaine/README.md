# Rider and administrator walkthroughs

**Both viewports passed on [revision 067b068](https://github.com/Lanceace5432/FareLang/commit/067b0683eaabce49de437a2493e8857ad4ae0eb0).** Recorded for adelaineentac on 18 December 2026 for [#124](https://github.com/Lanceace5432/FareLang/issues/124). Chrome 159.0.8154.59 on Windows, Playwright Core 1.66.0, desktop 1366 × 768 and emulated touch 375 × 812 at scale 1. These are automated walkthroughs. Phone captures use emulation.

## Rider · Frontend demo

The existing `Issue-124-Rider-Evidence-067b068.zip` supplied all ten rider images. Each original PNG matched the [SHA-256 manifest](evidence-checksums.csv) and the expected dimensions. The run verified that `/api/routes` reported `demo`. Non-local requests were blocked to exercise the map fallback. These amounts come from the in-memory demo. The rider check did not access SQL Server or exercise sign-in.

| Expected interaction | Observed result on both screens | Desktop | Phone |
| --- | --- | --- | --- |
| Skip the header, enter an unknown origin, then correct it | Tab and Enter reached main content. Leaving the field showed a written error. Cubao cleared the message and invalid state. | [Error](invalid-stop-1366.png) | [Error](invalid-stop-375.png) |
| Select Quiapo, Modern and Discounted | Arrow keys changed the options. The trip showed 10 km, ₱25.00 and “Demo only”. On the phone, Escape returned focus to Trip details. | [Trip](trip-1366.png) | [Trip](trip-375.png) |
| Submit 51 km, then correct to 10 km | The browser blocked 51 km. Modern and Student returned ₱31.50 regular, ₱6.50 discount and ₱25.00 final. | [Quote](quote-1366.png) | [Quote](quote-375.png) |
| Follow View fare matrix and open Fares by stop | Modern row 10 and Quiapo from Cubao agreed with the quote. Escape returned focus to the dialog opener. | [By stop](by-stop-1366.png) | [By stop](by-stop-375.png) |
| Switch guides and return to the calculator | Both guides had 50 rows. End reached Traditional row 50 with ₱106.00 regular and ₱84.75 discounted. Calculate fare returned to the calculator. | [Table](traditional-1366.png) | [Table](traditional-375.png) |

The Bootstrap rider pages kept labels and feedback alongside the relevant controls. The quote form and result fit side by side on desktop and stacked on the phone. The phone navigation remained below the result. No captured page had horizontal document overflow. No broken destination, local HTTP error or uncaught page error was recorded along these paths.

To reproduce on the tested commit, launch the `frontend` profile on localhost. Use a separate copy of [the original rider check](../../../scripts/check-rhea-124.cjs) with the viewport pairs above, a fresh output directory and a Playwright route that permits only the local origin. Keep the checked-in images intact. To verify the supplied images without another run, use PowerShell from the repository root.

```powershell
$folder = 'docs/rev124/adelaine'
Import-Csv "$folder/evidence-checksums.csv" | ForEach-Object {
    if ((Get-FileHash -LiteralPath (Join-Path $folder $_.Name)).Hash -ne $_.SHA256) {
        throw "Checksum mismatch for $($_.Name)"
    }
}
```

## Administrator · SQL Server application

The Development app used a new, uniquely named database on the dedicated `FareLang124_Test` LocalDB instance with the EF migration and sample fares. The app built with zero errors or warnings. An ephemeral local test account was used. Login inputs and the account label were masked during capture. The gray rectangles are redactions.

| Expected interaction | Observed result on both screens | Desktop | Phone |
| --- | --- | --- | --- |
| Visit protected Manage while signed out and correct an invalid login | The browser redirected to Login. Email and Password had labels and accepted keyboard focus. The generic error cleared the password field. Correcting it opened the administrator account. | [Feedback](login-error-1366.png) | [Feedback](login-error-375.png) |
| Navigate to Manage published fares and correct an invalid rate | All seven visible fields had labels and linked feedback. Zero blocked Compare rates and focused Traditional base fare. Correcting it to 16 displayed six comparison rows. The 4 km regular and discounted pair changed from 14.00 / 11.25 to 16.00 / 12.75 in preview. | [Comparison](comparison-1366.png) | [Left](comparison-375.png) · [Right](comparison-right-375.png) |
| Open Publication history, return to Manage, sign out and revisit Manage | Version 1 remained effective. Manage fares returned to the editor. The account link or phone Admin tab led to Sign out. The protected URL redirected to login again. | [History](history-1366.png) | [History](history-375.png) |

**Phone usability finding.** The comparison table was 370 px wide inside a 308 px region. Tab focused the table region and Right Arrow revealed the remaining 62 px, including the full Proposed column. The page itself stayed within the viewport. A horizontal scroll cue would make the hidden values easier to discover. No dead end was found on the tested paths.

### Reproduction and persistence check

1. Use [the tested commit](https://github.com/Lanceace5432/FareLang/tree/067b0683eaabce49de437a2493e8857ad4ae0eb0) and the [local setup guide](../../../README.md). Use a new isolated LocalDB test catalog, Windows authentication and a temporary administrator. Use `--migrate` only on that newly created empty catalog. Launch the Development app on loopback.
2. In fresh Chrome contexts at each viewport, open `/Admin/FareMatrix/Manage`. Follow the table using Tab and Enter. For the preview use 1 January 2030, synthetic source and note text and the sample rates except for the Traditional base fare. Choose Compare rates. Leave Save draft and Restore untouched.
3. Compare the database before the walkthrough and after each viewport. The following query returned **1 version, 2 rules, 0 audits and 0 drafts** at all three checks. No browser exceptions or local HTTP errors occurred.

```sql
SELECT (SELECT COUNT(*) FROM farelang.FareMatrixVersions) AS Versions,
       (SELECT COUNT(*) FROM farelang.FareRules) AS Rules,
       (SELECT COUNT(*) FROM farelang.FarePublications) AS Audits,
       (SELECT COUNT(*) FROM farelang.FareMatrixVersions WHERE Status = 0) AS Drafts;
```

The preview did not publish or save a draft. See the [team evidence index](../README.md) for the separate SQL write, restart and recovery runs. The proposed interface in #157 changes routes, so these screenshots describe the tested revision only.


## Integration follow-up

[PR #152](https://github.com/Lanceace5432/FareLang/pull/152) added a maximum fare check after the initial walkthrough. This follow-up used the Development app on revision `8bf2e25` with #160 and #161 in a local integration worktree. Its application and test sources matched [merged revision 776e8ac](https://github.com/Lanceace5432/FareLang/commit/776e8ace7359ca5412116d690f7ca1b6879f9a53). A newly created SQL Server LocalDB test catalog supplied the sample rates.

**Passed at [1366 × 768](fare-limit-1366.png) and [375 × 812](fare-limit-375.png).** In the editor above, enter `10000000000000000` for Traditional base fare and activate Compare rates. The field displayed the maximum of 9,999,999,999,999,999.99 and no preview appeared. Correcting the amount to 16 and pressing Enter on Compare rates cleared the error and displayed six rows. The phone error wrapped within the field. At the captured scroll position the phone navigation partially covered the bottom of the buttons. Keyboard submission worked. Check touch clearance on the final integrated form.

The SQL counts remained one version, two rules, zero audits and zero drafts. The rider UI was unchanged, so the original demo evidence still applies. This check does not cover the proposed #157 interface or the pending approved import.
