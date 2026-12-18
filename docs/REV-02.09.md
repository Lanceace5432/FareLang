# FareLang SQL Server data dictionary

[REV-02.09 · #118](https://github.com/Lanceace5432/FareLang/issues/118) · [Setup](../README.md#set-up-the-backend) · [Migration guide](REV-02.02.md) · [Source inventory](REV-02-03-supabase-inventory.md) · [Verify in SSMS](#verify-in-ssms)

The `farelang` schema stores **nine application tables**. Three hold fares and publication history, four hold raw transit data and two hold review evidence. Two read-only views combine transit and review data for the pilot. This dictionary covers [`20261217190243_InitialSqlServer`](../FareLang/FareLang/Migrations/SqlServer/20261217190243_InitialSqlServer.cs) in [`ApplicationDbContext`](../FareLang/FareLang/Data/ApplicationDbContext.cs).

| Data | SQL Server objects | Origin and use |
|---|---|---|
| [Fare management](#fare-management) | [FareMatrixVersions](#farematrixversions), [FareRules](#farerules), [FarePublications](#farepublications) | Preserve the three corresponding `farelang` tables, including any gaps in publication history. |
| [Raw transit](#raw-transit) | [Routes](#routes), [Trips](#trips), [Stops](#stops), [StopTimes](#stoptimes) | Import the approved subset of `public.routes`, `public.trips`, `public.stops` and `public.stop_times` in the source inventory. |
| [Review evidence](#review-evidence) | [TripDistanceReadings](#tripdistancereadings), [TripServiceReviews](#tripservicereviews) | Keep the source `farelang.trip_distance_readings` and `farelang.trip_service_reviews` evidence, including draft readings and expired reviews. |
| [Derived views](#derived-views) | [route_stops](#route_stops), [reviewed_route_stops](#reviewed_route_stops) | SQL Server computes both views at query time. Load the underlying tables only. |

EF Core manages `farelang.__EFMigrationsHistory` separately. The local administrator comes from configuration. Exclude account records, credentials and source migration history from the transfer.

## Entity relationship diagram

[Open the full-size diagram](farelang-erd.svg)

![The five foreign keys connect versions to rules and publications, routes to trips, and trips and stops to visits. Both evidence tables have independent keys.](farelang-erd.svg)

Each child row requires exactly one parent for each foreign key. All five keys use `ON UPDATE NO ACTION`. On deletion, `NO ACTION` blocks a parent delete while references remain. Only the version-to-rule link cascades.

| Parent key | Child foreign key | Children per parent | On delete |
|---|---|---|---|
| `FareMatrixVersions.Id` | `FareRules.FareMatrixVersionEntityId` | 0 to many | `CASCADE` |
| `FareMatrixVersions.Id` | `FarePublications.VersionId` | 0 or 1 | `NO ACTION` |
| `Routes.route_id` | `Trips.route_id` | 0 to many | `NO ACTION` |
| `Trips.trip_id` | `StopTimes.trip_id` | 0 to many | `NO ACTION` |
| `Stops.stop_id` | `StopTimes.stop_id` | 0 to many | `NO ACTION` |

A publication protects its version from deletion. An older published version may have no audit row, so the [repository](../FareLang/FareLang/Services/FareMatrixRepository.cs) also restricts discards to drafts. Fare rules apply by vehicle type. There is no foreign key between routes and fares.

## Reading the column tables

- **Keys and indexes.** Each table has a unique clustered primary key named `PK_<table>`. Numbers after PK give the column order. FK names follow `FK_<child>_<parent>_<column>`. The five additional indexes listed below are nonclustered.
- **Defaults.** Only `TripServiceReviews.fare_eligible` has a SQL default, `0`. Two integer IDs use `IDENTITY(1,1)`. A nullable field allows SQL `NULL`. The views have no defaults, keys or indexes of their own.
- **Types and time.** `decimal(p,s)` gives total digits and fractional digits. `float(53)` uses approximate double precision. The app treats `datetime2(6)` as UTC with microsecond precision. SQL Server stores no time zone offset. Effective dates use the Philippine calendar.
- **Text.** All `route_id`, `trip_id`, `stop_id` and `trip_fingerprint` columns use `Latin1_General_100_BIN2`. So do the distance table’s `confidence`, `source` and `independent_source`, the service table’s `vehicle_class` and the reviewed view’s `confidence`. Other text uses the database default collation. Below, *nonblank* requires a character other than a space or code points 9–13.

## Fare management

The [fare mappings](../FareLang/FareLang/Data/FareLangDbContext.cs) enforce uniqueness. The app defines the [status](../FareLang/FareLang/Services/FareMatrixStatus.cs) and [vehicle](../FareLang/FareLang/Services/FareCalculationService.cs) codes. SQL Server has no check constraint limiting either integer to those codes.

### FareMatrixVersions

One row per draft or published matrix. For a quote, pick the published version with the latest effective date on or before the requested date. The higher version number breaks a tie.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `Id` | `int` | No | PK. SQL Server assigns this internal ID with `IDENTITY(1,1)`. |
| `VersionNumber` | `int` | No | Unique version number shown in the fare guide. |
| `EffectiveDate` | `date` | No | First local calendar day on which a published version applies. |
| `Status` | `int` | No | `0` Draft, `1` Published. EF concurrency token. |
| `Source` | `nvarchar(max)` | No | Fare guide citation or reference for the version. |
| `ChangeNote` | `nvarchar(max)` | No | Explanation of the rate change. |
| `CreatedBy` | `nvarchar(max)` | Yes | Creator recorded for the draft, when available. |
| `CreatedAtUtc` | `datetime2(6)` | Yes | Creation time in UTC. |
| `UpdatedAtUtc` | `datetime2(6)` | Yes | Last change or publication time in UTC. |
| `Revision` | `uniqueidentifier` | Yes | EF concurrency token. The repository generates a new GUID on each draft save and clears it on publication. |

`IX_FareMatrixVersions_VersionNumber` makes `VersionNumber` unique. The unique `IX_FareMatrixVersions_Status` covers only rows where `Status = 0`, allowing at most one draft across all versions.

### FareRules

Each row prices one jeepney type under one matrix version.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `Id` | `int` | No | PK. SQL Server assigns the rule ID with `IDENTITY(1,1)`. |
| `FareMatrixVersionEntityId` | `int` | No | FK to `FareMatrixVersions.Id`. |
| `JeepneyType` | `int` | No | `0` Traditional, `1` Modern. |
| `BaseFare` | `decimal(18,2)` | No | Philippine pesos (PHP) for the first 4 km. |
| `RatePerKm` | `decimal(18,2)` | No | Additional PHP per kilometre beyond 4 km. |

`IX_FareRules_FareMatrixVersionEntityId_JeepneyType` is unique on `(FareMatrixVersionEntityId, JeepneyType)`. It prevents a second rule for the same type in one version.

### FarePublications

A publication audit uses the version’s ID as its own key. The effective date may differ from the publication day.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `VersionId` | `int` | No | PK and FK to `FareMatrixVersions.Id`. At most one audit per version. |
| `PublishedBy` | `nvarchar(max)` | No | Publisher identifier recorded at publication. |
| `PublishedAtUtc` | `datetime2(6)` | No | Time the administrator published the version, in UTC. |

## Raw transit

The [transit mappings](../FareLang/FareLang/Data/TransitModel.cs) preserve source identifiers and visit order. Raw coordinates alone do not establish a verified travel distance.

### Routes

A route groups trips from the approved transit dataset.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `route_id` | `nvarchar(200)` | No | PK. Source route identifier. |
| `route_long_name` | `nvarchar(max)` | No | Full route name. |
| `route_desc` | `nvarchar(max)` | Yes | Optional description from the source. |

`CK_Routes_Id` rejects trailing spaces in `route_id`.

### Trips

Each trip belongs to one route and has its own ordered visits.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `trip_id` | `nvarchar(200)` | No | PK. Source trip identifier. |
| `route_id` | `nvarchar(200)` | No | FK to `Routes.route_id`. |

`CK_Trips_Ids` rejects trailing spaces in both IDs. `IX_Trips_route_id` is a nonunique index on `route_id`.

### Stops

Several trips can share the same stop.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `stop_id` | `nvarchar(200)` | No | PK. Source stop identifier. |
| `stop_name` | `nvarchar(max)` | No | Stop name used in the trip fingerprint. |
| `stop_lat` | `float(53)` | No | Latitude in decimal degrees. |
| `stop_lon` | `float(53)` | No | Longitude in decimal degrees. |

`CK_Stops_Id` rejects trailing spaces in `stop_id`.

### StopTimes

One row represents one visit. A trip can revisit a stop at another sequence. Preserve gaps in the source sequence because the fingerprint includes the original values.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `trip_id` | `nvarchar(200)` | No | PK1 and FK to `Trips.trip_id`. |
| `stop_sequence` | `int` | No | PK2. Original ordinal within the trip. The raw table imposes no positive or consecutive numbering check. |
| `stop_id` | `nvarchar(200)` | No | FK to `Stops.stop_id`. |

`CK_StopTimes_Ids` rejects trailing spaces in both IDs. `IX_StopTimes_stop_id` is a nonunique index on `stop_id`.

## Review evidence

These tables have **no foreign keys**. Historical evidence can outlive a change to a trip. The reviewed view uses the fingerprint to select evidence for a particular stop sequence.

### TripDistanceReadings

One cumulative reading per visit and trip fingerprint. A reading can exist before anyone reviews it.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `route_id` | `nvarchar(200)` | No | PK1. Route covered by the reading. |
| `trip_id` | `nvarchar(200)` | No | PK2. Trip covered by the reading. |
| `trip_fingerprint` | `varchar(64)` | No | PK3. SHA-256 digest of the ordered visits. |
| `stop_sequence` | `int` | No | PK4. Visit position starting at 1 for these readings. |
| `stop_id` | `nvarchar(200)` | No | Stop that must match the visit at this sequence. |
| `cumulative_km` | `decimal(18,9)` | No | Kilometres travelled from the first stop, with nine fractional digits. |
| `confidence` | `nvarchar(max)` | No | `Estimated` or `Verified`. |
| `source` | `nvarchar(max)` | No | Primary distance evidence. |
| `method` | `nvarchar(max)` | No | How the measurement was obtained. |
| `independent_source` | `nvarchar(max)` | Yes | Separate evidence required for a verified reading. |
| `reviewed_by` | `nvarchar(max)` | Yes | Reviewer identifier. Null for an unreviewed reading. |
| `reviewed_at` | `datetime2(6)` | Yes | UTC start of the review window, inclusive. |
| `valid_until` | `datetime2(6)` | Yes | UTC expiry of the review, exclusive. |

| Check constraint | Rule |
|---|---|
| `CK_Distance_Ids` | Route, trip and stop IDs have no trailing spaces. |
| `CK_Distance_Fingerprint` | Exactly 64 lowercase hexadecimal characters. |
| `CK_Distance_Stop` | Stop ID is nonblank. |
| `CK_Distance_Sequence` | Sequence is at least 1. |
| `CK_Distance_Km` | Sequence 1 has zero km. All later sequences have positive km. The reviewed view checks increasing distances across rows. |
| `CK_Distance_Confidence` | Only the two exact confidence labels above, without trailing spaces. |
| `CK_Distance_Source`, `CK_Distance_Method` | Source and method are each nonblank. |
| `CK_Distance_IndependentSource` | A verified reading requires a nonblank independent source that differs from the primary source after trimming spaces. |
| `CK_Distance_Review` | Reviewer, start and expiry are either all null or all present with a nonblank reviewer and expiry after start. |

### TripServiceReviews

One service decision per route, trip and fingerprint. The service decision and distance review can expire independently.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `route_id` | `nvarchar(200)` | No | PK1. Route covered by the decision. |
| `trip_id` | `nvarchar(200)` | No | PK2. Trip covered by the decision. |
| `trip_fingerprint` | `varchar(64)` | No | PK3. SHA-256 digest of the ordered visits. |
| `operator_name` | `nvarchar(max)` | No | Operator identified in the review. |
| `vehicle_class` | `nvarchar(max)` | No | Observed vehicle category. |
| `service_active` | `bit` | No | `1` for active service, `0` for inactive service. |
| `fare_eligible` | `bit` | No | `1` permits the covered class for fares. SQL default `0`. |
| `source` | `nvarchar(max)` | No | Evidence for service and vehicle class. |
| `reviewed_by` | `nvarchar(max)` | No | Reviewer identifier. |
| `reviewed_at` | `datetime2(6)` | No | UTC start of the review window, inclusive. |
| `valid_until` | `datetime2(6)` | No | UTC expiry of the review, exclusive. |

| Check constraint | Rule |
|---|---|
| `CK_Service_Ids` | Route and trip IDs have no trailing spaces. |
| `CK_Service_Fingerprint` | Exactly 64 lowercase hexadecimal characters. |
| `CK_Service_Operator`, `CK_Service_Class` | Operator name and vehicle class are each nonblank. |
| `CK_Service_Source`, `CK_Service_Reviewer` | Source and reviewer are each nonblank. |
| `CK_Service_Validity` | Expiry follows the review time. |
| `CK_Service_Eligibility` | Eligibility can be 1 only for active service with the exact unpadded class `Air-conditioned Modern` or `Electric`. |

## Derived views

The [source inventory](REV-02-03-supabase-inventory.md#purpose-and-approved-scope) covers the approved 65-route dataset. The views expose only the two pinned pilot directions that pass their fingerprint checks. Neither view is an import destination.

### route_stops

SQL Server joins the four raw transit tables and compares each pilot trip’s SHA-256 fingerprint with the two directions pinned in the migration. The payload contains sequence, stop ID, name and coordinates in visit order. A missing stop or a different fingerprint removes the whole direction from this view.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `route_id` | `nvarchar(200)` | No | Pinned route ID. |
| `trip_id` | `nvarchar(200)` | No | Pinned trip ID. |
| `vehicle` | `nvarchar(6)` | No | Fixed label `Modern`. |
| `stop_sequence` | `int` | No | Visit position from `StopTimes`. |
| `stop_id` | `nvarchar(200)` | No | Visited stop ID. |
| `stop_name` | `nvarchar(max)` | Yes | Stop name from `Stops`. |
| `latitude` | `float(53)` | Yes | `Stops.stop_lat` in decimal degrees. |
| `longitude` | `float(53)` | Yes | `Stops.stop_lon` in decimal degrees. |
| `cumulative_km` | `decimal(18,9)` | Yes | Always `NULL` in this view. |
| `confidence` | `nvarchar(12)` | No | Always `Not verified`. |

### reviewed_route_stops

The app reads this keyless projection. It matches `route_stops` to both evidence tables by route, trip and pinned fingerprint. A distance reading must also match the stop ID and sequence. Both joins use the same UTC query time and require `reviewed_at <= as_of AND as_of < valid_until`.

| Column | SQL type | Nullable | Meaning |
|---|---|---|---|
| `route_id` | `nvarchar(200)` | No | Pinned route ID. |
| `trip_id` | `nvarchar(200)` | No | Pinned trip ID. |
| `vehicle` | `nvarchar(6)` | No | Fixed label `Modern`. |
| `stop_sequence` | `int` | No | Visit position from `StopTimes`. |
| `stop_id` | `nvarchar(200)` | No | Visited stop ID. |
| `stop_name` | `nvarchar(max)` | Yes | Stop name from `Stops`. |
| `latitude` | `float(53)` | Yes | `Stops.stop_lat` in decimal degrees. |
| `longitude` | `float(53)` | Yes | `Stops.stop_lon` in decimal degrees. |
| `cumulative_km` | `decimal(18,9)` | Yes | Cumulative km when the whole direction has valid, strictly increasing readings from the zero origin. Otherwise `NULL` for every visit. |
| `confidence` | `nvarchar(max)` | Yes | The matching reading’s `Estimated` or `Verified` label for a complete direction. Otherwise `Not verified`. |
| `fare_eligible` | `bit` | Yes | Current service decision. Missing or expired service evidence yields `0`, independently of distance. |

**Example.** If one reading expires, every stop in that direction loses its distance. A valid service review can still return `fare_eligible = 1`. Conversely, a complete series of estimated distances can appear while `fare_eligible = 0`.

SQL Server marks some view expressions nullable, including the reviewed confidence and eligibility fields. The view supplies fallback values for both. The nullability flags above reproduce `sys.columns`, including the stop fields from the outer join.

## Verify in SSMS

1. Select a local test database prepared with the [SQL Server migration guide](REV-02.02.md#reproduce-the-migration-check). Confirm the database name in the query toolbar.
2. Run [verify-sql-server-schema.sql](verify-sql-server-schema.sql) without editing data. Check the first result for `20261217190243_InitialSqlServer`. Use the second result to confirm the target. The row counts vary between an empty schema, a seeded demo and an import.
3. Compare results 3–7 against the table below. Exclude `__EFMigrationsHistory`, its two columns and its primary key. Compare composite keys in `key_ordinal` order. SQL Server reports `nvarchar(200)` as 400 bytes and `nvarchar(max)` as −1.

| Result | Expected application metadata |
|---|---|
| 3 · Objects | 9 tables and 2 views under `farelang`. |
| 4 · Columns | 54 stored columns, 10 in `route_stops` and 11 in `reviewed_route_stops`. Compare type, length, precision, scale, nullability, collation, both identities and the single default. |
| 5 · Index keys | 14 distinct indexes across the tables. Count each composite index once. Expect 9 PKs, 3 additional unique indexes including the draft filter, and 2 nonunique indexes. |
| 6 · Foreign keys | The 5 links in the [diagram](#entity-relationship-diagram), with one delete cascade and four `NO ACTION` deletes. All use `NO ACTION` on update. |
| 7 · Checks | 22 constraints covering raw transit (4), distance (10) and service (8). All checks and foreign keys should have `is_disabled = 0` and `is_not_trusted = 0`. |

To check identity seeds and index storage, run these read-only queries in the same database. Expect `Id` on `FareMatrixVersions` and `FareRules` to start at 1 and increment by 1. The nine primary keys are clustered. The five secondary indexes are nonclustered.

```sql
SELECT OBJECT_NAME(object_id) AS TableName, name, seed_value, increment_value
FROM sys.identity_columns
WHERE OBJECT_SCHEMA_NAME(object_id) = N'farelang'
ORDER BY TableName, name;

SELECT OBJECT_NAME(object_id) AS TableName, name, type_desc, is_unique, filter_definition
FROM sys.indexes
WHERE OBJECT_SCHEMA_NAME(object_id) = N'farelang'
  AND OBJECT_NAME(object_id) <> N'__EFMigrationsHistory'
ORDER BY TableName, name;
```

### SSMS verification results

On 18 December 2026, we ran the [schema script](verify-sql-server-schema.sql) and both catalog queries above in the **SSMS 22 query editor** on a local SQL Server Express demo database. All seven script results and both catalog checks matched the ERD and dictionary for [#118](https://github.com/Lanceace5432/FareLang/issues/118).

| Result | Observed in SSMS |
|---|---|
| 1–2 · Migration and target | One migration, `20261217190243_InitialSqlServer`. The selected database had one fare version, two fare rules and no publications, transit rows or review evidence. Both views were empty. |
| 3–4 · Objects and columns | Nine application tables and two views. All 75 column definitions matched, including nullability, precision, scale, collations and the single default. |
| 5 · Index keys | Nine primary keys in the documented column order and five secondary indexes. The unique status index filtered on `Status = 0`. |
| 6–7 · Relationships and checks | Five foreign keys and 22 checks, all enabled and trusted. Only the link from versions to rules cascaded on delete. All updates used `NO ACTION`. |
| Identity and index queries | Both `Id` columns used seed 1 and increment 1. The nine primary keys were clustered and the five secondary indexes were nonclustered. |

The application totals exclude EF history. The earlier `sqlcmd` and SQL Server Management Objects checks also returned seven result sets.

[#103](https://github.com/Lanceace5432/FareLang/issues/103) covers the post-import data comparison. Recheck these definitions if [#99](https://github.com/Lanceace5432/FareLang/issues/99) or [#120](https://github.com/Lanceace5432/FareLang/issues/120) changes the transit schema.

### App and SSMS connection

For [#96](https://github.com/Lanceace5432/FareLang/issues/96), we followed the [connection check](../README.md#check-the-sql-server-connection) on the same database. The server and database names from [verify-sql-server.sql](verify-sql-server.sql) in SSMS both matched the app’s `--check-database` output. The first connection timed out. A local shared-memory connection succeeded, then the original README settings also passed on retry.

With only the legacy connection configured, the app exited with code 1 and named the required `ConnectionStrings:FareLangSqlServer` setting without printing the legacy value. All 12 [SQL Server setup tests](../FareLang/FareLang.Tests/SqlServerSetupTests.cs) passed on `414341f`, including the scoped context and missing or invalid configuration cases. To repeat the tests after building, run this from the repository root.

```powershell
dotnet test FareLang/FareLang.Tests --no-build --filter "FullyQualifiedName~SqlServerSetupTests"
```
