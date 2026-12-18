# REV-02.11 · Approved dataset reconciliation

[Issue #120](https://github.com/Lanceace5432/FareLang/issues/120) · Source and local SQL Server comparison completed 18 December 2026

## Decision

The [#99 mapping](REV-02.04.md#transfer-contract) covers all approved datasets. No missing source dataset or new route approval was identified. Use one parent-first transfer to a fresh target. Do not append a second batch or infer completeness from the pilot views. If #103 finds omissions, stop and isolate the cause before proposing a correction.

## Source evidence

The approved scope comes from the [#98 inventory](https://github.com/Lanceace5432/FareLang/blob/d2bdedd/docs/REV-02-03-supabase-inventory.md). The original private archive matched the [BE-04 checksum](https://github.com/Lanceace5432/FareLang/blob/067b0683eaabce49de437a2493e8857ad4ae0eb0/docs/BE-04.md). The UTF-8 manifest contains the original 65 distinct route IDs in archive order, including 63 Modern candidates and two historical electric directions.

- Archive SHA-256 `838f1123ed5cd720d11c5205e3c7ad947f7d5b47c040d7ecebfda21975a41b91`
- Manifest SHA-256 `443139341cc6b085c00ceac73a687471ee94d635a2f723cfa1a7cf9f74c199a3`

At 07:07:50.205646 UTC the read-only snapshot matched all 2,924 archive records by primary key and field value. No selected additions, changed rows, missing rows or records leaving scope were found. The route name, description and ID screen flagged zero possible additional services. That screen cannot establish service classification for every outside route.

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

Outside scope were 1,717 routes, 1,864 trips, 4,858 stops and 79,414 visits (87,853 rows). Exclude accounts, requests, credentials, unrelated services and PostgreSQL migration history. Never load the unrestricted dump into SQL Server.

## Pilot checks and #103 handoff

Both directions matched the [pinned trip fingerprints](../tools/FareLang.Transfer/PilotComparison.cs) recomputed over sequence, stop ID, name and coordinates. Plaza Lawton to PITX had 14 visits ending at 11.997 km. PITX to Plaza Lawton had 12 ending at 11.473 km. Both stored series start at zero and increase strictly. These are unreviewed map estimates. Both views returned 26 null distances and 26 `Not verified` labels each. All 26 reviewed eligibility flags were false.

1. Use the [offline ZIP verification](REV-02.04.md#verify-the-approved-zip-locally) with the separate custody receipt. The route manifest hash above identifies only the route file. Keep the original CSV null semantics and precision. Do not resave the exports.
2. After authorized local recovery, compare source and target projections from [TransferMapping.cs](../tools/FareLang.Transfer/TransferMapping.cs) by key in both directions. Compare every mapped field, nulls, identity values, UTC instants and visit sequences. Check for duplicate keys and missing parents, including both fare rules and every reading. Verify next identity headroom separately.
3. Compare each regenerated view by trip and sequence against the pilot results above. Verify original evidence and expiry logic independently of display values. Test priced fare rules separately from ineligible pilot visits.
4. Record build, target migration, before/after hashes, per-table differences, restart results and reviewer disposition in #103. Never publish raw records or private evidence.

## Remaining evidence

- [x] Source selection, archive equality, evidence and dump comparison.
- [x] Approved-only PostgreSQL source loaded and checked by a separate restricted reader. All 2,953 rows matched across nine tables, including nulls, sequence fields and numeric text. Each regenerated view matched all 26 reference visits.
- [x] The [18 December handoff](REV-02.04.md#what-the-handoff-establishes) reports all nine tables and both views matched during rehearsal. Rollback removed all rows. Strict identity verification failed with SQL 51004.
- [x] [One authorized, acknowledged transfer](REV-02.04.md#recorded-result) and independent field comparison on the frozen result. The #172 transit report also matched the keys and relationships of all 2,924 transit rows, including 1,642 ordered visits. Both directions retained their original withheld status after restart.
- [ ] Track CRUD and publication persistence under #103 and #121 on the separate verified copy. Final sign-off remains with #89.
