# SQL Server migration and transfer guide

[REV-02.02 · #97](https://github.com/Lanceace5432/FareLang/issues/97) · [Source inventory #98](https://github.com/Lanceace5432/FareLang/issues/98) · [Transfer #99](https://github.com/Lanceace5432/FareLang/issues/99)

Use `ApplicationDbContext` and the `farelang` schema. The [initial migration](../FareLang/FareLang/Migrations/SqlServer/20261217190243_InitialSqlServer.cs) creates **nine application tables and two read-only views**. EF maintains a separate `farelang.__EFMigrationsHistory`. The local administrator uses configuration, so exclude accounts, requests, credentials and the source EF history from the transfer.

## Reproduce the migration check

Use the .NET 10 SDK, SQL Server 2019 or later and a database compatibility level of at least 130. The pilot fingerprint uses UTF-8 and the optional local check uses `OPENJSON`. In SSMS, create two **new empty databases** on your local instance. Keep existing data and previous prototype databases separate. A database with an earlier prototype migration needs a fresh target for this initial migration.

From the repository root, [build the solution](../README.md#build-from-a-clean-checkout). For each database below, set the target, run the connection check and compare the names with SSMS before running setup. Use Windows Authentication. Trust the local certificate only for development. Check for overriding settings in `FARELANG_SECRETS_DIR`.

```powershell
$env:ConnectionStrings__FareLangSqlServer = 'Server=.\SQLEXPRESS;Database=FareLang97_Import;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --check-database
```

For `FareLang97_Import`, run the following command twice. In SSMS, run [verify-sql-server-schema.sql](verify-sql-server-schema.sql) on the same database after each pass and compare all seven results.

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --schema-only
```

For `FareLang97_Demo`, change the connection and repeat the check.

```powershell
$env:ConnectionStrings__FareLangSqlServer = 'Server=.\SQLEXPRESS;Database=FareLang97_Demo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --check-database
```

Confirm that the database is `FareLang97_Demo` in both PowerShell and SSMS. Run the sample setup twice, comparing the same SSMS query after each pass.

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --migrate
```

| Target after each pass | History rows | Versions | Rules | Publications | Transit and evidence rows |
|---|---:|---:|---:|---:|---:|
| Import, before transfer | 1 | 0 | 0 | 0 | 0 |
| Demo, before editing | 1 | 1 | 2 | 0 | 0 |

Both commands exit without running a web server. The history entry is `20261217190243_InitialSqlServer`. Schema-only preserves existing data. Sample seeding runs only when no version exists. Use a fresh empty target for transfer. Select `--context ApplicationDbContext` for EF commands. Keep the PostgreSQL migrations and reference SQL separate. If using a generated SQL script with `sqlcmd`, specify `-I` for quoted identifiers and `-b` to stop on errors.

## Destination contract for #99

All destination objects use schema `farelang`. Load the three fare tables, four raw transit tables and two evidence tables in one transaction. Use explicit column mappings, preserve identity values and nulls, enforce constraints, and compare both keys and values before committing. Reject a populated import target. Rehearse with rollback and check identity counters independently, since rolling back rows can leave identity gaps.

| Source | Destination | Primary key in order | Other columns |
|---|---|---|---|
| farelang.FareMatrixVersions | FareMatrixVersions | Id | VersionNumber, EffectiveDate, Status, Source, ChangeNote, CreatedBy, CreatedAtUtc, UpdatedAtUtc, Revision |
| farelang.FareRules | FareRules | Id | FareMatrixVersionEntityId, JeepneyType, BaseFare, RatePerKm |
| farelang.FarePublications | FarePublications | VersionId | PublishedBy, PublishedAtUtc |
| public.routes | Routes | route_id | route_long_name, route_desc |
| public.trips | Trips | trip_id | route_id |
| public.stops | Stops | stop_id | stop_name, stop_lat, stop_lon |
| public.stop_times | StopTimes | trip_id, stop_sequence | stop_id |
| farelang.trip_distance_readings | TripDistanceReadings | route_id, trip_id, trip_fingerprint, stop_sequence | stop_id, cumulative_km, confidence, source, method, independent_source, reviewed_by, reviewed_at, valid_until |
| farelang.trip_service_reviews | TripServiceReviews | route_id, trip_id, trip_fingerprint | operator_name, vehicle_class, service_active, fare_eligible, source, reviewed_by, reviewed_at, valid_until |

### Integrity and precision

- Versions and rules have integer identities starting at 1, incrementing by 1. Keep the original IDs separate from version numbers. Verify the next IDs after transfer. Preserve nullable draft revision GUIDs, audit fields and gaps in publication history. Only create a publication when a source row exists.
- Unique indexes cover version number, one open draft (filtered on `Status = 0`) and one rule per version and jeepney type. Status and revision detect competing edits. Version deletion cascades to rules. A publication referencing that version blocks deletion. Trips require a route and visits require both a trip and a stop. Repeated stop IDs at distinct sequences are valid.
- Store amounts as `decimal(18,2)`, cumulative km as `decimal(18,9)`, coordinates as `float(53)`, effective dates as `date` and UTC instants as `datetime2(6)`. Normalize instants to UTC before removing the offset. Keep the effective calendar date unchanged. Source profiling found no loss for the observed values. Check each later export for overflow or rounding before conversion.
- Transit identifiers use case-sensitive binary comparisons and `nvarchar(200)`. Check the maximum UTF-16 length and reject trailing spaces before importing. Never shorten or trim IDs to make them fit. The public snapshot separately limits each displayed ID and name to 128 characters. Check that limit for any pilot expansion.
- Each fingerprint is 64 lowercase hexadecimal characters. Evidence keeps its original trip revision independently of current trips. An initial distance is zero and later readings must be positive. A verified reading needs a distinct independent source. Keep candidate review fields together, either all null or all present with a valid time range. Service eligibility defaults to false and requires an active Air-conditioned Modern or Electric service.
- Expect 75 application columns across tables and views, nine primary keys, five foreign keys and twelve unique indexes including primary keys. SQL Server adds two nonunique foreign-key indexes. The source's 17 checks translate to 22 SQL checks because `datetime2` already excludes infinite timestamps and six extra checks guard against space-padded IDs. Check that constraints are enabled and trusted. See the [EF model](../FareLang/FareLang/Data/TransitModel.cs) for exact expressions.

## How the views work

**Remove the bulk copy into `reviewed_route_stops` from the transfer prototype.** Keep both views as comparison outputs. A snapshot would lose the readings behind a null result and could preserve an expired approval.

1. `route_stops` compares each ordered trip with the two approved SHA-256 fingerprints in [the pilot definition](route-stops.sql). A missing, extra or changed visit excludes that direction. Additional raw trips stay outside the public pilot.
2. `reviewed_route_stops` checks the fingerprint, stop ID, position and review window at query time. A distance requires a complete, strictly increasing direction with current reviews. If one reading fails, the whole direction has null distance. A service review independently controls eligibility. A review is valid from its start up to, but excluding, its expiry.
3. The [route reader](../FareLang/FareLang/Services/RouteData.cs) queries a keyless EF projection. Keep evidence and confidence internally even when the UI hides category labels. Missing distances remain null.

For the approved two-direction fixture, expect 14 and 12 ordered visits, or 157 forward pairs. The #98 inventory reported 26 stored readings and 26 null output distances at inspection time. Compare live review windows at the same UTC instant during [#103](https://github.com/Lanceace5432/FareLang/issues/103). Confirm retained records, historical fingerprints and scope with #98 and [#120](https://github.com/Lanceace5432/FareLang/issues/120) before a real transfer.

## Test the two views

Use a separate disposable database named `FareLang97_Views` on `.\SQLEXPRESS`. Apply the schema-only steps above with that name. Run this from the repository root.

```powershell
dotnet run --file scripts/TestSqlServerViews.cs -- FareLang97_Views
```

The [integration check](../scripts/TestSqlServerViews.cs) requires empty transit and review tables. It reads the embedded pilot stops, constructs synthetic readings and checks both directions, nine-place precision, expiry, eligibility, backward readings, EF materialization and a changed stop. It rolls back the transaction. Run the SSMS query again to confirm zero rows. No synthetic measurement is a source for a passenger fare.
