# Backend dependency audit for REV-01.06

The [PostgreSQL baseline](https://github.com/Lanceace5432/FareLang/tree/adccd259aea07e787cda3ee42f42123aa8d78888) still uses the old provider and account workflow. The SQL Server column describes the local integration checked for [#96](https://github.com/Lanceace5432/FareLang/issues/96). Apply the provider, schema and account changes together before retiring the old runtime.

| Area | PostgreSQL baseline | SQL Server integration |
| --- | --- | --- |
| Web database | Npgsql.EntityFrameworkCore.PostgreSQL, UseNpgsql, FareLangDbContext, ConnectionStrings:FareLangDb | Microsoft.EntityFrameworkCore.SqlServer, UseSqlServer, scoped ApplicationDbContext, ConnectionStrings:FareLangSqlServer |
| Configuration | FARELANG_SECRETS_DIR loads mounted keys | Development settings, environment variables and User Secrets. The frontend profile uses demo data. |
| Accounts | AdminAccounts, AdminRequestModel, Request view, request images, Request, RequestSubmitted and RequestFailed under /Account and /Admin/Account, plus /Admin/Account/Requests/{id} | Admin:Email and Admin:PasswordHash authenticate one administrator. The login page and dashboard omit request and approval controls. Set-FareLangOwner.ps1 replaces local credentials and is unnecessary for verification. |
| Dependencies | EF Core Tools supplies Visual Studio Package Manager Console commands | EF Core Design stays private for dotnet ef. The SQL client uses System.Security.Cryptography.Pkcs transitively, so retain the explicit version pin. SQLite belongs to the test project. |

## Transfer and rollback

- The standalone tools/FareLang.Transfer project for [#99](https://github.com/Lanceace5432/FareLang/issues/99) uses Npgsql to read FARELANG_SOURCE and SqlClient to write FARELANG_TARGET. Keep both values private to the transfer process. Build the tool separately. Its default rehearsal rolls back writes.
- scripts/PreviewPilot.cs uses the old context, FareLangDb and PostgreSQL-specific fingerprint queries. Run that report and its HTML template from a separate checkout of the baseline above. The pilot SQL in docs belongs to the source database. Test-Deployment.ps1 scans for exposed connection strings.
- Preserve the source backup and the [original EF migrations](https://github.com/Lanceace5432/FareLang/tree/adccd259aea07e787cda3ee42f42123aa8d78888/FareLang/FareLang/Migrations) with the matching application revision for rollback. Use a separate empty SQL Server database for sample checks.

## Reproduce from the repository root

```powershell
dotnet restore FareLang/FareLang.Tests --force
dotnet build FareLang/FareLang.Tests --no-restore
dotnet test FareLang/FareLang.Tests --no-build
```

With the SQL Server integration present, use a fresh local sample database and the HTTPS profile.

```powershell
dotnet build tools/FareLang.Transfer
$env:ConnectionStrings__FareLangSqlServer = "Server=.\SQLEXPRESS;Database=FareLangCheck_$([guid]::NewGuid().ToString('N'));Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --migrate
dotnet run --project FareLang/FareLang --no-build --launch-profile https
```

At https://localhost:7044/FareQuote submit Modern, Student and 7 km. Expect PHP 19.25. Open https://localhost:7044/Admin/Account/Login and check for a password field and no account request link. Both pages should return HTTP 200.
