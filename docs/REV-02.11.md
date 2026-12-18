# REV-02.11 · Approved dataset reconciliation

[Issue #120](https://github.com/Lanceace5432/FareLang/issues/120) · Source and local SQL Server comparison completed 18 December 2026

## Decision

**Coverage passed on the frozen [#99 result](https://github.com/Lanceace5432/FareLang/issues/99#issuecomment-7845183874).** The [#172 report](https://github.com/Lanceace5432/FareLang/pull/172) matched all 2,924 transit keys and their relationships, including every ordered visit. The independent comparison matched all 10,763 typed values across the nine tables and two views. There were zero missing, extra, duplicate or changed rows and zero orphaned references. The owner accepted a fresh restricted `sqlcmd` session for #99 because SSMS was unavailable.

Use this result for [#103 reconciliation](REV-02.08.md). Keep the destination frozen and perform edits only on the separate verified copy. On any discrepancy, preserve the evidence and investigate before deciding on a correction. **Do not replay the transfer.**

## Source evidence

The approved scope comes from the [#98 inventory](https://github.com/Lanceace5432/FareLang/blob/d2bdedd/docs/REV-02-03-supabase-inventory.md). The original private archive matched the [BE-04 checksum](https://github.com/Lanceace5432/FareLang/blob/067b0683eaabce49de437a2493e8857ad4ae0eb0/docs/BE-04.md). The UTF-8 manifest contains the original 65 distinct route IDs in archive order, including 63 Modern candidates and two historical electric directions.

- Archive SHA-256 `838f1123ed5cd720d11c5205e3c7ad947f7d5b47c040d7ecebfda21975a41b91`
- Manifest SHA-256 `443139341cc6b085c00ceac73a687471ee94d635a2f723cfa1a7cf9f74c199a3`

At 07:07:50.205646 UTC the read-only snapshot matched all 2,924 archive records by primary key and field value. No selected additions, changed rows, missing rows or records leaving scope were found. The route name, description and ID screen flagged zero possible additional services. That screen cannot establish service classification for every outside route.

A restricted reader checked the approved PostgreSQL copy against all 2,953 reference rows and both 26-row projections. The [earlier rehearsal](REV-02.04.md#what-the-handoff-establishes) rolled back and failed its identity check with SQL 51004. The results below use the subsequent acknowledged #99 transfer.

| Physical table | Selected | Verified disposition |
|---|---:|---|
| FareMatrixVersions | 1 | Published version 1 effective 2026-09-28. Original creator, creation time, update time and revision are null. |
| FareRules | 2 | Both reference the version. Traditional 14.00 base and 2.00/km, Modern 17.00 and 2.40/km. |
| FarePublications | 0 | Preserve the published version without manufacturing an audit row. |
| Routes | 65 | Exact manifest membership, names and descriptions. |
| Trips | 65 | One per approved route with original links. |
| Stops | 1,152 | All referenced stops, retaining original names and double-precision coordinates. |
| StopTimes | 1,642 | Original composite keys and ordered visits, giving 26,971 forward pairs. |
| TripDistanceReadings | 26 | Both pilot fingerprints match. All readings are Estimated and unreviewed. Preserve source, method and null independent source, reviewer, review time and expiry. |
| TripServiceReviews | 0 | No current or historical service approval rows in scope. |
| **Total** | **2,953** | **Zero duplicate selected primary keys or orphaned references found.** |

Of the 90,777 transit rows in [the inventory](REV-02-03-supabase-inventory.md), 87,853 fell outside the approved route set. These were 1,717 unrelated routes, 1,864 trips on those routes, 4,858 stops unused by approved trips and 79,414 visits on excluded trips. No distance readings or service reviews were excluded. Accounts, applications, credentials and PostgreSQL migration history are outside the [transfer contract](REV-02.04.md#transfer-contract) and these counts. The two derived views add no physical rows.

## Pilot checks and #103 handoff

Both directions matched the [pinned trip fingerprints](../tools/FareLang.Transfer/PilotComparison.cs) recomputed over sequence, stop ID, name and coordinates. Plaza Lawton to PITX had 14 visits ending at 11.997 km. PITX to Plaza Lawton had 12 ending at 11.473 km. Both stored series start at zero and increase strictly. These are unreviewed map estimates. Both views returned 26 null distances and 26 `Not verified` labels each. All 26 reviewed eligibility flags were false.

The [#99 restart check](REV-02.04.md#recorded-result) reproduced the comparison. The separate application copy also matched the reference. Its public API projects 25 distinct pilot stops and 157 forward journeys across the two directions. The 26,971 forward pairs cover all 65 trips.

## Reproduce the checks without a database

From the repository root in Windows PowerShell 5.1, run the synthetic checks.

```powershell
powershell.exe -NoProfile -File .\scripts\Test-TransitScopeReport.ps1
if ($LASTEXITCODE) { throw 'Transit report checks failed' }
dotnet run --project tools/FareLang.Transfer.Offline
if ($LASTEXITCODE) { throw 'Transfer checks failed' }
```

The [report tests](../scripts/Test-TransitScopeReport.ps1) passed three digest checks, accepted a 200-unit identifier and rejected 21 invalid inputs. All 456 offline transfer checks passed.

The approved snapshot had no expired approvals. The [synthetic expiry checks](../tools/FareLang.Transfer.Offline/ValidationChecks.cs) reject stale distances, stale eligibility and false confidence. When one reading expires, the view withholds distances for the whole direction. When a service approval expires, the service loses fare eligibility. A [verified matrix fare](../FareLang/FareLang/Services/RouteSnapshot.cs) requires both eligible service and verified distance. Use the [SQL view expiry test](REV-02.02.md#test-the-two-views) only on an empty disposable fixture.

## Reproduce the private read-only comparison

After [verifying the original ZIP](REV-02.04.md#verify-the-approved-zip-locally), use its unchanged `Approved` directory containing `SHA256.csv` and `tables`. Supply the package manifest digest from the independent custody receipt. The route file hash above identifies only the route list. Keep the package, rendered SQL, private digests and raw records outside Git.

```powershell
$package = Read-Host 'Private Approved directory'
$pin = Read-Host 'SHA-256 of Approved/SHA256.csv from the separate receipt'
$folder = Read-Host 'Existing private directory outside Git'
$file = Join-Path $folder 'TransitScope-120.sql'
powershell.exe -NoProfile -File .\scripts\New-TransitScopeReport.ps1 -Package $package -ManifestSha256 $pin -OutputFile $file
if ($LASTEXITCODE) { throw 'Stop. Do not use an earlier report.' }
```

The [generator](../scripts/New-TransitScopeReport.ps1) verifies the four transit files and renders the [SQL template](../scripts/TransitScope.sql.in) without connecting to a database. With the independent reader, confirm the exact frozen #99 destination and run the generated batch in a fresh session. Require both result sets, the final success message and no errors. Compare the trip, visit and pair totals and both direction endpoints above. The digest covers identifiers, links and order. Use the independent #103 field comparison for coordinates, names, timestamps, confidence, precision and expiry.
