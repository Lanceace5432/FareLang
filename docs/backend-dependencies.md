# Backend dependency audit for REV-01.06

The [web project](../FareLang/FareLang/FareLang.csproj) uses SQL Server. The [SQL Server setup](REV-02.02.md) covers the schema, sample data and empty transfer target.

| Area | Local application | Retired or isolated dependencies |
| --- | --- | --- |
| Database | [SqlServerSetup](../FareLang/FareLang/Data/SqlServerSetup.cs) registers `ApplicationDbContext` with `UseSqlServer`. Repositories share that scoped instance through `FareLangDbContext`. | The PostgreSQL provider, `UseNpgsql`, and the `FareLangDb` connection belong to source tools. The web repository checks SQL Server errors 2601 and 2627 against the specific draft or publication constraint. |
| Configuration | Set `ConnectionStrings:FareLangSqlServer` in User Secrets or the environment. Check `FARELANG_SECRETS_DIR` for file overrides. The frontend profile uses demo data. | The SQL Server backend rejects a missing connection even when the old `FareLangDb` key exists. |
| Accounts | [AdminCredentials](../FareLang/FareLang/Services/AdminCredentials.cs) authenticates one configured administrator using `Admin:Email` and `Admin:PasswordHash`. | The SQL Server model excludes `AdminAccounts` and `ReportTickets`. [AdminAccessTests](../FareLang/FareLang.Tests/AdminAccessTests.cs) exercises removed request, approval and secondary sign-in routes. The success image still serves the fare update page. |
| Packages | EF Core Design stays private for `dotnet ef`. The explicit `System.Security.Cryptography.Pkcs` version overrides the SQL client's transitive version. | SQLite belongs to [FareLang.Tests](../FareLang/FareLang.Tests/FareLang.Tests.csproj). The web project has dropped EF Core Tools and Npgsql. |

## Transfer and rollback

- [PreviewPilot.cs](../scripts/PreviewPilot.cs) declares its own Npgsql EF Core package for read-only PostgreSQL fingerprint queries. Run [the pilot report](pilot-review.md) only with the source configuration. The historical pilot SQL in `docs` also targets PostgreSQL.
- The [#99 transfer tool](https://github.com/Lanceace5432/FareLang/issues/99) uses Npgsql to read `FARELANG_SOURCE` and SqlClient to write `FARELANG_TARGET`. Build it separately with `dotnet build tools/FareLang.Transfer` in its checkout. Keep both settings local to the transfer process.
- Keep the source backup with the [matching PostgreSQL checkout](https://github.com/Lanceace5432/FareLang/tree/adccd259aea07e787cda3ee42f42123aa8d78888) for rollback. The [archived migrations and snapshot](../archive/postgresql/Migrations) preserve that history outside the web build. Use [SQL Server migrations](../FareLang/FareLang/Migrations/SqlServer) for the local application.

## Verify from a clean checkout

Run these commands from the repository root. Check that the web package list includes the SQL Server provider and excludes Npgsql. The pilot build only compiles the report.

```powershell
dotnet restore FareLang/FareLang.slnx --force
dotnet build FareLang/FareLang.slnx --no-restore
dotnet test FareLang/FareLang.slnx --no-build
dotnet list FareLang/FareLang/FareLang.csproj package --include-transitive
dotnet build scripts/PreviewPilot.cs
```

Follow the [sample database setup](../README.md#prepare-a-sample-database) on a fresh local database and [start the backend](../README.md#start-the-backend). At [Fare Quote](https://localhost:7044/FareQuote), submit Modern, Student and 7 km. The seeded rates give ₱24.25 regular and ₱19.25 discounted. Open [Administrator Login](https://localhost:7044/Admin/Account/Login) and check for the password field and the absence of an account request link. Both pages should return HTTP 200.
