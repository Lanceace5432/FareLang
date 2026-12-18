# REV-02.03 · Supabase inventory and SQL Server transfer scope

**18 December 2026 · Issue #98 · Source inventory reconciled through Query 17**

## Inventory status

- **Complete · Repository inspection** — Reviewed the EF model, migrations, transit definitions, review SQL and historical counts at `47f361d` on `rev-02-03-supabase-inventory`.
- **Reviewed working baseline · `8f06d2f`** — The fast-forward through REV-01.04 and REV-01.01 updated setup guidance and MVC fare reads. The EF entities, PostgreSQL migrations and transit SQL definitions are unchanged from `47f361d`. Queries 01–04 remain evidence from the original production exports.
- **Verified · Phase A, Queries 01 and 02** — The two production exports identify 15 distinct objects across the queried schemas. These comprise 11 base tables, two views and two sequences.
- **Verified · Phase B, Query 03** — Reconciled 75 columns across nine base tables and two views, including both fare identity modes and sequence associations.
- **Verified · Phase C, Queries 04–08** — Confirmed nine primary keys, five foreign keys, 17 check constraints, 12 indexes, the eligibility default and both identity sequence configurations.
- **Verified · Phase H, Queries 09 and 10** — Both candidate types for each field preserve the observed fares and stored distances.
- **Verified · Phase I, Query 11** — Both deployed view definitions match the repository logic. The transfer patch was inspected as code only. Its snapshot approach requires reconciliation with #97, #99 and #120.
- **Verified · Phase D, Query 12** — The four raw transit tables contained 90,777 visible rows at inspection time. This count covers the wider source inventory.
- **Verified · Phase E, Query 13** — One applicable published version has both vehicle rules and no audit entry. No draft was visible.
- **Verified · Phase F, Queries 14 and 15** — Raw totals match Query 12. Both pinned pilot directions reconcile across all three layers.
- **Complete · Phase G, Queries 16 and 17** — All 26 stored estimates were unreviewed. Both directions failed reviewed completeness despite complete stored series. Independently, no service reviews existed, so all 26 visits returned `fare_eligible = false`.
- **Closed · Source verification** — Queries 01–17 complete. The target mappings are reconciled against [PR #145](https://github.com/Lanceace5432/FareLang/pull/145) at `b233c96`. Ace confirmed owner approval of the original 65-route FareLang dataset.

## SQL Server mapping reconciliation · REV-02.02 (#97)

**Review baseline** — The [transfer guide](https://github.com/Lanceace5432/FareLang/blob/b233c9682f457743819a6cffe6f0f18b7837628c/docs/REV-02.02.md) and [consolidated migration](https://github.com/Lanceace5432/FareLang/blob/b233c9682f457743819a6cffe6f0f18b7837628c/FareLang/FareLang/Migrations/SqlServer/20261217190243_InitialSqlServer.cs) in PR #145 define nine business tables and two read-only views under `farelang`. The PR is ready for review and separate from the source baseline at `8f06d2f`. Rhea reports 292 passing tests and successful SSMS verification of migration, schema, EF history and repeatability. This inventory review compared files and existing exports only.

**Column reconciliation** — All 54 stored column names and nullability flags match Query 03 across the nine mapped tables. The two views retain 10 and 11 output columns respectively, giving 75 application columns. View nullability in Query 03 describes PostgreSQL metadata. No source business column is missing from the destination contract.

**Integrity differences** — The migration preserves all nine ordered primary keys, five foreign keys and three additional unique indexes. SQL Server adds two nonunique indexes, `IX_Trips_route_id` and `IX_StopTimes_stop_id`, for 14 indexes including primary keys. The 17 source checks correspond to 22 target checks. The timestamp type excludes infinity and six additional checks reject trailing spaces in transit identifiers. These counts exclude EF history.

- **Fare tables** — `FareMatrixVersions`, `FareRules` and `FarePublications`. Use `decimal(18,2)` for `BaseFare` and `RatePerKm`.
- **Transit and evidence tables** — Under #99 and #120, transfer approved rows into `Routes`, `Trips`, `Stops`, `StopTimes`, `TripDistanceReadings` and `TripServiceReviews`. Use `decimal(18,9)` for `cumulative_km`.
- **Read-only views** — Retain `farelang.route_stops` and `farelang.reviewed_route_stops`. Recalculate fingerprint matching, review validity, expiry, distance completeness and confidence at read time. Evaluate current service fare eligibility independently.
- **Transfer boundary** — Do not bulk copy into `reviewed_route_stops`. The [original patch inspection](#transfer-patch-inspection) documents the earlier snapshot approach. Reconcile the existing transfer project with the table mappings while retaining validation and rollback safeguards.

**Selection boundary** — The original 65-route dataset defines transfer scope. The two pinned directions define public view coverage. Inclusion in the dataset does not establish current service, distance approval or fare eligibility.

| Verified input | Implication for the consolidated schema |
|---|---|
| Queries 01–08 · 9 in-scope tables, 2 views, 75 columns, 9 PKs, 5 FKs, 17 checks and 12 unique indexes | Preserve composite order, fare-rule cascade, publication protection and three standalone unique indexes, including the draft-only filter. Retain the false eligibility default. Both integer identity sequences start at 1 and increment by 1. Their positions were not inspected. |
| Query 09 · 2 rules representing 1 version | Maximum whole digits / stored scale / required scale were 2 / 2 / 0 for base fares and 1 / 2 / 1 for rates. The selected `decimal(18,2)` preserves every observed fare. |
| Query 10 · 26 finite readings, 0–11.997 km | Maximum whole digits / stored scale / required scale were 2 / 3 / 3. Both `decimal(18,6)` and Ace's `decimal(18,9)` fit. Both views returned 26 null distances, so importing the view alone omits those measurements. |
| Query 11 · 2 view definitions, 4 and 3 direct dependencies respectively | Preserve pinned trip integrity, complete increasing measurements, time-limited evidence and independent service eligibility. Test against the [exported definitions](#exported-view-definitions). |

## Purpose and approved scope

Issue #98 records the complete observed Supabase inventory, exclusions and SQL Server mappings. Ace confirmed the project owner approved the original 65-route FareLang dataset for #99 and #120. Include all associated trips, stops, ordered stop visits, fare versions and rules, existing publication history, distance readings and service review evidence. Exclude unrelated transit records from the operational import.

| Evidence | Meaning in this inventory |
|---|---|
| Verified | Observed in the operator-supplied production query results, limited to the fields and objects returned. |
| Repository | A definition or behavior found in code, SQL or documented setup instructions. Deployment may differ. |
| Team decision | Scope or dependency confirmed through coordination with Rhea and Ace. Implementation checks are recorded separately. |
| Historical | A dated observation recorded by the project team. Use it as a comparison point. |
| PR #145 | Target definition reviewed at `b233c96`. Runtime verification results are attributed to Rhea. |
| Unverified | Requires an authorized source check or confirmation from the SQL Server implementer. |

### Verified production metadata · Phase A

Both read-only production queries covered `farelang` and `public`. Each CSV contains only `schema_name`, `object_name` and `object_type`, with no execution timestamp. Counts describe objects visible through each query. They do not establish record counts or a complete database inventory.

**Query 01** returned 13 objects from `information_schema.tables`. All matched repository expectations by schema, name and type.

| Schema | Object type | Count | Names returned |
|---|---|---:|---|
| `farelang` | Base table | 7 | `AdminAccounts`, `FareMatrixVersions`, `FarePublications`, `FareRules`, `__EFMigrationsHistory`, `trip_distance_readings`, `trip_service_reviews` |
| `farelang` | View | 2 | `reviewed_route_stops`, `route_stops` |
| `public` | Base table | 4 | `routes`, `stop_times`, `stops`, `trips` |

**Query 02** returned 13 objects from `pg_catalog.pg_class`. All nine base tables and both views matched Query 01 after accounting for the intentional exclusion of `farelang.AdminAccounts` and `farelang.__EFMigrationsHistory`. The two additional objects were sequences.

| Sequence verified in Query 02 | Associated column verified in Query 03 |
|---|---|
| `farelang.FareMatrixVersions_Id_seq` | `farelang.FareMatrixVersions.Id` |
| `farelang.FareRules_Id_seq` | `farelang.FareRules.Id` |

Query 02 returned no partitioned tables, materialized views or foreign tables. Neither export listed the historical `farelang.ReportTickets` table. Its deployment status remains unresolved.

### Verified production columns · Phase B, Query 03

The operator's `information_schema.columns` export matches the repository's column names, counts and types for all 11 objects. All 54 base-table columns match the documented nullability. The 21 view columns have separate metadata semantics. The CSV contains no execution timestamp or application rows.

| Schema | Object | Columns | Nullable columns reported |
|---|---|---:|---|
| `farelang` | `FareMatrixVersions` | 10 | `CreatedAtUtc`, `CreatedBy`, `Revision`, `UpdatedAtUtc` |
| `farelang` | `FareRules` | 5 | None |
| `farelang` | `FarePublications` | 3 | None |
| `farelang` | `trip_distance_readings` | 13 | `independent_source`, `reviewed_by`, `reviewed_at`, `valid_until` |
| `farelang` | `trip_service_reviews` | 11 | None |
| `public` | `routes` | 3 | `route_desc` |
| `public` | `trips` | 2 | None |
| `public` | `stops` | 4 | None |
| `public` | `stop_times` | 3 | None |
| `farelang` | `route_stops` (view) | 10 | All 10 |
| `farelang` | `reviewed_route_stops` (view) | 11 | All 11 |

**Precision and lengths** — The 11 integers report precision 32 and scale 0. Six double-precision coordinates report precision 53. These precision figures count binary digits. All seven time-zone-aware timestamps report six fractional digits. The single date reports datetime precision 0. All 41 text columns have no declared maximum length. The five `numeric` columns (two fares and three occurrences of `cumulative_km`) have no declared precision or scale. The remaining types are one UUID and three booleans.

**Identity and generation** — Both fare IDs above are required `integer` columns with `is_identity = YES` and `identity_generation = BY DEFAULT`, matching the [initial migration](../archive/postgresql/Migrations/20261213025100_InitialPostgresFareMatrix.cs). The other 73 columns report no identity. All 75 report `is_generated = NEVER`, a separate flag for generated expressions. Query 03 looked up sequence associations only for the two IDs. Query 08 later verified settings and catalog dependencies within its scope.

**Default presence** — Only `farelang.trip_service_reviews.fare_eligible` reports `has_default = Yes`. The other 74 report `No`, including both identity columns, whose generation is recorded separately. The [repository SQL](pilot-distance-review.sql) specifies `false`. Query 03 did not return the deployed expression.

### Verified production primary keys · Phase C, Query 04

The production constraint export returned one primary key per inspected base table. All six single-column keys and all three composite keys match the repository definitions, including column order. The names below come from the CSV.

| Source table | Constraint name | Key columns in declared order | Count |
|---|---|---|---:|
| `farelang.FareMatrixVersions` | `PK_FareMatrixVersions` | `Id` | 1 |
| `farelang.FarePublications` | `PK_FarePublications` | `VersionId` | 1 |
| `farelang.FareRules` | `PK_FareRules` | `Id` | 1 |
| `farelang.trip_distance_readings` | `trip_distance_readings_pkey` | `route_id, trip_id, trip_fingerprint, stop_sequence` | 4 |
| `farelang.trip_service_reviews` | `trip_service_reviews_pkey` | `route_id, trip_id, trip_fingerprint` | 3 |
| `public.routes` | `routes_pkey` | `route_id` | 1 |
| `public.stop_times` | `stop_times_pkey` | `trip_id, stop_sequence` | 2 |
| `public.stops` | `stops_pkey` | `stop_id` | 1 |
| `public.trips` | `trips_pkey` | `trip_id` | 1 |

All nine rows report `is_validated = true`, `is_deferrable = false` and `initially_deferred = false`. PostgreSQL marks these keys as validated and enforces them without deferral to transaction commit.

Query 04 returned zero separately declared `UNIQUE` constraints. Query 07 separately confirmed three standalone unique indexes. The primary key on `FarePublications.VersionId` allows at most one publication per version ID.

### Verified production foreign keys · Phase C, Query 05

All five relationships match the EF migrations and [BE-04 definitions](BE-04.md). Each has one column at position 1, `ON UPDATE NO ACTION` and `MATCH SIMPLE`. All five report `is_validated = true`, `is_deferrable = false` and `initially_deferred = false`.

| Constraint name | Referencing column | Referenced column | On delete |
|---|---|---|---|
| `FK_FarePublications_FareMatrixVersions_VersionId` | `farelang.FarePublications.VersionId` | `farelang.FareMatrixVersions.Id` | `RESTRICT` |
| `FK_FareRules_FareMatrixVersions_FareMatrixVersionEntityId` | `farelang.FareRules.FareMatrixVersionEntityId` | `farelang.FareMatrixVersions.Id` | `CASCADE` |
| `stop_times_stop_id_fkey` | `public.stop_times.stop_id` | `public.stops.stop_id` | `NO ACTION` |
| `stop_times_trip_id_fkey` | `public.stop_times.trip_id` | `public.trips.trip_id` | `NO ACTION` |
| `trips_route_id_fkey` | `public.trips.route_id` | `public.routes.route_id` | `NO ACTION` |

Query 05 covered outgoing foreign keys on the nine selected tables. Neither review table returned an outgoing foreign key. Verify evidence links separately using trip fingerprints and ordered visits.

### Verified production checks · Phase C, Query 06

The export matches all 17 checks in [the review SQL](pilot-distance-review.sql) by meaning. Nine apply to distance readings and eight to service reviews. The other seven inspected tables returned no table checks. All rows report `is_validated = true` and `no_inherit = false`. Names and definitions below come from the CSV with whitespace normalized.

**`farelang.trip_distance_readings`**

| Constraint name | PostgreSQL definition |
|---|---|
| `trip_distance_readings_check` | `CHECK ( CASE WHEN stop_sequence = 1 THEN cumulative_km = 0::numeric ELSE cumulative_km > 0::numeric AND cumulative_km < 'Infinity'::numeric END)` |
| `trip_distance_readings_check1` | `CHECK (confidence <> 'Verified'::text OR independent_source IS NOT NULL AND independent_source ~ '[^[:space:]]'::text AND btrim(independent_source) <> btrim(source))` |
| `trip_distance_readings_check2` | `CHECK (num_nonnulls(reviewed_by, reviewed_at, valid_until) = 0 OR num_nonnulls(reviewed_by, reviewed_at, valid_until) = 3 AND reviewed_by ~ '[^[:space:]]'::text AND isfinite(reviewed_at) AND isfinite(valid_until) AND valid_until > reviewed_at)` |
| `trip_distance_readings_confidence_check` | `CHECK (confidence = ANY (ARRAY['Estimated'::text, 'Verified'::text]))` |
| `trip_distance_readings_method_check` | `CHECK (method ~ '[^[:space:]]'::text)` |
| `trip_distance_readings_source_check` | `CHECK (source ~ '[^[:space:]]'::text)` |
| `trip_distance_readings_stop_id_check` | `CHECK (stop_id ~ '[^[:space:]]'::text)` |
| `trip_distance_readings_stop_sequence_check` | `CHECK (stop_sequence >= 1)` |
| `trip_distance_readings_trip_fingerprint_check` | `CHECK (trip_fingerprint ~ '^[0-9a-f]{64}$'::text)` |

**`farelang.trip_service_reviews`**

| Constraint name | PostgreSQL definition |
|---|---|
| `trip_service_reviews_check` | `CHECK (isfinite(valid_until) AND valid_until > reviewed_at)` |
| `trip_service_reviews_check1` | `CHECK (NOT fare_eligible OR service_active AND (vehicle_class = ANY (ARRAY['Air-conditioned Modern'::text, 'Electric'::text])))` |
| `trip_service_reviews_operator_name_check` | `CHECK (operator_name ~ '[^[:space:]]'::text)` |
| `trip_service_reviews_reviewed_at_check` | `CHECK (isfinite(reviewed_at))` |
| `trip_service_reviews_reviewed_by_check` | `CHECK (reviewed_by ~ '[^[:space:]]'::text)` |
| `trip_service_reviews_source_check` | `CHECK (source ~ '[^[:space:]]'::text)` |
| `trip_service_reviews_trip_fingerprint_check` | `CHECK (trip_fingerprint ~ '^[0-9a-f]{64}$'::text)` |
| `trip_service_reviews_vehicle_class_check` | `CHECK (vehicle_class ~ '[^[:space:]]'::text)` |

**SQL Server compatibility · #97** — The consolidated migration translates the source checks with these provider-specific considerations.

- Replace PostgreSQL regex checks with equivalent validation for exactly 64 lowercase hexadecimal characters and nonblank fields. Test uppercase, padding, tabs and newlines. Match case and trimming behavior for confidence, vehicle classes and independent sources.
- Translate `ANY (ARRAY...)` to membership checks and booleans to explicit bit comparisons. Eligibility requires active service and an allowed class. Verified readings require a distinct, nonblank independent source.
- Replace `num_nonnulls` with explicit all-null or all-present branches. Reject partial reviews even when a nullable comparison evaluates to unknown. Enforce expiry after review.
- Screen for non-finite and out-of-range values before decimal or timestamp conversion. Keep sequence ≥ 1, zero distance at the first visit and positive distances thereafter. Increasing distance across visits still requires separate view verification.

### Verified production indexes · Phase C, Query 07

The nine inspected tables returned exactly 12 indexes. All use `btree` and report `is_unique = true`, `is_valid = true` and `is_ready = true`. Key and total column counts match for each index. The nine primary key indexes match Query 04 by table, constraint name, index name and key order. Preserve the corresponding SQL Server primary keys without duplicating their indexes.

The three remaining indexes match the initial fare and draft migrations. All are standalone unique indexes in `farelang`. Only the status index is partial.

| Index name | Verified table and ordered keys | PostgreSQL predicate | SQL Server equivalent under #97 |
|---|---|---|---|
| `IX_FareMatrixVersions_VersionNumber` | `FareMatrixVersions (VersionNumber)` | None | Unique index on `VersionNumber` across drafts and publications |
| `IX_FareMatrixVersions_Status` | `FareMatrixVersions (Status)` | `("Status" = 0)` | Unique filtered index on `[Status]` with `WHERE [Status] = 0` |
| `IX_FareRules_FareMatrixVersionEntityId_JeepneyType` | `FareRules (FareMatrixVersionEntityId, JeepneyType)` | None | Unique composite index in the same order, one rule per vehicle type per version |

**Single shared draft · #97 and #101** — With draft code 0, the filter permits at most one draft while allowing multiple published versions. An unfiltered unique status index would block a second publication. Verify concurrent draft creation on an isolated target, handle a duplicate draft as a conflict and retain revision checks for edits and deletion. Publishing or discarding the draft must permit a new draft.

### Verified production defaults and sequences · Phase C, Query 08

The two exported rows confirm the Query 03 associations and identity modes. Both report `false` for the same deployed default on `farelang.trip_service_reviews.fare_eligible`, matching [the review SQL](pilot-distance-review.sql). The expression applies to the base table. Query 11 independently confirms the view's false fallback.

| Sequence in `farelang` | Owning column in `farelang` | Type | Identity mode | Ownership |
|---|---|---|---|---|
| `FareMatrixVersions_Id_seq` | `FareMatrixVersions.Id` | `integer` | `BY DEFAULT` | `INTERNAL` |
| `FareRules_Id_seq` | `FareRules.Id` | `integer` | `BY DEFAULT` | `INTERNAL` |

Both sequences have a configured start, increment, minimum and cache size of 1, a maximum of 2,147,483,647 and cycling disabled. Neither the current position nor the next value was read or verified. The configured start cannot establish either value.

Both rows report `catalog_dependent_count = 0` and `dependent_objects = null`. Query 08 checked dependencies pointing to each sequence separately from its ownership link to a column. Application calls, dynamic SQL and other references outside the catalog may still use these sequences. Check consumers before finalizing the target design.

### Verified production fare precision · Phase H, Query 09

The aggregate export covers two visible `farelang.FareRules` rows representing one version ID. Each field has two finite, positive values and zero nulls, NaNs or infinities. The represented version count cannot establish the total number of fare versions or their publication status.

| Field | Minimum | Maximum | Max whole digits | Min stored scale | Max stored scale | Max required scale |
|---|---:|---:|---:|---:|---:|---:|
| `BaseFare` | 14.00 | 17.00 | 2 | 2 | 2 | 0 |
| `RatePerKm` | 2.00 | 2.40 | 1 | 2 | 2 | 1 |

Both `decimal(18,2)` and `decimal(18,6)` produced zero rounding and zero overflow counts for each field. Both preserve every observed numeric value. Stored scale includes trailing zeros. The base fares need no fractional digits, and the per-kilometer rates need at most one.

**Implication for #97** — PR #145 uses `decimal(18,2)` for both fare fields. Query 09 confirms that all observed values fit exactly.


### Verified cumulative distance precision · Phase H, Query 10

The production export profiles `cumulative_km` separately for the stored evidence and each derived view in `farelang`. The views can project the same visits. Do not add their counts to the stored row count.

| Source | Role | Rows | Null | Finite | Non-finite | Range (km) |
|---|---|---:|---:|---:|---:|---|
| `trip_distance_readings` | Stored evidence | 26 | 0 | 26 | 0 | 0–11.997 |
| `route_stops` | Base view | 26 | 26 | 0 | 0 | No values |
| `reviewed_route_stops` | Reviewed view | 26 | 26 | 0 | 0 | No values |

The stored readings include two zeros and no negatives. They require at most two whole digits and three fractional digits. Stored scale ranges from 0 to 3, and maximum required scale is 3. Both `decimal(18,6)` and `decimal(18,9)` returned zero rounding and overflow counts across all 26 stored values.

**Implication for #97** — Both options preserve the observed distances exactly. PR #145 uses `decimal(18,9)`. Neither view had a finite distance to test, so its zero rounding and overflow counts provide no evidence about the required scale. Preserve null distances separately from measured zero. Query 10 does not establish why distances were withheld or whether any service is eligible.

### Source-to-target mapping

All destinations use SQL Server schema `farelang`. The nine stored tables retain the source column names listed in the column inventory, including the snake_case transit and evidence fields. Map by name and preserve nulls. See [exclusions and privacy](#exclusions-and-privacy) for sensitive fields.

| Source schema | Source object | SQL Server destination in PR #145 | Transfer disposition | Selection or preservation note |
|---|---|---|---|---|
| `farelang` | `FareMatrixVersions` | `FareMatrixVersions` | Preserve versions and original IDs | Query 13 found one published version and no draft. Preserve nullable revision GUIDs. |
| `farelang` | `FareRules` | `FareRules` | Include rules for every retained version | Preserve `FareMatrixVersionEntityId` and both `decimal(18,2)` amounts. |
| `farelang` | `FareMatrixVersions_Id_seq`, `FareRules_Id_seq` | `int IDENTITY(1,1)` on each owning ID | Preserve explicit IDs during import | Confirm external sequence consumers and target identity state with #97 and #99. |
| `farelang` | `FarePublications` | `FarePublications` | Include existing audit entries for retained versions | Agree on publisher identifiers. Preserve audit gaps. |
| `public` | `routes` | `Routes` | Original 65-route FareLang dataset only | Preserve original route IDs, including historical directions within the dataset. |
| `public` | `trips` | `Trips` | All trips associated with those routes | Preserve each trip ID and route relationship. |
| `public` | `stops` | `Stops` | Include all referenced platforms | Verify coordinate precision and distinct platform IDs. |
| `public` | `stop_times` | `StopTimes` | Include every ordered visit | Preserve the verified trip and sequence key so repeated stops remain distinct. |
| `farelang` | `trip_distance_readings` | `TripDistanceReadings` | Retain authorized evidence with original review state | Preserve `decimal(18,9)` readings and historical fingerprints within approved scope. |
| `farelang` | `trip_service_reviews` | `TripServiceReviews` | Preserve associated service decisions and review windows | Retain historical fingerprints and protect reviewer information. |
| `farelang` | `route_stops` (view) | `route_stops` (read-only view) | Derive from transit tables | Verify both pinned trip fingerprints. |
| `farelang` | `reviewed_route_stops` (view) | `reviewed_route_stops` (read-only view) | Recalculate at read time. No direct bulk copy. | Test expiry, completeness, confidence and independent service eligibility. |
| `farelang` | `AdminAccounts` | None | Exclude the table and records | Team decision for the target schema. Use one configured administrator. |
| `farelang` | `ReportTickets` (historical) | None | Exclude | Absent from both Phase A exports and the PR #145 target. |
| `farelang` | `__EFMigrationsHistory` | No source copy | Exclude PostgreSQL migration metadata | SQL Server EF maintains its own `farelang.__EFMigrationsHistory` starting with `20261217190243_InitialSqlServer`. |

## Repository sources

At `8f06d2f`, the [backend registration](https://github.com/Lanceace5432/FareLang/blob/8f06d2f12adaee6c8884470fbc990fc8b96b41aa/FareLang/FareLang/Program.cs) used EF Core with Npgsql and the configuration key `ConnectionStrings:FareLangDb`. The default application schema is `farelang`. The frontend demo uses in-memory data. The [application project](../FareLang/FareLang/FareLang.csproj) targets .NET 10. The [test project](../FareLang/FareLang.Tests/FareLang.Tests.csproj) uses SQLite for isolated tests. No SQL Server provider registration, target migrations or transfer utility were found at `8f06d2f`.

**Revision comparison** — At `origin/revision` commit `c7c815b`, [PR #139](https://github.com/Lanceace5432/FareLang/pull/139) supplies SQL Server registration and `ApplicationDbContext`, and PR #134 restricts sign-in to the configured administrator. This revision does not include the consolidated SQL Server migration in PR #145 or the transfer project.

The [EF context](https://github.com/Lanceace5432/FareLang/blob/8f06d2f12adaee6c8884470fbc990fc8b96b41aa/FareLang/FareLang/Data/FareLangDbContext.cs) and [model snapshot](../archive/postgresql/Migrations/FareLangDbContextModelSnapshot.cs) describe four entities at the PostgreSQL baseline. The [migration directory](../archive/postgresql/Migrations/) contains five PostgreSQL migrations in order.

| Migration | Change |
|---|---|
| `20261213025100_InitialPostgresFareMatrix` | Fare versions and rules |
| `20261213065520_AddReportTickets` | Report tickets |
| `20261213074321_FareMatrixDrafts` | Draft metadata, revision and single-draft index |
| `20261214175901_RecordFarePublications` | Publication audit |
| `20261214185609_AdminAccountRequests` | Administrator requests |

The four transit tables appear in the [BE-04 isolated database setup](BE-04.md#repeat-the-check). The [base view](route-stops.sql) and [review schema](pilot-distance-review.sql) are separate SQL scripts. An inventory based solely on the EF snapshot would omit these objects and the historical ticket table.

### Fare reads and derived data at `8f06d2f`

The [REV-01.01 request flow](REV-01.01.md) describes the service changes. [IFareMatrixRepository](../FareLang/FareLang/Services/IFareMatrixRepository.cs) and [IFareMatrixDraftRepository](../FareLang/FareLang/Services/IFareMatrixDraftRepository.cs) share `IFareMatrixReader.GetVersionInEffectAsync(DateOnly)`. The backend resolves the reader through the published repository. Preserve effective-date selection in Manila and load the selected version with its rules.

- [FareCalculationService](../FareLang/FareLang/Services/FareCalculationService.cs) implements `IFareQuoteService`. Quotes and guides now await the effective version. The pricing constants and rounding logic are unchanged.
- [FareGuideService](../FareLang/FareLang/Services/FareGuideService.cs) implements `IFareGuideService` and calculates regular and discounted rows for 1–50 km in memory. Exclude these derived rows from the import.
- [FareMatrixService](../FareLang/FareLang/Services/FareMatrixService.cs) prepares the management page and [FareMatrixHistoryModel](../FareLang/FareLang/Models/FareMatrixHistoryModel.cs). The latter combines the editor, Manila date and publication history for display. It requires no target table. Preserve the underlying versions, rules and available publication audits.

## Verified production counts · Phase D, Query 12

The production export reports rows visible to the executing role in nine tables and two views. It contains no execution timestamp. These counts describe the Query 12 snapshot. Rhea received the preliminary 17-page schema inventory before this update.

### Raw transit tables and historical comparison

The [16 December 2026 Modern import comparison](https://github.com/Lanceace5432/FareLang/blob/8f06d2f12adaee6c8884470fbc990fc8b96b41aa/README.md#modern-jeepney-data-in-supabase) covered a selected dataset. Query 12 counted the raw tables. The differences below compare two scopes and cannot establish growth, duplication or the number of records to exclude.

| Source table | Historical import | Query 12 production | Difference |
|---|---:|---:|---:|
| `public.routes` | 65 | 1,782 | +1,717 |
| `public.trips` | 65 | 1,929 | +1,864 |
| `public.stops` | 1,152 | 6,010 | +4,858 |
| `public.stop_times` | 1,642 | 81,056 | +79,414 |
| **Total** | **2,924** | **90,777** | **+87,853** |

**Reading the comparison** — The historical column is the 16 December 2026 baseline for the approved dataset. No fresh count of that selection was taken. The difference between totals is arithmetic only and cannot identify excluded records.

- **#98** — Record the full observed counts, the approved dataset and exclusions. The inventory does not constitute an extraction.
- **#99** — Extract and transfer only the approved dataset using the finalized #97 schema in PR #145. Reconcile the selected source and target keys, values and counts separately from the pilot view outputs.
- **#120** — Preserve associated transit and review histories, including original fingerprints, review status and expiry. Keep service eligibility independent of distance approval.

### Fare, evidence and view counts

| Source object | Type | Query 12 rows |
|---|---|---:|
| `farelang.FareMatrixVersions` | TABLE | 1 |
| `farelang.FarePublications` | TABLE | 0 |
| `farelang.FareRules` | TABLE | 2 |
| `farelang.reviewed_route_stops` | VIEW | 26 |
| `farelang.route_stops` | VIEW | 26 |
| `farelang.trip_distance_readings` | TABLE | 26 |
| `farelang.trip_service_reviews` | TABLE | 0 |

`FarePublications` and `trip_service_reviews` were empty in this snapshot. Neither result alone establishes missing or invalid data. The version count does not establish publication status, rule completeness or audit coverage. The two views may project the same visits and do not add stored rows. Matching counts alone cannot establish visit identity or explain the reviewed distances.

## Verified fare integrity · Phase E, Query 13

**17 December 2026 at 18:58:20.742577 UTC · Manila date 18 December 2026.** The 35-field aggregate reports data available. Totals agree with Query 12 for all three fare tables.

| Check | Observed result |
|---|---|
| Versions | One version, published and applicable. Zero drafts, future publications by effective date, unknown statuses or duplicate version-number groups. |
| Effective selection | Version number 1. Earliest, latest and effective dates all equal `2026-09-28`. |
| Revisions | Zero drafts without revisions and zero published versions retaining revisions. With no draft present, these counts cannot demonstrate successful draft creation, editing, concurrency protection or deletion. |
| Rules | Two rules, one Traditional and one Modern. One complete version. Zero versions with missing or incomplete rules, unknown vehicle rules, duplicate rule groups, orphaned rules or invalid amounts. |
| Audit coverage | Zero publication rows. One published version without an audit entry and zero with an entry. |
| Publication checks | Zero drafts with publications, duplicate publication groups, orphans, publications for nonpublished versions, missing timestamps or future timestamps. The audit table was empty. |

The audit gap is consistent with [FareMatrixSeeder.CreateInitialVersion](../FareLang/FareLang/Data/FareMatrixSeeder.cs), which creates a published version and its rules without adding a publication. The aggregate cannot establish how the production version was created.

- **#99** — Preserve the version, both related rules and the empty publication history. Do not generate a publisher or publication timestamp, or substitute the effective date.
- **#101** — Require draft status and a matching revision before deletion. The publication FK cannot protect this published version because it has no audit row. Deleting it would cascade to its rules.
- **#103** — Use these counts, version number, effective date, vehicle distribution and audit gap as preliminary source reconciliation evidence. Recheck against the approved export snapshot and compare with the target after import.

## Verified raw transit integrity · Phase F, Query 14

**17 December 2026 at 19:03:44.785151 UTC** · The 52-field aggregate covers all four raw tables visible to the executing role. Every count matches Query 12.

| Source | Query 12 | Query 14 | Difference |
|---|---:|---:|---:|
| `public.routes` | 1,782 | 1,782 | 0 |
| `public.trips` | 1,929 | 1,929 | 0 |
| `public.stops` | 6,010 | 6,010 | 0 |
| `public.stop_times` | 81,056 | 81,056 | 0 |
| **Total** | **90,777** | **90,777** | **0** |

| Integrity check | Observed result |
|---|---|
| Identifiers and names | Zero null or blank route, trip or stop IDs. Zero missing route or stop names. No null route references on trips or null trip or stop references on visits. |
| Primary keys | Zero duplicate groups for each of the route, trip, stop and composite visit keys. |
| Foreign keys | Zero trips missing routes, visits missing trips or visits missing stops. Every route had trips and every trip had visits. |
| Visit order | All 1,929 trip IDs with visits started at 1. None started at zero or above 1. Sequence values ranged from 1 to 218. Zero null, negative, zero or invalid sequences. No trips with duplicate or null sequences or just one visit. |
| Coordinates | Zero null, non-finite or out-of-range values for either latitude or longitude. Zero stops failed these checks. Geographic range alone cannot establish platform accuracy. |

### Findings to preserve during selection and transfer

- **Unreferenced stop** — One stop had no visible visit, leaving 6,009 referenced stops. This is distinct from a visit pointing to a missing stop. Obtain a retention decision without deleting the source record.
- **Sequence gaps** — Five trips had five gap intervals with five missing sequence numbers in total. Numbering gaps alone cannot establish that a visit was lost. Preserve original sequences without filling gaps or renumbering.
- **Repeated visits** — 157 trips revisited stops. The 272 repeated trip/stop groups contained 274 visits beyond their first occurrences at distinct sequence positions. Keep every visit keyed by `(trip_id, stop_sequence)`. Deduplicating by stop would change route order and forward pair counts.

**Migration implications for #98, #99, #103 and #120** — Do not automatically remove, deduplicate or renumber rows. The trip fingerprint includes each original sequence, stop ID, name and numeric coordinates in visit order. Changing a sequence or omitting a revisit can invalidate the pinned digest and disconnect evidence. Reconcile the approved subset separately by key, order, fingerprint and pair counts. Full-source totals neither authorize all 90,777 rows nor identify which findings occur on the pilot.

## Verified pilot reconciliation · Phase F, Query 15

**17 December 2026 at 19:12:11.366841 UTC** · All 49 fields in each of six rows were reconciled with the [BE-04 pilot](BE-04.md), the two pinned identifiers and the expected layer-specific outputs. Each direction below had identical counts in raw visits, `farelang.route_stops` and `farelang.reviewed_route_stops`.

| Direction | Route ID | Trip ID | Visits | Distinct stops | Distinct sequences | Range | Forward pairs |
|---|---|---|---:|---:|---:|---|---:|
| Plaza Lawton → PITX | `MJ_OSM_9279677` | `MJ_TR_9279677` | 14 | 14 | 14 | 1–14 | 91 |
| PITX → Plaza Lawton | `MJ_OSM_9279638` | `MJ_TR_9279638` | 12 | 12 | 12 | 1–12 | 66 |

**Per layer** — Two directions, 26 ordered visits, 25 distinct stops and 157 forward pairs. Each layer's combined totals repeat on both directional rows and are counted once. All directional visit and pair differences were zero. Every historical comparison passed. The distinct-stop count is across both directions.

- Both raw fingerprints matched the pinned PostgreSQL references. No route or trip was missing or mismatched. All missing stop relationships, invalid sequences, missing stop identifiers and duplicate key groups were zero.
- Both views matched raw visits by direction and sequence. There were no missing or extra visits, stop ID or metadata mismatches, unexpected vehicles or rows outside the two pinned directions.
- In each view, all 14 outbound and 12 return distances were null and all confidence labels were `Not verified`. Each view had zero available distances, `Estimated`, `Verified`, null or unexpected confidence values. Reviewed eligibility was false on all 26 visits, with zero true and zero null flags. These results describe outputs only. Query 16 separately verified the reason for distance withholding.

**Null semantics** — The 38 non-applicable CSV cells remain `NULL`. The raw layer has no view comparison, distance, confidence or eligibility metrics. The base view has no eligibility metrics. These placeholders are distinct from the measured counts of null distance outputs. Raw fingerprint status is a direction-level check repeated on each layer.

### Pilot migration and reconciliation

- **#97** — Preserve the agreed read-only views. Test SQL Server serialization against both PostgreSQL pins, including ordered JSONB array text, escaping, numeric coordinate formatting, UTF-8 encoding and SHA-256. This source inspection did not independently test SQL Server fingerprint compatibility.
- **#99** — Load the authorized underlying transit and evidence rows. Preserve IDs, stop order, original names, coordinate precision and repeated visits. Do not bulk copy the reviewed output or replace null distances with zero.
- **#103** — Compare each direction and layer separately against these counts, keys, stop metadata and fingerprints. Compare time-sensitive outputs at equivalent review instants and investigate any differences.
- **#120** — Retain independent distance and service checks, expiry and fallback behavior. The two pilot directions remain a separate comparison within the approved dataset.

## Verified distance review evidence · Phase G, Query 16

**17 December 2026 at 19:20:41.977469 UTC** · The two 75-field rows repeat the global totals. Counted once, 26 stored readings match Query 10 and 26 reviewed visits with null distances match Query 15.

**Stored evidence** — All 26 readings were `Estimated` and unreviewed. Each had all three review fields absent. There were no partial or fully populated reviews, invalid complete reviews, current, expired or future reviews. Every reading had a nonblank source and method. None had an independent source. There were no `Verified` or unexpected labels, so all checks specific to verified evidence returned zero.

**Matching** — Two routes, two trips and two fingerprints formed two route/trip/fingerprint groups. Every reading matched both the current raw fingerprint and the corresponding pinned pilot fingerprint. None fell outside the pilot. No route, trip, stop, sequence or fingerprint was missing or mismatched. Both stored series started at zero and increased strictly, with no null, non-finite or invalid subsequent distances.

| Direction | Base visits | Exact stored matches | Withheld as unreviewed | Individually accepted | Complete after validity check | Predicted / actual null km | Output `Not verified` |
|---|---:|---:|---:|---:|---|---:|---:|
| Plaza Lawton → PITX | 14 | 14 | 14 | 0 | False | 14 / 14 | 14 |
| PITX → Plaza Lawton | 12 | 12 | 12 | 0 | False | 12 / 12 | 12 |

**Why the view withheld distances** — Without review timestamps, no reading satisfied `reviewed_at <= statement_timestamp() < valid_until`. The left join retained every visit with a null joined distance. Both directions failed the whole-trip completeness test. Every rejection was classified as unreviewed. No accepted reading was withheld solely because of another visit. No reviewed visits were missing and no distance or confidence output differed from the deployed logic.

**Transfer requirement** — Preserve the original estimates, fingerprints, ordering and absent review fields for authorized evidence. Derive null distance and `Not verified` at read time. The stored confidence label alone does not block the join. Service eligibility is evaluated independently in Query 17.

## Verified service reviews and fare eligibility · Phase G, Query 17

**17 December 2026 at 19:26:35.017994 UTC** · Both 62-column rows agree with Queries 12 and 15. The repeated global totals count once. There were zero stored or currently valid service reviews and 26 reviewed visits, all with `fare_eligible = false`.

| Direction | Expected / base / reviewed visits | Reason | Eligible | Ineligible | Null eligibility | Mismatches |
|---|---:|---|---:|---:|---:|---:|
| Plaza Lawton → PITX | 14 / 14 / 14 | `NO_SERVICE_REVIEW` | 0 | 14 | 0 | 0 |
| PITX → Plaza Lawton | 12 / 12 / 12 | `NO_SERVICE_REVIEW` | 0 | 12 | 0 | 0 |

**Why eligibility was false** — No service review matched the route, trip, current fingerprint and validity window. The deployed view applied `COALESCE(s.fare_eligible, false)` independently of distance approval. Matched service activity and vehicle class acceptance were both `NULL` because no review existed. Neither field establishes inactivity or a rejected vehicle class.

All direction and baseline comparisons passed. With an empty service table, all review group, relationship, fingerprint, activity, validity, missing-field and eligibility conflict counts were zero. No visit was eligible without a current review or the required service conditions. This snapshot verifies the fallback only.

## Historical counts and available exports

| Observation date | Source | Reported result |
|---|---|---|
| 14 December 2026 | [BE-05 comparison](BE-05.md) | The owner's Modern export matched 1,642 ordered visits in development PostgreSQL. |
| 15 December 2026 | [BE-04 pilot](BE-04.md) | Two directions, 25 distinct stops, 26 visits and 157 forward pairs. Outbound had 14 visits and 91 pairs. Return had 12 visits and 66 pairs. |
| 15 December 2026 | [Publication QA](qa-2026-12-15.md) | One published fare version and zero publication audit entries. |
| 15 December 2026 | [Pilot review](pilot-review.md) and [evidence audit](pilot-evidence-audit.md) | 26 draft readings, zero approved readings and zero service reviews. None of the 157 journeys had verified distance or confirmed fare eligibility. |
| 16 December 2026 | [Supabase comparison](https://github.com/Lanceace5432/FareLang/blob/8f06d2f12adaee6c8884470fbc990fc8b96b41aa/README.md#modern-jeepney-data-in-supabase) | 65 routes, 65 trips, 1,152 stops and 1,642 ordered visits in the compared import. Of the 65 directions, 63 were Modern candidates and two were historical electric services from 2015. |

These figures describe the compared datasets. The shared source tables may contain unrelated services. [BE-04](BE-04.md) records 12 of 77 source patterns held back during review. The [coverage plan](coverage-plan.md) reports 26,971 forward pairs across the 65 imported patterns before exclusions. Pairs are calculated journeys, separate from stored visits.

The owner's private `FareLang-Modern-CSV.zip` is referenced in BE-04. The [ignore rules](../.gitignore) cover the archive, workbooks, evidence files and `routes.csv`, `trips.csv`, `stops.csv`, `stop_times.csv`. No transfer-ready export or database backup was found in the inspected workspace. The EF snapshot describes structure. [PilotMap.json](../FareLang/FareLang/Data/PilotMap.json) and the [six coverage files](../FareLang/FareLang/wwwroot/coverage/) provide map data and cannot establish approvals.

## Column inventory and repository behavior

**Reading the tables** — PK means primary key, the unique identifier for a row. FK means foreign key, a reference to another table. A trailing `?` marks a nullable column. All other listed base-table columns are required. `timestamptz` means PostgreSQL `timestamp with time zone`. Query 03 verified column names, types and nullability for the 11 objects listed above. Queries 04–07 verified the nine PKs, five FKs, 17 checks and 12 indexes. Query 11 verified both view definitions. Application behavior is based on repository code. Excluded structures remain repository-only at column level.

### Fare versions, rules and publication history

Sources include the [fare entities](../FareLang/FareLang/Data/FareMatrixEntities.cs), [context](https://github.com/Lanceace5432/FareLang/blob/8f06d2f12adaee6c8884470fbc990fc8b96b41aa/FareLang/FareLang/Data/FareLangDbContext.cs), [repository](../FareLang/FareLang/Services/FareMatrixRepository.cs) and [publication guide](fare-publication.md).

| Table in `farelang` | Column | PostgreSQL type | Constraint or use |
|---|---|---|---|
| `FareMatrixVersions` | `Id` | `integer` | Identity PK |
| | `VersionNumber` | `integer` | Unique business number |
| | `EffectiveDate` | `date` | First applicable date |
| | `Status` | `integer` | Draft 0, Published 1. Unique filtered index on status 0 permits one draft. |
| | `Source`, `ChangeNote` | `text` | Fare reference and reason for change |
| | `CreatedBy` | `text?` | Creator identifier |
| | `CreatedAtUtc`, `UpdatedAtUtc` | `timestamptz?` | Creation and update times |
| | `Revision` | `uuid?` | EF checks revision and status to detect concurrent edits. |
| `FareRules` | `Id` | `integer` | Identity PK |
| | `FareMatrixVersionEntityId` | `integer` | FK to `FareMatrixVersions.Id`, cascade delete |
| | `JeepneyType` | `integer` | Traditional 0, Modern 1. Unique together with the version FK. |
| | `BaseFare`, `RatePerKm` | `numeric` | No declared precision or scale |
| `FarePublications` | `VersionId` | `integer` | PK and FK to `FareMatrixVersions.Id`, restrict delete |
| | `PublishedBy` | `text` | Required publisher identifier |
| | `PublishedAtUtc` | `timestamptz` | Publication time |

One version can have several rules and at most one audit entry. The [status enum](../FareLang/FareLang/Services/FareMatrixStatus.cs) and [vehicle enum](../FareLang/FareLang/Services/FareCalculationService.cs) define the integer meanings. The [draft form](../FareLang/FareLang/Models/FareMatrixDraftModel.cs) requires positive fares with at most two decimal places. That validation cannot establish the scale of historical values.

The application selects the latest applicable published version by Manila date, then highest version number. Publishing promotes the saved draft, clears its revision and records the audit entry. The [seeder](../FareLang/FareLang/Data/FareMatrixSeeder.cs) creates published version 1 effective 28 September 2026 when the versions table is empty. It supplies Traditional base/rate of 14.00/2.00 and Modern 17.00/2.40 without an audit entry. Preserve legitimate gaps in history. Never infer a publisher or publication time from the effective date.

### Raw transit data

The 12 returned transit columns, four primary keys and three foreign keys match the [BE-04 setup definitions](BE-04.md).

| Table in `public` | Columns and PostgreSQL types | Keys and relationships |
|---|---|---|
| `routes` | `route_id text`, `route_long_name text`, `route_desc text?` | PK `route_id`. Names can repeat. |
| `trips` | `trip_id text`, `route_id text` | PK `trip_id`. FK `route_id` → `routes.route_id`. |
| `stops` | `stop_id text`, `stop_name text`, `stop_lat double precision`, `stop_lon double precision` | PK `stop_id`. Coordinates are WGS84 degrees. |
| `stop_times` | `trip_id text`, `stop_sequence integer`, `stop_id text` | PK `(trip_id, stop_sequence)`. FKs `trip_id` → `trips.trip_id` and `stop_id` → `stops.stop_id`. |

A trip belongs to one route. A stop can appear on many trips or several times on the same trip. Preserve sequence values and order visits by `stop_sequence` within each trip. The export starts at 1. The raw setup SQL has no positive-sequence check. Keep return trips separate and retain distinct arrival and departure platforms.

### Route review evidence

The [review SQL](pilot-distance-review.sql) defines both tables below in `farelang`. Their common fields are `route_id text`, `trip_id text`, `trip_fingerprint text`, `source text`, `reviewed_by`, `reviewed_at` and `valid_until`. The fingerprint must contain 64 lowercase hexadecimal characters. Source must contain non-whitespace text.

| Table | Additional or review columns | Keys and checks |
|---|---|---|
| `trip_distance_readings` | `stop_sequence integer`, `stop_id text` | PK `(route_id, trip_id, trip_fingerprint, stop_sequence)`. Sequence ≥ 1 and nonblank stop ID. |
| | `cumulative_km numeric` | Zero at sequence 1, positive and finite thereafter. No declared scale. |
| | `confidence text`, `method text`, `independent_source text?` | `Estimated` or `Verified`. Method must be nonblank. Verified requires a nonblank independent source distinct from the trimmed source. |
| | `reviewed_by text?`, `reviewed_at timestamptz?`, `valid_until timestamptz?` | All three absent for a candidate or all three present for a review. |
| `trip_service_reviews` | `operator_name text`, `vehicle_class text` | PK `(route_id, trip_id, trip_fingerprint)`. Both fields must be nonblank. |
| | `service_active boolean`, `fare_eligible boolean` | Verified default is false. Eligibility requires active service and class `Air-conditioned Modern` or `Electric` for eligibility. |
| | `reviewed_by text`, `reviewed_at timestamptz`, `valid_until timestamptz` | All three required. |

Both tables require a nonblank reviewer and finite timestamps with expiry after review when review fields are present. The script enables row-level security on both tables. It declares no FKs to transit tables. The views match evidence by route, trip and fingerprint, plus sequence and stop ID for distances. Agree on retention of older fingerprints before adding target FKs.

### Verified route views · Phase I, Query 11

Both complete `pg_get_viewdef` results were exported on **17 December 2026 at 18:42:53.923317 UTC**. The character counts match the CSV. Comparison with [route-stops.sql](route-stops.sql) and [pilot-distance-review.sql](pilot-distance-review.sql) found no semantic discrepancies. PostgreSQL expanded aliases, casts, row comparisons and `r.*`. The dependency export resolves the unqualified base tables to `public`. The [appendix](#exported-view-definitions) preserves the full returned SELECT text.

| View in `farelang` | Characters | Direct relation dependencies |
|---|---:|---|
| `route_stops` | 1,718 | 4 tables · `public.routes`, `public.trips`, `public.stops`, `public.stop_times` |
| `reviewed_route_stops` | 2,578 | 1 view · `farelang.route_stops` and 2 tables · `farelang.trip_distance_readings`, `farelang.trip_service_reviews` |

| View in `farelang` | Output and behavior |
|---|---|
| [`route_stops`](route-stops.sql) | `route_id text?`, `trip_id text?`, `vehicle text?`, `stop_sequence integer?`, `stop_id text?`, `stop_name text?`, `latitude double precision?`, `longitude double precision?`, `cumulative_km numeric?`, `confidence text?`. The pilot SQL returns Modern, null distance and `Not verified`. |
| [`reviewed_route_stops`](pilot-distance-review.sql) | Same output plus `fare_eligible boolean?`. The repository view substitutes false when a current service review is missing. Distance and confidence depend on complete current evidence. |

Query 03 reported every view column as nullable. Query 10 found only null distances in both views. The base view returns a literal null. The reviewed result alone cannot establish which evidence conditions failed. Query 16 confirmed that all 26 readings were unreviewed at its observation time.

The base view selects only Plaza Lawton → PITX (`MJ_OSM_9279677` / `MJ_TR_9279677`) and PITX → Plaza Lawton (`MJ_OSM_9279638` / `MJ_TR_9279638`). The SHA-256 fingerprint covers sequence, stop ID, name and coordinates in visit order. Reusing a trip ID must never cause a changed route to inherit earlier approval.

**SQL Server parity requirements for #97 and #120**

- **Pin and hash the complete direction.** The migration uses the same two route/trip pairs and SHA-256 pins. It builds ordered JSON with `STRING_AGG`, JSON escaping, unescaped slashes and `G15` coordinates formatted with `en-US`, then hashes UTF-8 bytes. The reviewed view reuses the pin after the base view matches it. This differs from PostgreSQL’s second hash of the trip. Preserve the exact visit order, IDs, names and coordinates. The pilot formatting does not establish universal JSONB serialization equivalence for new data.
- **Use one UTC instant per statement.** Apply `reviewed_at <= as_of AND as_of < valid_until` independently to distance and service evidence. Preserve fractional precision. Keep these conditions in the left joins so missing or expired reviews leave stops visible. Test the inclusive start and exclusive expiry boundaries.
- **Evaluate the whole direction.** Match distances on route, trip, fingerprint, sequence and stop ID. Use `LAG` in stop order within each route/trip. Reproduce `BOOL_AND` with a partition-wide aggregate over pass/fail flags. Every visit needs a distance and each visit after sequence 1 must exceed its predecessor. A failed direction yields null kilometers and `Not verified` throughout. A complete one exposes each reading's distance and confidence.
- **Keep service decisions independent.** Match current service reviews by route, trip and fingerprint. Preserve `COALESCE(s.fare_eligible, false)` with a bit-valued false fallback. Neither a complete distance series nor a confidence label grants eligibility. The service table checks constrain activity and vehicle class. The deployed view reads the stored flag.

The [route reader](../FareLang/FareLang/Services/RouteData.cs) selects the reviewed view. [RouteSnapshot](../FareLang/FareLang/Services/RouteSnapshot.cs) orders visits and checks intervening readings. It limits one snapshot to 2,000 readings and 5,000 forward pairs before deduplication. The documented full import exceeds the pair limit. Preserve pilot filtering or agree on separate batches before expanding coverage.

### Excluded records, historical structures and migration metadata

| Object in `farelang` | Repository definition |
|---|---|
| [`AdminAccounts`](https://github.com/Lanceace5432/FareLang/blob/8f06d2f12adaee6c8884470fbc990fc8b96b41aa/FareLang/FareLang/Data/AdminAccount.cs) | `Id uuid` PK, `FullName text`, `Email text`, unique `NormalizedEmail text`, `PasswordHash text`, `RequestedAtUtc timestamptz`, `ApprovedAtUtc timestamptz?`. Null approval means pending. |
| [`ReportTickets`](../archive/postgresql/Migrations/20261213065520_AddReportTickets.cs) | `Reference uuid` PK, `Type integer`, `Details text`, `TripDetails text?`, `ConsentGiven boolean`, `CreatedAtUtc timestamptz`, `Status text`. |
| `__EFMigrationsHistory` | EF-managed migration tracking configured in the backend. Live structure and applied entries unverified. |

The PostgreSQL context and snapshot at `8f06d2f` omit `ReportTickets`. No later PostgreSQL migration in that baseline explicitly drops it. The source deployment history remains unknown.

## Exclusions and privacy

**Team decision** — The SQL Server application will use one configured administrator. Omit `AdminAccounts` from the target schema and transfer. Keep account records and credentials outside inspection and migration. Query 01 confirmed only the source table's schema, name and type. Exclude source EF history. SQL Server maintains its own migration record.

| Exclusion | Reason |
|---|---|
| Credentials, connection strings, API keys, password hashes and sessions | Sensitive, environment-specific authentication material |
| Old account applications and existing administrator records | Personal information outside the fare and transit transfer |
| Report tickets, private trip details, evidence worksheets and attachments | May contain private reports or identifying information |
| Unrelated transit records and services | Exclude routes outside the original 65-route dataset and trips, stops, visits or evidence unrelated to it. Keep shared stops referenced by approved trips. |
| Supabase-managed services and system catalogs | Provider-specific infrastructure outside the application transfer |
| Demo trips, test fixtures and derived planning estimates as approvals | Cannot establish actual operations, measured distances or approval |

Review `CreatedBy`, `PublishedBy`, `reviewed_by`, free-text notes and source references before export. Agree on authorized identifiers or consistent pseudonyms for required audit fields. Hold affected records for review if privacy requirements conflict with required evidence. Preserve the distinction between missing evidence and an approved review.

## PostgreSQL to SQL Server mappings

These types follow the migration in PR #145. Source profiles describe the observed values at verification time.

| PostgreSQL source | SQL Server type | Preservation rule |
|---|---|---|
| `integer` | `int` | Preserve enum codes, stop order and ID relationships. Coordinate generation for new keys. |
| `uuid` | `uniqueidentifier` | Keep existing GUIDs, including nullable draft revisions. |
| `boolean` | `bit` | Map the verified `fare_eligible` base-table default to `bit NOT NULL DEFAULT (0)`. Preserve explicit true and false values. |
| `date` | `date` | Preserve Manila effective dates without time conversion. |
| `timestamptz` | `datetime2(6)` | Normalize to UTC before dropping the offset. Preserve microseconds and review boundaries. |
| Fare `numeric` | `decimal(18,2)` for `BaseFare` and `RatePerKm` | Query 09 also found no loss at the original migration scale of six. |
| Distance `numeric` | `decimal(18,9)` for `cumulative_km` | Query 10 confirmed stored values fit. Preserve null outputs in both views. |
| `double precision` | `float(53)` | Check coordinate round trips and fingerprint compatibility. |
| Transit ID `text` | `nvarchar(200)` with `Latin1_General_100_BIN2` | Case-sensitive. Check UTF-16 length and trailing spaces before import. Never truncate or trim. The public snapshot separately limits displayed IDs and names to 128 characters. |
| Confidence `text` | `nvarchar(max)` with `Latin1_General_100_BIN2` | Preserve stored `Estimated` and `Verified` labels. `Not verified` is the view fallback when reviewed distances are unavailable. |
| Other stored `text` | `nvarchar(max)` | Preserve Unicode names and source references. Binary comparison applies to selected evidence fields. |
| Fingerprint `text` | `varchar(64)` with `Latin1_General_100_BIN2` | Exactly 64 lowercase hexadecimal characters. |

Preserve nullability throughout. Missing kilometers must remain null because zero has a specific meaning at the first visit.

## Transfer patch inspection

**Static review only** · `99-FareLang.Transfer.patch` · SHA-256 `E37DE5CE614F6EBEF6624FC388DA57B05E20C9E21B10C5D901D804729F15A7AA`. The patch was neither applied nor executed. References use the proposed files under `tools/FareLang.Transfer/` and their new-file line numbers. The inspected patch contains the project file, `Program.cs` and `Snapshot.cs`. It contains no SQL Server table or view definitions.

`Program.cs:19–24` calls `Snapshot.ReadAsync` and `Snapshot.CopyAsync`. In `Snapshot.cs:10–51`, the record has four data sets. `ReadAsync` opens a repeatable-read, read-only PostgreSQL transaction and its local `ReadTableAsync` assigns each result a destination name. `CopyAsync` at lines 96–120 uses that name under `[farelang]` for each bulk copy.

| Direct Supabase read | Intended SQL Server bulk destination | Evidence in `Snapshot.cs` |
|---|---|---|
| `farelang."FareMatrixVersions"` | `[farelang].[FareMatrixVersions]` | `ReadAsync:33–37` selects all statuses, including any draft, creator metadata and revision. Effective date is cast to timestamp. |
| `farelang."FareRules"` | `[farelang].[FareRules]` | `ReadAsync:38–41` selects IDs, vehicle and both amounts. |
| `farelang."FarePublications"` | `[farelang].[FarePublications]` | `ReadAsync:42–44` selects version, publisher and UTC publication time. |
| `farelang.reviewed_route_stops` (view) | `[farelang].[reviewed_route_stops]` | `ReadAsync:45–49` selects all 11 derived output columns. `CopyAsync:112–120` writes those rows directly as a snapshot. |

**What crosses the boundary**

- `Snapshot.ReadAsync:32–49` is the entire read list. There is no separate read or transfer of `public.routes`, `trips`, `stops`, `stop_times`, the base `route_stops` view or either review table. Those relations contribute indirectly to the reviewed view. Projected IDs, visit order, names and coordinates do not reconstruct the full source tables.
- `Snapshot.Validate:54–79` checks the fare version, rule and publication relationships used by the tool. `Validate:81–93` rejects any eligible row, non-null distance or confidence other than `Not verified`. It requires 26 visits, two paths and 157 journeys. This prevents freezing temporary approvals. Query 10 alone does not establish that all these conditions pass.
- `ReadAsync:45–49` and `Validate:83–89` retain only the allowed output confidence and eligibility flags. No fingerprint, original distance evidence, evidence confidence, method, sources, independent source, reviewer, review timestamps, expiry, operator, vehicle class or active-service evidence is copied. Fare publication timestamps are a separate field. The snapshot cannot recalculate validity, confidence or eligibility as reviews change or expire.
- `CopyAsync:96–137` validates first, checks that all four destinations are empty, uses a serializable transaction, preserves identities and nulls, checks constraints, and compares counts and row sets after copying. `Program.cs:5–8, 21–23` and `CopyAsync:133–137` show that rehearsal performs writes before rollback. A code inspection requires no rehearsal.

**Confirmed discrepancy with PR #145**

The prototype’s fourth destination is a read-only view in the finalized mapping. The prototype omits all four transit and both evidence tables. Its snapshot would lose the 26 stored estimates behind the null distances and could freeze time-dependent decisions.
The #99 transfer boundary is the nine physical tables. Keep both views as comparison outputs and retain the existing validation and rollback safeguards. The patch remains unapplied.

## REV-02.02 dependencies and migration risks

### Target baseline and transfer dependencies

**Team coordination** — Ace reported a prototype based on `47f361d19e557998569cc5d0096f6b496d2542a6` with migration `20261217141050_InitialSqlServer`. Rhea owns the official consolidated migration under #97. She received and reviewed Ace's migration patch and reports `decimal(18,6)` for fares and `decimal(18,9)` for cumulative distances. These figures describe the earlier migration patch. PR #145 supersedes the prototype with `20261217190243_InitialSqlServer`, retaining the distance scale and changing the fare scale to two. The separate transfer patch remains unapplied.

| Work item | Dependency and verification |
|---|---|
| [#97 · REV-02.02](https://github.com/Lanceace5432/FareLang/issues/97) | PR #145 supplies the reviewed `ApplicationDbContext` contract. The original prototype and PostgreSQL migration histories are excluded from the new import target. |
| [#99 · Data import](https://github.com/Lanceace5432/FareLang/issues/99) | Reuse `FareLang.Transfer` with the final #97 mappings. Replace the reviewed-view write with parent-first loads of the approved transit and review evidence rows under #99 and #120. Retain source validation, pilot checks, empty-target protection, identity and null preservation, constraint checks, read-back comparisons and transactional rehearsal rollback. Verify the derived views separately. |
| [#101 · Draft updates and deletion](https://github.com/Lanceace5432/FareLang/issues/101) | Preserve the [repository](../FareLang/FareLang/Services/FareMatrixRepository.cs) safeguards. Check status and revision on writes, rotate the revision on save, reject stale edits and discards, and clear the revision on publication. Restore history through a new draft without overwriting an open one. Deleting a version cascades to its rules. The publication FK blocks deletion only when an audit row exists. Enforce draft-only deletion even for older published versions without audits. |

**Schema-only setup** — In PR #145, [Program.cs](https://github.com/Lanceace5432/FareLang/blob/b233c9682f457743819a6cffe6f0f18b7837628c/FareLang/FareLang/Program.cs) runs migrations for `--schema-only` and enables sample seeding only for `--migrate`. [SqlServerSetup.cs](https://github.com/Lanceace5432/FareLang/blob/b233c9682f457743819a6cffe6f0f18b7837628c/FareLang/FareLang/Data/SqlServerSetup.cs) registers seeding conditionally. The guide specifies a fresh SQL Server 2019+ import target with compatibility level 130 or higher, one EF history row and empty business tables before transfer. Existing prototype databases stay separate.

### Migration risks

| Dependency | Transfer consideration |
|---|---|
| Foreign keys (#97) | All five preserve `NO ACTION` updates. Only fare rules cascade on version deletion. Publications and the three transit links block deletion of referenced parents. |
| Schema and load order (#99) | Load versions before rules and audits, routes before trips, trips and stops before visits, then evidence. Resolve parent ID mappings before inserting children and reconcile all five links for orphans. |
| Primary keys | Preserve all nine keys, including `VersionId` for publications and the three composite keys in source order. Fingerprints distinguish evidence revisions. |
| ID generation (#97) | Both fare IDs use `int IDENTITY(1,1)`. PostgreSQL sequence positions were outside the source verification scope. |
| Explicit IDs and reseeding (#99) | Avoid sample seeding. Preserve version and rule IDs using an identity-preserving load such as `IDENTITY_INSERT` for one table at a time. Retain matching rule and publication references. After loading, compare each target identity with its highest stored ID. Reseed only if needed to avoid collisions, preserve any higher existing allocation and check integer headroom. Handle empty targets separately. Validate future inserts on an isolated target. |
| Fare integrity | Retain unique version numbers, one draft, unique vehicle rules per version, publication restrictions and concurrent edit checks. Preserve older published versions without audit entries. |
| Review integrity | Preserve fingerprint inputs and historical evidence. The pinned pilot does not establish compatibility for arbitrary coordinate formats or additional directions. |
| Provider boundary | Keep the historical PostgreSQL migration files and deployed SQL in this inventory separate from SQL Server setup. |
| Access and validation | Limit runtime reads to approved views and required fare objects. Agree on equivalent evidence protections and adapt the [rollback review tests](test-pilot-distance-review.sql) for isolated target validation. |

## Verification checklist

- [x] Phase A, Query 01 — Reconcile the 13 visible tables and views in the two queried schemas.
- [x] Phase A, Query 02 — Check additional object types and reconcile both intentional omissions and the two sequences.
- [x] Phase B, Query 03 — Verify 75 column names, types, nullability, lengths, precision, scale, generation flags, default presence and both fare identity modes and sequence associations.
- [x] Phase C, Query 04 — Verify nine primary key names, ordered columns and enforcement flags. Record zero separately declared unique constraints.
- [x] Phase C, Query 05 — Verify five foreign keys, ordered column pairs, update and delete rules, matching, validation and deferral flags.
- [x] Phase C, Query 06 — Record all 17 deployed check names and expressions and verify validation and inheritance flags.
- [x] Phase C, Query 07 — Reconcile nine primary key indexes and three standalone unique indexes, including key order and the exact draft predicate.
- [x] Phase C, Query 08 — Verify the eligibility default, identity sequence settings, ownership and catalog-tracked dependents. Current and next values were outside scope.
- [x] Phase H, Query 09 — Verify fare counts, range, whole digits, stored and required scales, finite values and lossless fit for both proposed types.
- [x] Phase H, Query 10 — Verify the stored distance profile, both decimal mappings and the separate all-null outputs of both route views.
- [x] Inspect the transfer patch as code only. Confirm four direct reads and bulk destinations, the pilot guard and the missing transit and review evidence loads.
- [x] Reconcile the #97 guide and migration in PR #145 against the source columns, keys, checks, indexes, numeric profiles, views and exclusions.
- [x] Phase I, Query 11 — Verify both deployed definitions, their direct dependencies, filters, fingerprints, validity windows, completeness, confidence and eligibility against repository SQL.
- [x] Phase D, Query 12 — Record all 11 production counts separately from the historical import and derived view totals.
- [x] Phase E, Query 13 — Reconcile version status, dates, revision flags, rule completeness and the existing publication audit gap.
- [x] Phase F, Query 14 — Reconcile raw counts, keys, references, identifiers, sequence integrity, repeated visits and coordinate quality.
- [x] Phase F, Query 15 — Reconcile both pinned directions across raw visits and both views, including keys, fingerprints, forward pairs, distances, confidence and eligibility against the pilot baseline.
- [x] Phase G, Query 16 — Verify stored distance evidence, relationships, fingerprints, review windows and completeness. Reconcile withholding reasons against the reviewed output.
- [x] Phase G, Query 17 — Reconcile service evidence, current fingerprint matches, validity windows, activity, eligibility and the reviewed view fallback in one aggregate check.

## Migration handoff and retirement dependency

**Operational decision** — Supabase is paused. SQL Server will be the sole operational database. The local application will have no runtime dependency on Supabase or a deployed backend.

**Backup availability unconfirmed** — A complete local backup of the Supabase database is required before permanent retirement. Keep it separate from the limited operational import and outside Git. The migration tasks own backup creation, extraction of the approved dataset, transfer and reconciliation. None of these actions was performed under #98.

**Inventory limits** — Source verification closed with Queries 01–17. `ReportTickets` was absent from the inspected objects and remains excluded. The exports do not establish grants, row policies, trigger or function coverage, all text lengths or case collisions, or a final transfer snapshot. Credentials and private records remain excluded.

## Exported view definitions

Query 11 · Exact SELECT definitions returned by PostgreSQL, including both pinned digests. These are reference text for comparison. Grants and access policies require separate verification.

### farelang.route_stops

```sql
 WITH reviewed(route_id, trip_id, fingerprint) AS (
         VALUES ('MJ_OSM_9279677'::text,'MJ_TR_9279677'::text,'0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3'::text), ('MJ_OSM_9279638'::text,'MJ_TR_9279638'::text,'9f909c401d614a9de4a510da63607db38569d707c1670d80f4049c9d009a13f8'::text)
        ), readings AS (
         SELECT p.route_id,
            p.trip_id,
            st.stop_sequence,
            st.stop_id,
            s.stop_name,
            s.stop_lat,
            s.stop_lon
           FROM ((((reviewed p
             JOIN routes r ON ((r.route_id = p.route_id)))
             JOIN trips t ON (((t.route_id = r.route_id) AND (t.trip_id = p.trip_id))))
             JOIN stop_times st ON ((st.trip_id = t.trip_id)))
             LEFT JOIN stops s ON ((s.stop_id = st.stop_id)))
        ), actual AS (
         SELECT readings_1.route_id,
            readings_1.trip_id,
            encode(sha256(convert_to((jsonb_agg(jsonb_build_array(readings_1.stop_sequence, readings_1.stop_id, readings_1.stop_name, (readings_1.stop_lat)::numeric, (readings_1.stop_lon)::numeric) ORDER BY readings_1.stop_sequence))::text, 'UTF8'::name)), 'hex'::text) AS fingerprint
           FROM readings readings_1
          GROUP BY readings_1.route_id, readings_1.trip_id
        )
 SELECT readings.route_id,
    readings.trip_id,
    'Modern'::text AS vehicle,
    readings.stop_sequence,
    readings.stop_id,
    readings.stop_name,
    readings.stop_lat AS latitude,
    readings.stop_lon AS longitude,
    NULL::numeric AS cumulative_km,
    'Not verified'::text AS confidence
   FROM ((readings
     JOIN actual USING (route_id, trip_id))
     JOIN reviewed USING (route_id, trip_id, fingerprint));
```

### farelang.reviewed_route_stops

```sql
 WITH trips AS (
         SELECT route_stops.route_id,
            route_stops.trip_id,
            encode(sha256(convert_to((jsonb_agg(jsonb_build_array(route_stops.stop_sequence, route_stops.stop_id, route_stops.stop_name, (route_stops.latitude)::numeric, (route_stops.longitude)::numeric) ORDER BY route_stops.stop_sequence))::text, 'UTF8'::name)), 'hex'::text) AS trip_fingerprint
           FROM farelang.route_stops
          GROUP BY route_stops.route_id, route_stops.trip_id
        ), readings AS (
         SELECT p.route_id,
            p.trip_id,
            t.trip_fingerprint,
            p.vehicle,
            p.stop_sequence,
            p.stop_id,
            p.stop_name,
            p.latitude,
            p.longitude,
            d.cumulative_km,
            d.confidence,
            lag(d.cumulative_km) OVER (PARTITION BY p.route_id, p.trip_id ORDER BY p.stop_sequence) AS previous_km
           FROM ((farelang.route_stops p
             JOIN trips t USING (route_id, trip_id))
             LEFT JOIN farelang.trip_distance_readings d ON ((((d.route_id = p.route_id) AND (d.trip_id = p.trip_id) AND (d.trip_fingerprint = t.trip_fingerprint) AND (d.stop_sequence = p.stop_sequence) AND (d.stop_id = p.stop_id)) AND (d.reviewed_at <= statement_timestamp()) AND (statement_timestamp() < d.valid_until))))
        ), checked AS (
         SELECT r.route_id,
            r.trip_id,
            r.trip_fingerprint,
            r.vehicle,
            r.stop_sequence,
            r.stop_id,
            r.stop_name,
            r.latitude,
            r.longitude,
            r.cumulative_km,
            r.confidence,
            r.previous_km,
            bool_and(((r.cumulative_km IS NOT NULL) AND ((r.stop_sequence = 1) OR (r.cumulative_km > r.previous_km)))) OVER (PARTITION BY r.route_id, r.trip_id) AS complete
           FROM readings r
        )
 SELECT c.route_id,
    c.trip_id,
    c.vehicle,
    c.stop_sequence,
    c.stop_id,
    c.stop_name,
    c.latitude,
    c.longitude,
        CASE
            WHEN c.complete THEN c.cumulative_km
            ELSE NULL::numeric
        END AS cumulative_km,
        CASE
            WHEN c.complete THEN c.confidence
            ELSE 'Not verified'::text
        END AS confidence,
    COALESCE(s.fare_eligible, false) AS fare_eligible
   FROM (checked c
     LEFT JOIN farelang.trip_service_reviews s ON ((((s.route_id = c.route_id) AND (s.trip_id = c.trip_id) AND (s.trip_fingerprint = c.trip_fingerprint)) AND (s.reviewed_at <= statement_timestamp()) AND (statement_timestamp() < s.valid_until))));
```
