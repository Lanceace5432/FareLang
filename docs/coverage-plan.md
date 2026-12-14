# BE-22 · Offline coverage plan

**15 December 2026 · Six candidate snapshots for 65 complete trips.** The calculation uses the [reviewed BE-04 export](BE-04.md) and the [backend limits](../FareLang/FareLang/Services/RouteSnapshot.cs). It makes no changes to Supabase or passenger-facing route coverage. The two pilot directions remain together in the first bucket.

| Bucket | Complete trips | Readings | Forward pairs before deduplication | Includes pilot |
|---|---:|---:|---:|---|
| 1 | 10 | 267 | 4,505 | Yes |
| 2 | 9 | 259 | 4,499 | No |
| 3 | 15 | 284 | 4,489 | No |
| 4 | 11 | 277 | 4,488 | No |
| 5 | 10 | 277 | 4,494 | No |
| 6 | 10 | 278 | 4,496 | No |
| **Total** | **65** | **1,642** | **26,971** | **Both directions once** |

The backend allows up to 2,000 readings and 5,000 forward pairs per snapshot. Five snapshots can hold only 25,000 pairs. Six meet both limits, with at least 495 spare pairs in each.

## Reproduce the plan

Use PowerShell 7 from the repository root. The [planner](../scripts/Plan-RouteCoverage.ps1) checks the private ZIP's SHA-256 hash before reading the two required CSVs. It prints only aggregate results by default.

```powershell
$export = Join-Path $env:USERPROFILE 'Downloads/FareLang-Modern-2026-12-14/FareLang-Modern-CSV.zip'
./scripts/Plan-RouteCoverage.ps1 -ExportZip $export
```

To inspect the exact mapping privately, add `-IncludeTripIds` and capture the output in memory. Keep the ZIP and detailed assignment list outside Git.

```powershell
$plan = ./scripts/Plan-RouteCoverage.ps1 -ExportZip $export -IncludeTripIds
($plan.TripIds | Sort-Object -Unique).Count
($plan | Where-Object HasPilot).Bucket
```

## Verification

For each trip the planner checks that sequences run from 1 through the last visit with no gaps or duplicates. A trip with *n* visits contributes *n × (n − 1) / 2* forward pairs. The planner treats the two pilot directions as one unit for packing and counts their pairs independently. It processes units from largest to smallest by pair count and selects the least loaded bucket that fits both bounds.

On PowerShell 7.7.1, two runs produced identical assignments for 65 unique trip IDs. A separate recount grouped the original stop-time rows by trip in each bucket and summed the number of earlier visits for each stop. All six counts matched. The planner rejected a different ZIP before processing it.

## Remaining coverage work

The 12 held patterns are outside this export and still require individual source checks. Before expanding service, review each additional route, verify access and travel order, and decide how the client discovers journeys across snapshots. Test duplicate journeys, cache refreshes and coverage at the bucket boundaries. The current API still serves a single snapshot. Loading all six buckets together would exceed its pair limit.

Source data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) via [Para](https://github.com/ParaOrg/Para/tree/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1), [ODbL 1.0](https://opendatacommons.org/licenses/odbl/1-0/).
