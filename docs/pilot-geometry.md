# Lawton–PITX distance estimates for review

These are **unreviewed map estimates** for the two [BE-04 pilot trips](BE-04.md). They do not establish what a jeepney actually drove, whether the service is active or which fare class applies.

| Mapped direction | Platform visits | Estimated km from first to last platform | Largest platform offset | Pairs within 1–50 km |
|---|---:|---:|---:|---:|
| [Plaza Lawton → PITX](https://github.com/ParaOrg/Para/blob/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1/r9279677.json) | 14 | 11.997 | 13.6 m at DFA | 75 of 91 |
| [PITX → Plaza Lawton](https://github.com/ParaOrg/Para/blob/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1/r9279638.json) | 12 | 11.473 | 10.1 m at Mabini & Pedro Gil | 46 of 66 |

**Review the first return leg carefully.** The source shows 6.391 km between PITX and R. Layug with no intermediate platforms. Check for missing stops and confirm the service path. The mapped line includes terminal turns and some long straight segments, including one of about 1.62 km on the return. A small platform offset measures proximity to the line, not its accuracy between stops.

## Reproduce the readings

Run from the repository root with Node.js 22.18+ and PowerShell 7. The tests run offline. The second command fetches the two pinned public records and writes JSON to standard output. It needs no credentials and makes no database changes.

```powershell
node --test scripts/estimate-pilot.test.mjs
$pilot = node scripts/estimate-pilot.mjs | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'Check the pinned sources and stop order.' }
$pilot.readings | Format-Table trip_id,stop_sequence,stop_id,stop_name,@{Name='km';Expression={ '{0:F3}' -f $_.cumulative_km }},offset_m
```

## How to interpret the result

1. The [script](../scripts/estimate-pilot.mjs) checks each file's SHA-256 digest and boarding roles. It combines the platform IDs from the reviewed export with the pinned names, coordinates and sequence, then compares the resulting trip fingerprint with the one from [BE-04](route-stops.sql).
2. Each platform is projected onto the nearest segment of its own directed route using a local equirectangular approximation. Segment lengths use Haversine distance with a 6,371.0088 km Earth radius. The distance to the first projected platform is subtracted from each position. On the return this removes about 0.8 m of terminal approach, explaining the difference from the 11.474 km full line.
3. `cumulative_km` is rounded to the nearest metre for reproducibility. This precision does not imply metre-level accuracy. `offset_m` measures the distance from the platform to its projection.
4. Pilot screening limits reject offsets over 25 m and competing projections within 10 m of the best offset that differ by more than 25 m along the trip. Non-increasing readings after rounding also stop the run. These thresholds flag possible errors and do not confer verification.
5. Both directions must pass before the tool prints any readings. Each row has `confidence = Estimated`. Keep candidates separate from approved readings. Check the route and coordinates against independent evidence before marking any distance verified. Require separate vehicle eligibility evidence before pricing.

Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) via [Para](https://github.com/ParaOrg/Para/tree/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1), 6 December 2026 extract, [ODbL 1.0](https://opendatacommons.org/licenses/odbl/1-0/). Keep this attribution with exported map data.
