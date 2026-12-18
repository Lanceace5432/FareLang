# REV-04.02 · EF Core mappings and repeatable SQL Server setup

[Issue #109](https://github.com/Lanceace5432/FareLang/issues/109) covers the [SQL Server migration](REV-02.02.md) in the [team QA plan](https://github.com/Lanceace5432/FareLang/issues/91).

## Reproduce the tests

Run these commands from the repository root.

```powershell
dotnet build FareLang/FareLang.slnx
dotnet test FareLang/FareLang.slnx --no-build
dotnet test FareLang/FareLang.slnx --no-build --filter "FullyQualifiedName~SqlServerMappingNUnitTests"
```

The [five mapping cases](../FareLang/FareLang.Tests/SqlServerMappingNUnitTests.cs) use EF Core metadata without opening a connection. They check nine primary keys including composite key order, five foreign keys and their delete actions, both `decimal(18,2)` fare columns and three unique indexes. The status index must apply only to drafts.

### Local SQL Server checks

The [four integration cases](../FareLang/FareLang.Tests/SqlServerMigrationIntegrationTests.cs) use NUnit `[Explicit]`. A normal Run All leaves them out. To run them, use Windows Authentication on local `.\SQLEXPRESS` with permission to create and remove test databases. See the [SQL Server prerequisites](REV-02.02.md#reproduce-the-migration-check).

```powershell
dotnet test FareLang/FareLang.slnx --no-build --filter "FullyQualifiedName~SqlServerMigrationIntegrationTests"
```

Each case creates its own empty `FareLang109_Test_<guid>` database. It runs the built FareLang database command in a child process with isolated settings, then removes that database during teardown. No web server, Supabase connection or imported records are needed.

## Visual Studio 2026 Test Explorer

On 18 December 2026, Test Explorer discovered **287 tests**. The two runs below cover all 287. Each finished with zero failures and zero skips.

1. Open `FareLang/FareLang.slnx`, choose **Test → Test Explorer**, clear the search and select **Run All**. The default run passed 283 tests. The four cases marked **Not Run** require local SQL Server Express and are explicit by design.
2. Search for `SqlServerMigrationIntegrationTests`, select that group and choose **Run Selected Tests**. All four cases passed in the separate run.

| Run All | SQL Server selection |
| --- | --- |
| [![283 passed and 4 not run in the default run](screenshots/REV-04.02/run-all.png)](screenshots/REV-04.02/run-all.png) | [![All 4 SQL Server tests passed](screenshots/REV-04.02/sql-server.png)](screenshots/REV-04.02/sql-server.png) |

The Visual Studio VSTest reports independently confirmed that the four case names left out of Run All matched the four that passed in the SQL Server run.

## Results on 18 December 2026

Tested locally against `revision` at `ad43eea` plus these changes. The build produced zero warnings and zero errors. The default CLI suite passed 283 cases including the five mapping cases. The separate SQL Server run passed four more. The JavaScript suite passed all 41 cases.

| Command on a fresh database | Pass | History rows | Versions | Rules | Publications |
| --- | --- | ---: | ---: | ---: | ---: |
| `--schema-only` | 1 and 2 | 1 | 0 | 0 | 0 |
| `--migrate` | 1 and 2 | 1 | 1 | 2 | 0 |

Both passes recorded only `20261217190243_InitialSqlServer`. The tests compare all seven ordered results of the [SSMS verification script](verify-sql-server-schema.sql) plus the version and rule IDs and values. Both runs retained nine application tables, EF history and two views. All five foreign keys and 22 checks remained enabled and trusted. Transit and review counts stayed at zero.

| Attempt | Observed behavior |
| --- | --- |
| Save a second draft with a different version number | SQL Server returned 2601 for `IX_FareMatrixVersions_Status`. The repository raised `FareDraftConflictException`. A fresh context read the original draft ID and revision, its 15.37 base fare and 2.09 rate, and three rules in total including the two published rules. |
| Insert a rule for a missing version | SQL Server returned 547 for `FK_FareRules_FareMatrixVersions_FareMatrixVersionEntityId`. EF reported `DbUpdateException`. A fresh context found zero rules. |

### Teammate edge case

Adelaine's [fare integrity review](https://github.com/Lanceace5432/FareLang/blob/ad43eeac2fed69e22eec24e618fc732ecaff0a35/docs/REV-02-03-supabase-inventory.md#L313-L327) records a published v1 with two rules and no publication audit row. The demo repeatability case reproduces that shape using the local seed. After the second pass, `HistoryAsync` still returns v1 effective 28 September 2026 with both original rates. Publisher and publication time remain null. A missing audit row must never hide the published fare or create fictional history.
