# BE-22 · Explore mapped trips offline

**Six snapshots for 65 complete trips.** In **Details**, choose a boarding stop in **Location**. The menu includes the database stops and the starting stops of additional directions. Type to search intermediate stops too. Where names repeat, use the direction shown beside the stop. Choose a reachable **Destination** by tapping it or using the arrow keys and Enter. Changing to a different direction clears the destination and keeps the passenger type.

The six map files carry no prices or approvals. The [reviewed BE-04 export](BE-04.md) supplies 26,971 forward pairs, of which 26,883 are selectable after boarding, alighting and identical-location exclusions. The calculator indexes boarding stops from the map files, displays one active route at a time and leaves the [server limits](../FareLang/FareLang/Services/RouteSnapshot.cs) unchanged.

## Modern estimates

| Directions | Selectable pairs | Price source |
|---|---:|---|
| 2 Lawton–PITX | 157 | Existing journey records and server review decisions |
| 44 additional mapped directions | 21,267 | Active Modern rule and the mapped interval |
| 19 without reliable geometry | 5,459 | Stops only, no fare |

The database snapshot includes the published Modern base fare and extra kilometre rate in centavos in `modernMapRates`. For the 44 new directions, the browser subtracts cumulative metres from the same direction, applies the four-kilometre minimum and calculates each fare to the nearest ₱0.25. It applies the 20% discount before rounding. For example, Baclaran to Sucat Exit is 13.316 km and estimates ₱39.25 regular or ₱31.50 discounted under v1. A cached snapshot without these rates requires a connected refresh.

Destination choices respect the boarding stop, direction, entry and exit restrictions, and visit order on loops. For example, Dampa sa Pasay to Ayala Malls Manila Bay covers 2.455 km on the Plaza Lawton to PITX direction. The reverse is unavailable on that direction. Both pilot directions use the database platforms for Traditional estimates. The 44 additional priced directions use Modern rates only. Mapped estimates require database rates and do not establish service eligibility or fare approval. The service worker stores public files for offline use and the calculator stores the anonymous rate snapshot. The selected trip stays in memory only.

## Map batches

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

## Map and distance checks

The 1,642 imported visits matched the pinned Para records by sequence, name and coordinates. For **46 trips**, the [BE-18 projection](pilot-geometry.md) yielded increasing readings with offsets within 25 m and no flagged line gaps. Their distances are **Estimated**. The full path is drawn in SVG with selected platforms marked A and B. The displayed interval uses the alighting minus boarding reading, in metres, converted to km. **19 trips** show only their stop sequence and **Not verified**. Two have gaps, seven have excessive offsets after removing gapped paths, seven have inconsistent ordering and three have ambiguous projections. The estimates supply no evidence for a Verified label.

The [index](../FareLang/FareLang/wwwroot/js/coverage-index.js) directs the browser to one public batch at a time. Six UTF-8 responses occupy 33,914, 31,903, 44,114, 36,345, 33,407 and 32,746 bytes before compression. They carry the visit lists, eligible map geometry and attribution. The browser checks the indexed SHA-256 digest on each load. The calculator service worker saves the dated files alongside the anonymous shell for offline switching. No selection, geolocation, account data or map tiles are added to the cache.

## Held pattern review

Each relation below was checked separately against the [pinned source folder](https://github.com/ParaOrg/Para/tree/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1). Open `r<ID>.json` there. All 12 stay excluded. Vehicle eligibility and cumulative fare distances remain unconfirmed in every case.

| Relation | Mapped direction | Reason for hold |
|---|---|---|
| 2474641 | SM City Sta. Rosa → Central Mall Biñan | Both visits outside bounds, two path gaps |
| 2474642 | Central Mall Biñan → SM City Sta. Rosa | Four visits outside bounds, two path gaps, entry-only final visit |
| 17787403 | Araneta City Bus Station → unnamed | Visits 3 and 4 unnamed, path leaves bounds |
| 17787404 | FVR Road → Araneta City Bus Station | Visits 2 and 3 unnamed, path leaves bounds and has a gap |
| 12244962 | Cogeo Gate 2 → LRT Marikina-Pasig Station 1 | First visit outside bounds, same sequence as 12244930 |
| 9298951 | Eagle Street → unnamed | Missing alighting name |
| 9298952 | Unnamed → Capitol Commons | Missing boarding name |
| 11483660 | Guadalupe Jeepney Terminal → unnamed | Missing alighting name |
| 10153665 | Gil Puyat & Leveriza → Okada | Unnamed visits 3 and 4 have opposite access restrictions |
| 12244930 | Cogeo Gate 2 → LRT Marikina-Pasig Station 1 | First visit outside bounds, same sequence as 12244962 |
| 9266696 | Vista Mall Tanza → PITX | First 15 visits outside bounds |
| 8226182 | N. Guevarra → Pasong Buaya | First two visits outside bounds |

## Rebuild and test

Use PowerShell 7 and Node 24. Supply the reviewed plan in memory. The [generator](../scripts/build-coverage.mjs) downloads 77 pinned public records and checks their combined digest and hold criteria before writing the six public files and index. A changed source requires another review, new dated paths and a service worker cache version change.

```powershell
./scripts/Plan-RouteCoverage.ps1 -ExportZip $export -IncludeTripIds |
    ConvertTo-Json -AsArray -Compress | node scripts/build-coverage.mjs
node --test FareLang/FareLang.Tests/coverage.test.mjs
```

Run the database-backed v1 calculator on localhost with the PITX–Lawton stops, then use Chrome and Playwright from a second terminal. This checks desktop and Pixel 7 emulation, selection across all batches after an offline reload and preservation of the trip on reconnection.

```powershell
node scripts/check-coverage.cjs http://localhost:5020
```

Run `node scripts/check-mapped-fares.cjs <origin>` against a database-backed v1 calculator. The desktop check compares both amounts for all 21,424 priced pairs, verifies all 5,459 withheld pairs and picks stops through Details for each of the 65 directions. Pixel 7 emulation checks keyboard selection, passenger changes, offline reload, reconnection and reset.

Before approving a route for matrix fares, review the current operator, direction, platform access, fare class, measured distances and independent totals before publishing each trip. Route previews never write to Supabase.

Source data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) via [Para](https://github.com/ParaOrg/Para/tree/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1), [ODbL 1.0](https://opendatacommons.org/licenses/odbl/1-0/).
