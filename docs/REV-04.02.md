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

Run Express and LocalDB **one at a time** on memory-constrained machines. Concurrent runs can wait for SQL Server query memory (`RESOURCE_SEMAPHORE`). Let the first run finish before starting the second.

### Troubleshoot a snapshot timeout

The script still returns seven ordered results when run in SSMS. Each `-- Snapshot:` header starts a separate command in the test fixture. The fixture uses one connection and adds two queries for the saved versions and rules. If SQL Server returns error `-2`, the test reports the setup option, pass, result number, query name, command timeout and elapsed time.

For example, if result 5 (`IndexKeys`) times out, run the section between the `IndexKeys` and `ForeignKeys` headers in SSMS on a disposable migrated database. This query stages only FareLang index keys in a table variable ordered by table, index and key position. Expect 22 key columns across 15 indexes, including the EF history key. The application alone has 14 indexes.

## Visual Studio 2026 Test Explorer

On 18 December 2026, Test Explorer discovered **287 tests** in the [original PR revision](https://github.com/Lanceace5432/FareLang/commit/b3b4f3dd7d24aa42c2bc4e6d949ae4aaf518474e). These screenshots predate the stricter draft filter checks. The two runs below cover all 287. Each finished with zero failures and zero skips.

1. Open `FareLang/FareLang.slnx`, choose **Test → Test Explorer**, clear the search and select **Run All**. The default run passed 283 tests. The four cases marked **Not Run** are explicit SQL Server tests. They default to `.\SQLEXPRESS`. To use LocalDB, [set the instance override](#local-sql-server-checks) before launching Visual Studio from the same shell so Test Explorer inherits it.
2. Search for `SqlServerMigrationIntegrationTests`, select that group and choose **Run Selected Tests**. All four cases passed in the separate run.

| Run All | SQL Server selection |
| --- | --- |
| [![283 passed and 4 not run in the default run](screenshots/REV-04.02/run-all.png)](screenshots/REV-04.02/run-all.png) | [![All 4 SQL Server tests passed](screenshots/REV-04.02/sql-server.png)](screenshots/REV-04.02/sql-server.png) |

The Visual Studio VSTest reports independently confirmed that the four case names left out of Run All matched the four that passed in the SQL Server run.

## Snapshot follow-up on 18 December 2026

Tested on top of `067b068`. The build had zero warnings and errors. All 283 default .NET tests passed, including the five mapping cases. All 41 JavaScript tests passed. The four explicit cases passed on Express and then on LocalDB. An earlier standalone comparison timed out during schema setup, before the snapshot query ran. The retry completed.

Compared the [original verification script](https://github.com/Lanceace5432/FareLang/blob/067b0683eaabce49de437a2493e8857ad4ae0eb0/docs/verify-sql-server-schema.sql) with the updated script on a disposable LocalDB database. The complete `sqlcmd` output matched byte for byte after `--schema-only` and again after `--migrate`.

On LocalDB 17.0.4025.3, the actual execution plan for the original index query showed one sort and five hash joins. It requested 7,904 KB, waited 26,366 ms for a grant and received 5,632 KB. Both statements in the new `IndexKeys` section showed a 0 KB grant with no sort or hash join. These observations apply to this run. To compare plans locally, enable **Include Actual Execution Plan** in SSMS and inspect **MemoryGrantInfo** for each index statement.

A disposable test copy delayed `IndexKeys` by 35 seconds. The expected failure identified `--schema-only`, pass 1, result 5 (`IndexKeys`), SQL error `-2`, the 30-second command timeout and 35,170 ms elapsed. Neither instance retained any `FareLang109_Test_*` databases after the runs.

## Results on 18 December 2026

The [original PR](https://github.com/Lanceace5432/FareLang/pull/155) was tested locally against `revision` at `ad43eea`. The build produced zero warnings and zero errors. The default CLI suite passed 283 cases including the five mapping cases. The JavaScript suite passed all 41 cases.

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
