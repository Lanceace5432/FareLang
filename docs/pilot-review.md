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

## What remains before a fare can appear

1. **BE-19 · Confirm the service.** Check each direction against dated operator records. The [PITX guide](https://pitx.ph/passengers-guide/transport/) lists multiple Lawton services. Confirm the actual operator, platforms, path and fare category for each trip. Only an active air-conditioned Modern or electric service can receive explicit approval in `farelang.trip_service_reviews`. Keep the review source, reviewer, date and expiry private.
2. **BE-20 · Check distances.** Use the [private worksheet](BE-04.md#check-distance-evidence) for actual stop readings and an independent total in each direction. Keep the map estimates out of that worksheet. Normalize readings to zero at the first platform. Preserve the original evidence and precision. Compare the measured series against the draft and investigate differences before approval.
3. **Review each direction separately.** As the owner, apply the reviewed evidence as a separate transaction after inspecting it. Match route, trip, fingerprint, sequence and stop ID. Record source, method, reviewer, review time and expiry. A verified reading also requires a distinct independent source. A documented estimate stays Estimated after review. Never approve the draft just by changing its label. When replacing evidence, clear previous approvals until a fresh review is recorded.
4. **Check the published result.** Missing, expired or non-increasing readings suppress distances for the entire direction. A changed base fingerprint removes that direction from both views. The API uses the weakest confidence across the interval and only handles journeys of 1–50 km. A reviewed distance can appear without a price. Approval of the service can enable pricing for reviewed estimates too. Compare regular and discounted fares against the effective matrix in isolation before enabling either review on the shared service.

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
