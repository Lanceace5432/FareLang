# REV-02.07 · Publish and restore fare versions

[Issue #102](https://github.com/Lanceace5432/FareLang/issues/102) uses the draft revision shared with [#100](https://github.com/Lanceace5432/FareLang/issues/100) and [#101](https://github.com/Lanceace5432/FareLang/issues/101). After a save, read the editor again and confirm that exact revision. A missing draft, stale revision or repeated publication requires a reload. An unconfirmed request fails validation.

A tracked entity can contain edits that have never been saved. The repository rejects pending changes on its scoped context before promoting the draft. A single EF Core save checks the original status and revision, clears the draft revision and inserts the publisher and UTC timestamp. A failed audit insert must leave the saved draft available for retry in a new scope.

History includes scheduled and earlier publications, including versions that predate audit records. Restore reads the selected published version without tracking it, then copies the source and both rules into a new draft with a later effective date and a reason. It preserves the original publication and leaves rider prices unchanged.

## Repeat the checks

From the repository root with .NET 10, run the [SQLite tests](../FareLang/FareLang.Tests/PublicationRevisionTests.cs) and the [SQL Server tests](../FareLang/FareLang.Tests/PublicationSqlServerTests.cs) separately. The second command requires Windows and SQL Server LocalDB with the default `MSSQLLocalDB` instance. The tests use Windows authentication and create and drop only their own randomly named `FareLang102_Test_<guid>` databases. They use synthetic rates and do not need the #99 extract.

```powershell
dotnet test FareLang/FareLang.Tests --filter "FullyQualifiedName~PublicationRevisionTests"
dotnet test FareLang/FareLang.Tests --no-build --filter "FullyQualifiedName~PublicationSqlServerTests"
```

The SQL Server fixture runs the application through ASP.NET Core TestServer. Each restart disposes the host and creates a new one against the same migrated database. The service clock and quote dates are fixed. The database engine stays running.

| Check | Expected result |
| --- | --- |
| Confirm after an unsaved source or rule edit | Conflict. A fresh context sees the original revision and rates with no audit. |
| Another editor saves between read and publish | The stale write fails. The winning revision and rate survive. |
| SQL Server rejects a publisher through a fixture-only check constraint | Error 547. Both draft rules and the saved revision survive. No v2 publication or audit exists. |
| Confirm the saved revision one second before 1 January 2030 in Manila | Stale and unconfirmed requests fail. The valid request schedules v2. Retrying after restart leaves one audit. |
| Restore v1 after midnight and edit the new draft | v3 remains editable. A second restart shows the changed draft, v2 with one audit and v1 with its original rates and no invented audit. |
| Read a regular 4 km Modern quote before, on and after the effective date | PHP 17 on 31 December, PHP 20 on 1 January and PHP 20 on 2 January, even though the draft proposes PHP 18. |
