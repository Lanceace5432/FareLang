# Lawton–PITX pilot review

**15 December 2026 · 26 draft readings in Supabase · 0 approved**

The shared project already has the schema and estimates. Do not repeat installation, import or staging there. The [original view](route-stops.sql) continues to serve the existing deployment. The updated backend reads `farelang.reviewed_route_stops`. It needs no access to the private tables.

## Review the draft as the database owner

Use this read-only query in the Supabase SQL editor. Compare the draft and public columns. During review the public kilometers should be null, confidence should be **Not verified** and eligibility should be false.

```sql
SELECT p.trip_id, p.stop_sequence, p.stop_id, p.stop_name,
       d.cumulative_km AS draft_km, d.source, d.method, d.reviewed_at,
       p.cumulative_km AS public_km, p.confidence, p.fare_eligible
FROM farelang.reviewed_route_stops p
LEFT JOIN farelang.trip_distance_readings d
  USING (route_id, trip_id, stop_sequence, stop_id)
ORDER BY p.trip_id, p.stop_sequence;
```

The [map projections](pilot-geometry.md) provide estimates only. Check the return gap from PITX to R. Layug in person or against operator records. The first and last mapped platforms are boarding-only and exit-only respectively. The return uses a different PITX platform.

## Collect directional records

Use the [records request](pilot-evidence-audit.md#request-for-current-records) and generate a printable field sheet while both pilot directions are still unpriced. This uses the same checks as the blank JSON template.

```powershell
$sheet = Join-Path $HOME 'Lawton-PITX-field-sheet.html'
node FareLang/FareLang.Tests/check-modern-pilot.mjs https://farelang.vercel.app --field-sheet $sheet
```

Open the sheet offline. Print before entering data or use **Download draft JSON** before closing. The file includes 14 outbound and 12 return visits with no projected kilometers. Keep the raw records, observations and exported JSON private. The sheet leaves review fields blank and all confirmations false. Use the downloaded file as the worksheet for [first approval](#prepare-a-first-approval). If a stop or vehicle differs, resolve the discrepancy before review.

## Preview real stop selections privately

The read-only Supabase check on 15 December 2026 found 26 draft map projections, zero independent distance sources and zero service reviews. Both route descriptions identify Modern candidates. The [evidence audit](pilot-evidence-audit.md) explains why neither direction qualifies for sign-off.

Run this from the repository root with the .NET 10 SDK or newer. The [preview tool](../scripts/PreviewPilot.cs) uses the backend's local User Secrets or `ConnectionStrings__FareLangDb`. Use a local account with read access to the private readings. Keep the public host's view-only permissions unchanged.

```powershell
$preview = Join-Path $HOME 'Lawton-PITX.pilot-preview.html'
dotnet run --file scripts/PreviewPilot.cs -- $preview
```

Open the new file locally. Select a direction, boarding platform and later stop. The page works offline without a server. It shows how the effective Modern rate would apply to the route if eligible. The tool uses a read-only transaction, the existing route matcher and fare calculation, and the complete reviewed series or a complete set of unreviewed estimates. It stops on missing or mixed data. It never grants eligibility. Keep the private HTML outside public directories and use a new filename on each run.

| Draft direction | Supported pairs (under 1 km) | Full trip | Conditional regular / discounted at v1 |
|---|---:|---:|---:|
| Plaza Lawton → PITX arrival | 91 / 91 (16) | 11.997 km | ₱36.25 / ₱29.00 |
| PITX departure → Plaza Lawton | 66 / 66 (20) | 11.473 km | ₱35.00 / ₱28.00 |

All 36 shorter pairs use the first four kilometers' minimum. The calculator prices each [mapped interval](pilot-geometry.md) in a separate `mapEstimate` object, using the published rates. The reviewed distance and approved price fields stay null. The preview's `--check` option expects the backend with mapped estimates enabled.

## What remains before a matrix fare can appear

1. **BE-19 · Confirm the service.** Check each direction against dated operator records. The [PITX guide](https://pitx.ph/passengers-guide/transport/) lists multiple Lawton services. Confirm the actual operator, platforms, path and fare category for each trip. Only an active air-conditioned Modern or electric service can receive explicit approval in `farelang.trip_service_reviews`. Keep the review source, reviewer, date and expiry private.
2. **BE-20 · Check distances.** Use the [private worksheet](BE-04.md#check-distance-evidence) for actual stop readings and an independent total in each direction. Keep the map estimates out of that worksheet. Normalize readings to zero at the first platform. Preserve the original evidence and precision. Compare the measured series against the draft and investigate differences before approval.
3. **Review each direction separately.** Use the procedure below for initial sign-off. A documented estimate stays Estimated after review. Never approve the draft just by changing its label.
4. **Check the published result.** Missing, expired or non-increasing readings suppress distances for the entire direction. A changed base fingerprint removes that direction from both views. The API uses the weakest confidence across the interval and supports positive journeys through 50 km. A reviewed distance can appear without a price. Approval of the service can enable pricing for reviewed estimates too. Compare regular and discounted fares against the effective matrix in isolation before enabling either review on the shared service.

## Prepare a first approval

Create the [private worksheet](BE-04.md#check-distance-evidence) before the first approval. Use a separate copy for each review if evidence dates or reviewers differ. Archive the originals and signed worksheets privately. The checker can validate consistency only. A reviewer must inspect the original records.

- For either review fill in `reviewedBy`, `reviewedOn` and `validUntil` using dates in YYYY-MM-DD format. Validity ends at the start of the expiry date in Manila.
- For **service** fill in `operator`, `serviceSource`, `serviceDatedOn` and `vehicleClass` (Air-conditioned Modern or Electric). Set `serviceActive`, `operatorAndPlatformsConfirmed` and `fareClassConfirmed` to true only after checking the exact service, route authority, platforms and current class. The return also requires `returnGapConfirmed` after resolving the PITX–R. Layug gap.
- For **distance** supply `readingsSource`, `measuredOn`, `method`, each original `cumulativeKm`, `independentSource` and `expectedKm`. Set `measurementsConfirmed` only after checking the original along-route data and independent total. The tool compares readings with the pinned projections and rejects a copy of the draft series.

Run the checks for one trip at a time. Use `MJ_TR_9279638` for the return. Either review can proceed independently.

```powershell
$sheet = Join-Path $HOME 'Lawton-PITX.pilot-evidence.json'
$trip = 'MJ_TR_9279677'
node scripts/review-pilot.mjs $sheet $trip distance
node scripts/review-pilot.mjs $sheet $trip service
```

Inspect the differences and resolve discrepancies. To prepare an owner transaction for a completed review, add `--sql` followed by a new private filename, for example

```powershell
node scripts/review-pilot.mjs $sheet $trip distance --sql (Join-Path $HOME "$trip-distance.pilot-review.sql")
node scripts/review-pilot.mjs $sheet $trip service --sql (Join-Path $HOME "$trip-service.pilot-review.sql")
```

The generator fetches only the pinned public map record. It never connects to PostgreSQL. Inspect the embedded evidence before running each transaction on an isolated copy. Service inserts a new review. Distance replaces exactly the original BE-18 drafts for that direction, subtracts the boarding reading using PostgreSQL decimal arithmetic and rechecks the independent total. A stale review, changed fingerprint, altered draft, duplicate approval or failed view check aborts the transaction. These scripts do not renew or overwrite prior reviews.

Compare the local backend with the isolated database after each step, using the same connection settings for both. This checks all 157 directed pairs against the active matrix and sends no worksheet or private readings to the server.

```powershell
dotnet run --file scripts/PreviewPilot.cs -- (Join-Path $HOME 'checked.pilot-preview.html') --check http://localhost:5020
```

Only after sign-off should the owner apply the inspected transaction on the shared project. Repeat the comparison with a fresh filename. The original BE-04 and BE-05 checks specifically expect the unapproved baseline.

## Reproduce on an empty isolated copy

1. Follow the [BE-04 setup](BE-04.md#repeat-the-check) through step 3. Apply [pilot-distance-review.sql](pilot-distance-review.sql) once as the view owner. Check runtime SELECT on the reviewed view. The app never installs it.
2. Run [test-pilot-distance-review.sql](test-pilot-distance-review.sql) on the isolated copy before staging. It uses fictional data and rolls back.
3. Inspect the [geometry output](pilot-geometry.md). To create the insert-only SQL, run the following in PowerShell 7 using Node 22.18+.

```powershell
$sql = node scripts/estimate-pilot.mjs --sql
if ($LASTEXITCODE -ne 0) { throw 'Check the pinned inputs.' }
$sql | Set-Content -Encoding utf8NoBOM (Join-Path $env:TEMP 'FareLang-BE18-draft.sql')
```

4. Review and run the generated SQL once in the isolated database. A duplicate, changed trip or unexpected public reading aborts insertion. Check 14 outbound and 12 return drafts with the query above. Run the [CSV comparison](BE-05.md) and [browser checks](BE-06.md) before any approval. They expect all 157 journeys to stay unpriced.
5. For an application rollback, redeploy the previous build against the unchanged original view. Keep the evidence tables private and preserve review records.

## Directional service records · BE-19

The [PITX directory](https://pitx.ph/passengers-guide/transport/) checked on 15 December 2026 lists DyipKo via Mabini and also mentions Cher at Gate 7. The [route guide](https://pitx.ph/routes-guide/) and the EcoDyip map labels do not identify a vehicle on a dated run. The date above records the desk check only. Neither direction has an approval date or expiry. No public fare eligibility was granted.

Use a fresh field sheet, or add the fields below to an existing private worksheet. Leave unknowns blank. The service SQL generator requires a dated dispatch or operator record in `serviceSource` and keeps the following supporting notes in the private service review. Never include passenger or driver personal data.

| Field | Evidence to preserve |
|---|---|
| authorityRecord | Permit or route authority and its direction |
| operatorResolution | Compare dispatch and authority with EcoDyip, DyipKo and Cher. Identify any separate variant. |
| platformEvidence | Match all visits. Distinguish PITX arrival S_1ED20FFCC505 via the Embassy and World Trade Center from departure S_20A62E9B0A1B toward Mabini. |
| classEvidence | Vehicle inspection or fleet record and posted fare guide for the actual class |
| returnGapEvidence | Return only. Record whether the mapped 6.391 km to R. Layug omits any platform. If it does, correct the route before review. |

Only a reviewer with the original records can confirm these fields. Supply the reviewer, review date, exclusive expiry and sign-offs as described above. The calculator flags the unresolved platforms while eligibility is pending.
