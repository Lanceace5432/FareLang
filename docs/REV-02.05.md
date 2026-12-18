# Async draft creation and public fare reads

[REV-02.05 · #100](https://github.com/Lanceace5432/FareLang/issues/100) · [Schema #97](https://github.com/Lanceace5432/FareLang/issues/97) · [Repository contracts #126](https://github.com/Lanceace5432/FareLang/issues/126)

## Request and data flow

1. The protected [admin Save action](../FareLang/FareLang/Controllers/AdminFareMatrixController.cs) accepts the draft form. The [draft model](../FareLang/FareLang/Models/FareMatrixDraftModel.cs) checks all four amounts against SQL Server's positive `decimal(18,2)` range before either preview or save.
2. [FareMatrixService.SaveAsync](../FareLang/FareLang/Services/FareMatrixService.cs) reads the current draft and latest published date, checks the revision and validates both vehicle rules. [FareMatrixRepository.SaveDraftAsync](../FareLang/FareLang/Services/FareMatrixRepository.cs) assigns a version number and a new revision, then persists the version and both rules together in one `SaveChangesAsync`.
3. Two requests can both observe an empty draft slot. The filtered unique index on draft status and the unique version number protect the write. The losing request returns HTTP 409 so the administrator can reload. No partial rules should survive.
4. Public reads use `GetVersionInEffectAsync`. It filters by published status and effective date, then sorts by the latest date and highest version number. The [route reader](../FareLang/FareLang/Services/RouteData.cs) reads the reviewed view. The raw transit tables can contain trips outside the public pilot.

## Reproduce on local SQL Server Express

Use the .NET 10 SDK and a **new disposable** database on `.\SQLEXPRESS` with Windows Authentication. The check leaves synthetic fare rows for inspection. Keep it separate from the empty transfer target, the demo database and any real data. Repeat with a different unused name each time.

1. Create an empty database in SSMS, for example `FareLang100_Test_Local01`. Build this branch from the repository root. Confirm the connection points to your new database before applying the [#97 migration](https://github.com/Lanceace5432/FareLang/pull/145). Check for any overriding settings in `FARELANG_SECRETS_DIR`. Keep sample seeding off.

```powershell
dotnet build FareLang/FareLang.slnx
$env:ConnectionStrings__FareLangSqlServer = 'Server=.\SQLEXPRESS;Database=FareLang100_Test_Local01;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --check-database
```

After confirming the database name, run the schema command.

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --schema-only
```

2. Run the test suite and the SQL Server check with the same database name.

```powershell
dotnet test FareLang/FareLang.slnx --no-build
dotnet run --file scripts/TestSqlServerDrafts.cs -- FareLang100_Test_Local01
```

3. Open [verify-async-fares.sql](verify-async-fares.sql) in SSMS. Select that same database and execute the read-only query. Check the version **number** column independently of the generated identity. The test deliberately inserts the future version first.

| Version | Effective date | Stored status | Rules | Expected public read on that date |
|---|---|---|---:|---|
| 1 | 2030-01-01 | Published | 2 | Version 1 |
| 2 | 2030-02-01 | Published | 2 | Version 2 |
| 3 | 2030-03-01 | Draft with a revision | 2 | Version 2 |

The draft must have a nonempty revision and match one complete proposal. Either request may win.

| Proposal | Traditional base | Traditional per km | Modern base | Modern per km |
|---|---:|---:|---:|---:|
| A | 16.25 | 2.15 | 21.50 | 2.65 |
| B | 18.75 | 2.05 | 23.25 | 2.55 |

The test creates no publication audit entry and rolls back the unapproved trip. The query exposes only the presence of a usable revision, keeping the token and administrator details out of shared evidence.

## Test boundaries

The [SQL Server check](../scripts/TestSqlServerDrafts.cs) uses the application's service registrations and invokes the Save action directly in two independent request scopes. An EF interceptor holds the two writes until both drafts are ready. The check expects one redirect result and one conflict result. A third scope reopens the draft and checks both rules and rider visibility. It also checks empty and future-only reads and excludes an unapproved raw trip. It opens no web listener. Full HTTP sign-in, antiforgery and form binding are covered separately by the MVC tests.

The [isolated NUnit tests](../FareLang/FareLang.Tests/FareDraftCreationTests.cs) cover the largest storable value and the next cent above it, including every input field. They also verify that a null or empty revision cannot authorize overwriting an existing draft. The SQL integration fixture is separate from the default test suite. Repeat these checks on the integrated revision before closing #100. Coordinate stale updates and draft-only deletion with #101, publication and restore with #102, and further NUnit coverage with #112.
