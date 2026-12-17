# FareLang

FareLang is an ASP.NET Core MVC app for estimating Metro Manila jeepney fares. Choose two stops or enter a distance, select a Traditional or Modern jeepney, and compare regular and discounted fares.

FareLang runs on **localhost**. Try the sample trips without a database, or connect a local database to edit fares and test sign-in. The team uses GitHub for source control and code review.

| Goal | Where to start | Local URL |
|---|---|---|
| Try the calculator without a database | [Run the frontend](#run-the-frontend) | [Calculator](http://localhost:5020/Calculator) |
| Work with stored fares and drafts | [Set up the backend](#set-up-the-backend) | [Manual quote](https://localhost:7044/FareQuote) |
| Test the map against a database | [Check route data](#check-route-data) | [Route data](https://localhost:7044/api/routes) |
| Manage fares | [Administrator sign-in](#administrator-sign-in) | [Admin](https://localhost:7044/Admin) |

## Build from a clean checkout

Use Git, the **.NET 10 SDK** and PowerShell 7. Run the examples from the repository root. If you already have the project, skip the first two commands. The first restore needs access to NuGet.

```powershell
git clone --branch revision https://github.com/Lanceace5432/FareLang.git
cd FareLang
dotnet restore FareLang/FareLang.slnx
dotnet build FareLang/FareLang.slnx --no-restore
```

The startup commands use `--no-build`. Rebuild after editing the code or switching branches.

## Run the frontend

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile frontend
```

Open [the calculator](http://localhost:5020/Calculator). Choose **Cubao → Quiapo**, **Modern** and **Discounted**. The sample trip is 10 km and costs **₱25.00**. [`/api/routes`](http://localhost:5020/api/routes) should return `source` equal to `demo`.

The default `frontend` profile uses synthetic trips and in-memory fares. It disables administrator sign-in. Stop it with **Ctrl+C** before starting the backend because both [launch profiles](FareLang/FareLang/Properties/launchSettings.json) use port 5020.

## Set up the backend

The backend uses **SQL Server**. [Program.cs](FareLang/FareLang/Program.cs) calls `AddFareLangDatabase`. [Data/SqlServerSetup.cs](FareLang/FareLang/Data/SqlServerSetup.cs) registers `ApplicationDbContext` with `UseSqlServer`. Services that request `FareLangDbContext` share the same instance within each request.

To confirm the provider in your checkout, run this from the repository root.

```powershell
Select-String -Path FareLang/FareLang/Data/SqlServerSetup.cs -Pattern 'UseSqlServer'
```

If the file is missing, check your branch. Older revisions used PostgreSQL. The `FareLangDb` setting and historical PostgreSQL migrations do not configure this SQL Server connection.

### Check the SQL Server connection

1. In SQL Server Management Studio (SSMS), connect to your local instance with Windows Authentication. Select an existing development database or create an empty `FareLangDev` database. Select it in the query window.
2. In PowerShell, replace `.\SQLEXPRESS` with your instance, for example `(localdb)\MSSQLLocalDB`, and use the database name you selected in SSMS. The certificate exception below is for local development only. If `FARELANG_SECRETS_DIR` is set, check that its files will not override your local connection.

```powershell
$env:ConnectionStrings__FareLangSqlServer = 'Server=.\SQLEXPRESS;Database=FareLangDev;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --check-database
```

3. In the same SSMS query window, run [verify-sql-server.sql](docs/verify-sql-server.sql). Check that **both the server and database names** match the app output. Report only whether they match. Keep machine names, credentials and private data out of GitHub.

The command reads the two names and exits without starting the website or changing the database. Keep the PowerShell session open to reuse the setting. For Visual Studio, use `ConnectionStrings:FareLangSqlServer` in the web project's **Manage User Secrets**.

### Prepare an empty import database

Use **SQL Server 2019 or later** with a fresh database for the [Code First migration](docs/REV-02.02.md). Keep earlier prototype databases separate. After confirming the target above, run the following command twice.

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --schema-only
```

Run [verify-sql-server-schema.sql](docs/verify-sql-server-schema.sql) in SSMS after each run. Expect one migration, nine empty application tables and two empty views. This command preserves existing rows. Use an empty target for [#99](https://github.com/Lanceace5432/FareLang/issues/99).

### Prepare a sample database

Create a separate, disposable `FareLangDemo` database in SSMS. Switch the PowerShell connection to it so the import target stays empty. Adjust the instance name if needed.

```powershell
$env:ConnectionStrings__FareLangSqlServer = 'Server=.\SQLEXPRESS;Database=FareLangDemo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --check-database
```

Confirm the [connection check](#check-the-sql-server-connection) shows `FareLangDemo` on the same server as SSMS. Then run the sample setup twice.

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --migrate
```

Run one database command at a time. `--migrate` applies the schema and seeds sample fares if no versions exist. For an empty import target, use `--schema-only` instead and skip the sample data steps. Both commands stop if EF Core finds no migrations for `ApplicationDbContext`. Specify `--context ApplicationDbContext` when using EF tools.

After running `--migrate` twice on a fresh sample database, check in SSMS for one version and two rules.

```sql
SELECT DB_NAME() AS DatabaseName,
       (SELECT COUNT(*) FROM farelang.FareMatrixVersions) AS Versions,
       (SELECT COUNT(*) FROM farelang.FareRules) AS Rules;
```

## Start the backend

After preparing the sample database, check the local certificate with `dotnet dev-certs https --check --trust`. If needed, run `dotnet dev-certs https --trust` and approve the local development certificate. Start the web server in the same PowerShell session. Normal startup leaves the schema unchanged.

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https
```

1. Open [Fare Quote](https://localhost:7044/FareQuote). Choose **Modern**, **Student** and **7 km**. Version 1 gives **₱24.25 regular** and **₱19.25 discounted**.
2. Compare the result with the 7 km row in the [Modern](https://localhost:7044/FareMatrix/EJeep) guide. The [Traditional guide](https://localhost:7044/FareMatrix/Traditional) shows ₱20.00 regular and ₱16.00 discounted at 7 km.
3. For stop selection, [check route data](#check-route-data). The fare seed contains no trips. An empty or missing route source returns HTTP 503 at [`/api/routes`](https://localhost:7044/api/routes) while manual quotes still work.

## Check route data

The backend reads `farelang.reviewed_route_stops`. Both stop views are read-only. The [transfer guide](docs/REV-02.02.md) lists the raw tables that supply the stops, distance readings and service reviews. After import, compare the view counts in SSMS and check that the [route API](https://localhost:7044/api/routes) returns `source` equal to `database`.

Before import, use the [local rollback test](docs/REV-02.02.md#test-the-two-views) to exercise both directions on SQL Server Express. Use the [frontend profile](#run-the-frontend) for an interactive demo with sample stops.

## Administrator sign-in

Use the existing local administrator account. For first-time setup only, stop the app and run the [setup script](scripts/Set-FareLangOwner.ps1) in PowerShell 7. It **replaces** `Admin:Email` and `Admin:PasswordHash` in .NET User Secrets for this project. Skip it if the account already works.

```powershell
./scripts/Set-FareLangOwner.ps1
dotnet run --project FareLang/FareLang --no-build --launch-profile https
```

1. Visit [Admin](https://localhost:7044/Admin) while signed out. The app redirects to [Administrator Login](https://localhost:7044/Admin/Account/Login).
2. Sign in and open [Manage published fares](https://localhost:7044/Admin/FareMatrix/Manage). Saving a draft leaves public prices unchanged. Use the demo database for edits.
3. Sign out and revisit the editor. It should redirect to login again.

The configured owner can sign in directly. The [single-administrator change](https://github.com/Lanceace5432/FareLang/pull/134) removes account requests separately.

## How fares work

The app chooses the latest published matrix effective on the Philippine calendar date. Version 1 uses these sample rates effective 28 September 2026.

| Jeepney | First 4 km | Each additional km |
|---|---:|---:|
| Traditional | ₱14.00 | ₱2.00 |
| Modern | ₱17.00 | ₱2.40 |

Manual quotes accept 1–50 km. The service charges fractional kilometers beyond 4 km proportionally. Students, senior citizens and PWDs get 20% off the unrounded subtotal. Each payable amount is rounded once to the nearest ₱0.25, with ties rounded away from zero.

For a 7 km Modern trip, the subtotal is ₱17.00 + 3 × ₱2.40 = ₱24.20. A student pays 80% of that amount, or ₱19.36 before rounding. Rounding gives **₱19.25**.

A **matrix fare** needs a verified distance, confirmed vehicle eligibility and a matching guide amount. Mapped, straight-line and sample distances are estimates. A saved fare can be out of date. See the [fare guide audit](docs/fare-matrix-audit.md) and [mapped trip coverage](docs/coverage-plan.md) for the evidence behind those labels.

## Architecture

- **MVC request.** The [Razor form](FareLang/FareLang/Views/FareQuote/Index.cshtml) posts vehicle, passenger and distance to [`FareQuoteController.Calculate`](FareLang/FareLang/Controllers/FareQuoteController.cs). MVC binds a `FareQuotePageModel`. The controller returns validation errors or passes the quote back to the view.
- **Dependency injection.** [`Program.CreateApp`](FareLang/FareLang/Program.cs) supplies [`FareCalculationService`](FareLang/FareLang/Services/FareCalculationService.cs) with an [`IFareMatrixRepository`](FareLang/FareLang/Services/IFareMatrixRepository.cs). The [in-memory implementation](FareLang/FareLang/Services/InMemoryFareMatrixRepository.cs) serves sample data. The [EF Core implementation](FareLang/FareLang/Services/FareMatrixRepository.cs) reads the local database. The calculation is identical for both sources.
- **Draft changes.** [`AdminFareMatrixController.Save`](FareLang/FareLang/Controllers/AdminFareMatrixController.cs) requires administrator authorization and an anti-forgery token. [`FareAmountAttribute`](FareLang/FareLang/Models/FareMatrixDraftModel.cs) overrides `ValidationAttribute.IsValid` to check amounts. [`FareMatrixService.SaveAsync`](FareLang/FareLang/Services/FareMatrixService.cs) writes through [`IFareMatrixDraftRepository`](FareLang/FareLang/Services/IFareMatrixDraftRepository.cs). The controller redirects after saving, so refreshing the page does not submit the draft twice.
- **Routes.** [`RoutesController`](FareLang/FareLang/Controllers/RoutesController.cs) combines stops and published rates into a [route snapshot](FareLang/FareLang/Services/RouteSnapshot.cs). The browser can reuse the last valid snapshot during an interruption. It never connects directly to the database.

## Run the tests

From the repository root, run the .NET suite and, with Node.js 22.18 or later, the JavaScript checks. The tests use isolated fixtures and do not require a running web server or a personal database.

```powershell
dotnet test FareLang/FareLang.slnx
node --test FareLang/FareLang.Tests/*.test.mjs scripts/*.test.mjs
```

[`FareCalculationServiceTests`](FareLang/FareLang.Tests/FareCalculationServiceTests.cs) covers the 4 km boundary and the discount order. The original suite uses xUnit. When [NUnit discovery](https://github.com/Lanceace5432/FareLang/issues/108) and the two fixtures below are present, run this focused check or find the same classes in Visual Studio Test Explorer.

```powershell
dotnet test FareLang/FareLang.slnx --no-build --filter "FullyQualifiedName~AdminLoginViewModelTests|FullyQualifiedName~FareMatrixRestoreTests"
```

Expect six NUnit cases covering invalid login fields and draft restoration. See [REV-01.09](https://github.com/Lanceace5432/FareLang/issues/127) for the OOP and SOLID checks and [Section IV](https://github.com/Lanceace5432/FareLang/issues/128) for the code walkthrough task.

## Troubleshooting

| Symptom | What to check |
|---|---|
| Port 5020 is in use | Stop the other launch profile with **Ctrl+C**. Start one profile at a time. |
| The database cannot be opened | Check `UseSqlServer` in `Data/SqlServerSetup.cs`, the local SQL Server service and `ConnectionStrings__FareLangSqlServer` in this shell. Repeat the [connection check](#check-the-sql-server-connection) before starting the app. |
| The calculator shows old data | Check `/api/routes` on the same port, then use **Refresh routes**. The browser may be using a saved snapshot. |
| The map background is blank | Leaflet and map tiles may require internet access. The manual quote works locally. **Report a problem** also opens an external LTFRB form. |
| Login is unavailable | Use the `https` profile, verify that the local owner is configured and restart the app after changing User Secrets. |

## Project team

Adelaine S. Entac · Andrey Benedict P. Estrope · Rhea Mae V. Cagil · Ace Lance T. Benegas
