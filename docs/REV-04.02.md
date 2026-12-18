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

The [four integration cases](../FareLang/FareLang.Tests/SqlServerMigrationIntegrationTests.cs) use NUnit `[Explicit]`. A normal Run All leaves them out. After building the solution, run them separately with Windows Authentication and permission to create and drop test databases. The default instance is `.\SQLEXPRESS`. See the [SQL Server prerequisites](REV-02.02.md#reproduce-the-migration-check).

```powershell
dotnet test FareLang/FareLang.slnx --no-build --filter "FullyQualifiedName~SqlServerMigrationIntegrationTests"
```

To use LocalDB, set `FARELANG_TEST_SQL_INSTANCE` in the current PowerShell session. For another local named instance, replace `(localdb)\MSSQLLocalDB` with a name such as `.\DEVSQL` or `localhost\DEVSQL`.

```powershell
$previousInstance = $env:FARELANG_TEST_SQL_INSTANCE
try {
    $env:FARELANG_TEST_SQL_INSTANCE = '(localdb)\MSSQLLocalDB'
    dotnet test FareLang/FareLang.slnx --no-build --filter "FullyQualifiedName~SqlServerMigrationIntegrationTests"
} finally {
    $env:FARELANG_TEST_SQL_INSTANCE = $previousInstance
}
```

The override accepts only a local instance name. Remote hosts and connection strings are rejected before database creation. Each case creates its own empty `FareLang109_Test_<guid>` database, passes that connection to the built FareLang command in an isolated child process, and drops the database during teardown. No web server, Supabase connection or imported records are needed.

The setup cases read `sys.indexes.filter_definition` from the [schema verification script](verify-sql-server-schema.sql) after each pass. The unique index on `FareMatrixVersions.Status` must filter on `[Status] = 0` (Draft). The comparison ignores whitespace and SQL Server's extra parentheses.

## Visual Studio 2026 Test Explorer

On 18 December 2026, Test Explorer discovered **287 tests** in the [original PR revision](https://github.com/Lanceace5432/FareLang/commit/b3b4f3dd7d24aa42c2bc4e6d949ae4aaf518474e). These screenshots predate the stricter draft filter checks. The two runs below cover all 287. Each finished with zero failures and zero skips.

1. Open `FareLang/FareLang.slnx`, choose **Test → Test Explorer**, clear the search and select **Run All**. The default run passed 283 tests. The four cases marked **Not Run** require local SQL Server Express and are explicit by design.
2. Search for `SqlServerMigrationIntegrationTests`, select that group and choose **Run Selected Tests**. All four cases passed in the separate run.

| Run All | SQL Server selection |
| --- | --- |
| [![283 passed and 4 not run in the default run](screenshots/REV-04.02/run-all.png)](screenshots/REV-04.02/run-all.png) | [![All 4 SQL Server tests passed](screenshots/REV-04.02/sql-server.png)](screenshots/REV-04.02/sql-server.png) |

The Visual Studio VSTest reports independently confirmed that the four case names left out of Run All matched the four that passed in the SQL Server run.

## Results on 18 December 2026

Tested locally against `revision` at `ad43eea` plus these changes. The build produced zero warnings and zero errors. The default CLI suite passed 283 cases including the five mapping cases. The JavaScript suite passed all 41 cases.

All four explicit cases passed on both SQL Server Express and LocalDB. The fixture rejected a remote host and a connection string before creating any database.

As a negative check, a disposable copy of the migration used `[Status] IN (0, 1)` without changing the EF model. Both setup cases caught the broader filter in the catalog, and publishing v2 failed on the unique status index. The foreign key case still passed. The committed migration retains the draft-only filter.

| Command on a fresh database | Pass | History rows | Versions | Rules | Publications |
| --- | --- | ---: | ---: | ---: | ---: |
| `--schema-only` | 1 and 2 | 1 | 0 | 0 | 0 |
| `--migrate` | 1 and 2 | 1 | 1 | 2 | 0 |

Both passes recorded only `20261217190243_InitialSqlServer`. The tests compare all seven ordered results of the [SSMS verification script](verify-sql-server-schema.sql) plus the version and rule IDs and values. Both runs retained nine application tables, EF history and two views. All five foreign keys and 22 checks remained enabled and trusted. Transit and review counts stayed at zero.

| Attempt | Observed behavior |
| --- | --- |
| Publish v2 alongside the seeded v1, then save two competing drafts | SQL Server accepted both published versions and the first draft. The second draft triggered error 2601 on `IX_FareMatrixVersions_Status` and the repository raised `FareDraftConflictException`. A fresh context found published versions 1 and 2, the original draft ID and revision, its 15.37 base fare and 2.09 rate, and five rules in total. |
| Insert a rule for a missing version | SQL Server returned 547 for `FK_FareRules_FareMatrixVersions_FareMatrixVersionEntityId`. EF reported `DbUpdateException`. A fresh context found zero rules. |

### Teammate edge case

Adelaine's [fare integrity review](https://github.com/Lanceace5432/FareLang/blob/ad43eeac2fed69e22eec24e618fc732ecaff0a35/docs/REV-02-03-supabase-inventory.md#L313-L327) records a published v1 with two rules and no publication audit row. The demo repeatability case reproduces that shape using the local seed. After the second pass, `HistoryAsync` still returns v1 effective 28 September 2026 with both original rates. Publisher and publication time remain null. A missing audit row must never hide the published fare or create fictional history.
