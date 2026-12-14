# Lawton–PITX distance estimates for review

These are **unreviewed map estimates** for the two [BE-04 pilot trips](BE-04.md). They do not establish what a jeepney actually drove, whether the service is active or which fare class applies.

| Mapped direction | Platform visits | Estimated km from first to last platform | Largest platform offset | Pairs priced as estimates |
|---|---:|---:|---:|---:|
| [Plaza Lawton → PITX](https://github.com/ParaOrg/Para/blob/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1/r9279677.json) | 14 | 11.997 | 13.6 m at DFA | 91 of 91 |
| [PITX → Plaza Lawton](https://github.com/ParaOrg/Para/blob/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1/r9279638.json) | 12 | 11.473 | 10.1 m at Mabini & Pedro Gil | 66 of 66 |

**Review the first return leg carefully.** The source shows 6.391 km between PITX and R. Layug with no intermediate platforms. Check for missing stops and confirm the service path. The mapped line includes terminal turns and some long straight segments, including one of about 1.62 km on the return. A small platform offset measures proximity to the line, not its accuracy between stops.

## How the calculator uses the data

Each direction has its own ordered list of cumulative kilometers. A rider can board at any visit before the last and alight at any later visit. This gives 14 × 13 ÷ 2 = 91 outbound pairs and 12 × 11 ÷ 2 = 66 return pairs. For a trip from Seaside Boulevard to Manila Tytana College, subtract 6.997 from 7.404 to obtain 0.407 km. The first 4 km carry the minimum.

The [v1 Modern guide](fare-matrix-audit.md) gives the following formulas for an assumed eligible vehicle. Apply the discount before rounding, and round each result to the nearest ₱0.25. The app reads the effective base and rate from the published matrix on each full snapshot.

```text
d = cumulative_km[alighting] − cumulative_km[boarding]
subtotal = 17.00 + 2.40 × max(0, d − 4)
regular = round(subtotal × 4) ÷ 4
discounted = round(subtotal × 0.80 × 4) ÷ 4
```

| Journey | Mapped km | Regular | Student, senior or PWD |
|---|---:|---:|---:|
| Seaside Boulevard → Manila Tytana College | 0.407 | ₱17.00 | ₱13.50 |
| Plaza Lawton → PITX arrival | 11.997 | ₱36.25 | ₱29.00 |
| PITX departure → Plaza Lawton | 11.473 | ₱35.00 | ₱28.00 |

The app embeds [26 map readings](../FareLang/FareLang/Data/PilotMap.json) generated from public geometry. It checks the route, trip, vehicle, full stop sequence, IDs, names and coordinates against the database. Each matching journey with an entirely unreviewed direction receives a separate `mapEstimate` containing kilometers and both prices. The browser can use this offline. The regular journey fields retain their original confidence and eligibility. A changed or partially reviewed trip cannot borrow these readings. A complete review replaces the map fallback. No database import or credentials for private tables are needed to provide the estimates.

## Reproduce the readings

Run from the repository root with Node.js 22.18+ and PowerShell 7. The tests run offline. The second command fetches the two pinned public records and writes JSON to standard output. It needs no credentials and makes no database changes.

```powershell
node --test scripts/estimate-pilot.test.mjs
$pilot = node scripts/estimate-pilot.mjs | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'Check the pinned sources and stop order.' }
$pilot.readings | Format-Table trip_id,stop_sequence,stop_id,stop_name,@{Name='km';Expression={ '{0:F3}' -f $_.cumulative_km }},offset_m
```

To check the embedded file against the pinned public data, run

```powershell
$map = node scripts/estimate-pilot.mjs --map
if ($LASTEXITCODE -ne 0) { throw 'Check the pinned route records.' }
$file = 'FareLang/FareLang/Data/PilotMap.json'
if (Compare-Object (Get-Content $file) $map -SyncWindow 0) { throw 'Review changed map data.' }
```

## How to interpret the result

1. The [script](../scripts/estimate-pilot.mjs) checks each file's SHA-256 digest and boarding roles. It combines the platform IDs from the reviewed export with the pinned names, coordinates and sequence, then compares the resulting trip fingerprint with the one from [BE-04](route-stops.sql).
2. Each platform is projected onto the nearest segment of its own directed route using a local equirectangular approximation. Segment lengths use Haversine distance with a 6,371.0088 km Earth radius. The distance to the first projected platform is subtracted from each position. On the return this removes about 0.8 m of terminal approach, explaining the difference from the 11.474 km full line.
3. `cumulative_km` is rounded to the nearest metre for reproducibility. This precision does not imply metre-level accuracy. `offset_m` measures the distance from the platform to its projection.
4. Pilot screening limits reject offsets over 25 m and competing projections within 10 m of the best offset that differ by more than 25 m along the trip. Non-increasing readings after rounding also stop the run. These thresholds flag possible errors and do not confer verification.
5. Both directions must pass before the tool prints any readings. Each row has `confidence = Estimated`. Check the route and coordinates against independent evidence before marking any distance verified. Require separate vehicle eligibility evidence before issuing a matrix fare.

Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) via [Para](https://github.com/ParaOrg/Para/tree/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1), 6 December 2026 extract, [ODbL 1.0](https://opendatacommons.org/licenses/odbl/1-0/). Keep this attribution with exported map data.

## BE-20 · Map the selected interval

The embedded map now stores one ordered line per adjacent pair of stops. Regenerate it with the same `--map` command. The server supplies these lines once per matching direction in the public route snapshot, independently of the distance review. A changed platform, coordinate, name or sequence suppresses the entire affected path. The calculator clips to the selected forward interval and lists its stops even if the external map library is offline.

Run `node --test scripts/estimate-pilot.test.mjs` to sum the displayed coordinates using the spherical law of cosines. This checks all 157 intervals against the rounded stop differences with a two-metre tolerance for rounding. Both calculations use the same mapped trace. This is a consistency test only.

On 15 December 2026 the available field worksheet still contained no surveyed stop readings or independent totals. The 14 outward and 12 return projections remain estimates. The path from PITX departure to R. Layug needs a field check before service approval. Follow the [review procedure](pilot-review.md) for measured readings.
