# FareLang

FareLang is an ASP.NET Core MVC app for estimating Metro Manila jeepney fares. Choose two stops or enter a distance, select a Traditional or Modern jeepney, and compare regular and discounted fares.

In **Details**, choose **Location** and **Destination** from the searchable dropdowns. The destination list follows the direction of travel. The fare and map update as soon as both stops are selected. For a manual estimate, select **Distance** and enter 1 to 50 km in 0.1 km steps.

FareLang runs on **localhost**. Try the sample trips without a database, or connect a local database to edit fares and test sign-in. The team uses GitHub for source control and code review.

Start new work from `dev` and target `dev` in your pull request. The [branch and release guide](CONTRIBUTING.md) covers promotion through `test`, `stage` and `release` to `main`.

### Run the verified local copy on the provisioned Windows account

From the repository root, run the following command in PowerShell 7.

```powershell
pwsh -NoProfile -File .\scripts\Start-Local.ps1
```

Open [Calculator](https://localhost:7044/Calculator) or [Admin](https://localhost:7044/Admin). Stop with **Ctrl+C**. Add `-NoBuild` to reuse an up-to-date Release build.

The launcher reads the Windows user's encrypted credential from `%LOCALAPPDATA%\FareLang\Issue99\App.xml`. Both databases are on this PC in SQL Server LocalDB. FareLang needs no Supabase connection, import or sample seeding at startup.

| Local database | Purpose |
|---|---|
| `FareLang99_Acceptance` | The app reads routes and fares here and saves admin changes here. |
| `FareLang99_Frozen` | Read-only [original transfer](docs/REV-02.04.md). Keep it unchanged. |

The [verification run](docs/REV-02.12.md) used an isolated restore for the test publication. See the [SQL checkpoints](docs/REV-02.08.md) and [transit comparison](docs/REV-02.11.md) for the results.

The rider API exposes two pilot directions from the 65 imported routes. Search **Location** for additional boarding stops from the bundled maps. Distances remain estimates. Select the **Distance** card to check a manual fare.

### Present without internet

Build before leaving the network. Keep the app and local SQL Server running, open the landing page, then choose **Calculate my fare**. Streets, labels, route lines and stops load locally, even on a first visit with Wi-Fi off. Leave **Layers → Street map (online)** unchecked. When a saved calculator is available, it can also reopen on the same localhost address during a server interruption. Fares refresh automatically on reconnection.

The [local archive](FareLang/FareLang/wwwroot/maps/metro-manila-20261218.pmtiles) contains Metro Manila vector tiles from the [Protomaps basemap](https://docs.protomaps.com/basemaps/downloads) dated 18 December 2026. Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) under the [ODbL](https://opendatacommons.org/licenses/odbl/1-0/), with Natural Earth. Rendering uses [protomaps-leaflet 5.1.0](https://www.npmjs.com/package/protomaps-leaflet/v/5.1.0) and its [license](FareLang/FareLang/wwwroot/lib/protomaps-leaflet/LICENSE). No external street tiles are prefetched.

To regenerate from an available planet build, run `pmtiles extract <planet.pmtiles> metro-manila-20261218.pmtiles --bbox=120.80,14.20,121.30,14.90 --minzoom=5 --maxzoom=13` followed by `pmtiles verify metro-manila-20261218.pmtiles`. When changing the build date, update the filename in the calculator and service worker and increment the cache version.

On a new machine without the provisioned copy, use the frontend or sample database instructions below.

| Goal | Where to start | Local URL |
|---|---|---|
| Try the calculator without a database | [Run the frontend](#run-the-frontend) | [Calculator](http://localhost:5020/Calculator) |
| Work with stored fares and drafts | [Set up the backend](#set-up-the-backend) | [Calculator](https://localhost:7044/Calculator) |
| Test the map against a database | [Check route data](#check-route-data) | [Route data](https://localhost:7044/api/routes) |
| Manage fares | [Administrator sign-in](#administrator-sign-in) | [Admin](https://localhost:7044/Admin) |

## Build from a clean checkout

Use Git, PowerShell 7 and the **.NET 10 SDK** or a later SDK with the .NET 10 and ASP.NET Core 10 runtimes installed. Run the examples from the repository root. If you already have the project, skip the first two commands. The first restore needs access to NuGet.

```powershell
git clone --branch dev https://github.com/Lanceace5432/FareLang.git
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

See the [entity relationship diagram](docs/farelang-erd.svg) for table relationships and the [SQL Server data dictionary](docs/REV-02.09.md) for column types, constraints and the two read-only views.

The backend uses **SQL Server**. [Program.cs](FareLang/FareLang/Program.cs) calls `AddFareLangDatabase`. [Data/SqlServerSetup.cs](FareLang/FareLang/Data/SqlServerSetup.cs) registers `ApplicationDbContext` with `UseSqlServer`. Services that request `FareLangDbContext` share the same instance within each request.

To confirm the provider in your checkout, run this from the repository root.

```powershell
Select-String -Path FareLang/FareLang/Data/SqlServerSetup.cs -Pattern 'UseSqlServer'
```

If the file is missing, check that you are on `dev`. The backend reads `ConnectionStrings:FareLangSqlServer`. The [dependency audit](https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/docs/backend-dependencies.md) covers the older PostgreSQL tools and rollback history.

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

Run [verify-sql-server-schema.sql](docs/verify-sql-server-schema.sql) in SSMS after each run. Expect one migration, nine empty application tables and two empty views. This command preserves existing rows. For the [one-time transfer of existing FareLang data](docs/REV-02.04.md), keep the designated target empty and skip sample seeding. After the transfer, run the [SSMS import check](docs/verify-import-99.sql) before testing edits on a separate copy.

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

1. Open [Calculator](https://localhost:7044/Calculator) and select the **Distance** card. Choose **Modern**, **Student** and **7 km**. Version 1 gives **₱24.25 regular** and **₱19.25 discounted**.
2. Compare the result with the 7 km row in the [Modern](https://localhost:7044/FareMatrix/EJeep) guide. The [Traditional guide](https://localhost:7044/FareMatrix/Traditional) shows ₱20.00 regular and ₱16.00 discounted at 7 km.
3. For stop selection, [check route data](#check-route-data). The fare seed contains no trips. An empty or missing route source returns HTTP 503 at [`/api/routes`](https://localhost:7044/api/routes) until transit data is imported.

## Check route data

The backend reads `farelang.reviewed_route_stops`. Both stop views are read-only. The [transfer guide](docs/REV-02.02.md) lists the raw tables that supply the stops, distance readings and service reviews. After import, compare the view counts in SSMS and check that the [route API](https://localhost:7044/api/routes) returns `source` equal to `database`.

Before import, use the [local rollback test](docs/REV-02.02.md#test-the-two-views) to exercise both directions on SQL Server Express. Use the [frontend profile](#run-the-frontend) for an interactive demo with sample stops.

## Administrator sign-in

The [login handler](FareLang/FareLang/Controllers/AccountController.cs) accepts one [configured administrator](FareLang/FareLang/Services/AdminCredentials.cs). If the account already works, go directly to [Admin](https://localhost:7044/Admin). For first-time setup only, stop the app and run the [setup script](scripts/Set-FareLangOwner.ps1) in PowerShell 7. It **replaces** `Admin:Email` and `Admin:PasswordHash` in .NET User Secrets for this project.

```powershell
./scripts/Set-FareLangOwner.ps1
dotnet run --project FareLang/FareLang --no-build --launch-profile https
```

1. Visit [Admin](https://localhost:7044/Admin) while signed out. The app redirects to [Administrator Login](https://localhost:7044/Admin/Account/Login).
2. Sign in and open [Manage published fares](https://localhost:7044/Admin/FareMatrix/Manage). Confirm both rates and the effective date. **Save changes** publishes them together. Use the demo database for edits.
3. Sign out and revisit the editor. It should redirect to login again.

Successful sign-in redirects to `/Admin`. Sign-out revokes the session on the server. If two editor tabs save different changes, the older revision returns HTTP 409. Reload the editor and compare the stored rates before resubmitting.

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

- **MVC request.** The calculator displays inline estimates. The anti-forgery protected FareQuote/Calculate POST returns JSON for clients.
- **Dependency injection.** [`Program.CreateApp`](FareLang/FareLang/Program.cs) supplies [`FareCalculationService`](FareLang/FareLang/Services/FareCalculationService.cs) with an [`IFareMatrixReader`](FareLang/FareLang/Services/IFareMatrixRepository.cs). The [in-memory implementation](FareLang/FareLang/Services/InMemoryFareMatrixRepository.cs) serves sample data. The [EF Core implementation](FareLang/FareLang/Services/FareMatrixRepository.cs) loads the published version effective on the Manila date. The quote service uses its rates for both amounts.
- **Draft changes.** [`AdminFareMatrixController.Save`](FareLang/FareLang/Controllers/AdminFareMatrixController.cs) requires administrator authorization and an anti-forgery token. [`FareAmountAttribute`](FareLang/FareLang/Models/FareMatrixDraftModel.cs) overrides `ValidationAttribute.IsValid` to check amounts. [`FareMatrixService.SaveAsync`](FareLang/FareLang/Services/FareMatrixService.cs) writes through [`IFareMatrixDraftRepository`](FareLang/FareLang/Services/IFareMatrixDraftRepository.cs). The controller redirects after saving, so refreshing the page does not submit the draft twice.
- **Routes.** [`RouteSnapshotService.GetAsync`](FareLang/FareLang/Services/RouteSnapshotService.cs) combines reviewed stops and effective rates. [`RoutesController`](FareLang/FareLang/Controllers/RoutesController.cs) returns the snapshot, HTTP 204 for a matching fare version or HTTP 503 when the data is unavailable.

Follow the [MVC request walkthrough](docs/REV-01.01.md) from a passenger quote to a draft edit. [Section IV](https://github.com/Lanceace5432/FareLang/blob/a7d872506206b8ef10d7dae9244c6d9cd693f58d/docs/REV-01.10.md) explains the four OOP pillars and five SOLID principles using the 7 km example. The [NUnit and SQL Server results](https://github.com/Lanceace5432/FareLang/blob/298ec7f22b4811f5e4a271c20afc73a9fcb6c581/docs/REV-01.05.md) include the tested commit, commands and Visual Studio Test Explorer capture.

## Run the tests

From the repository root, run the .NET suite and, with Node.js 22.18 or later, the JavaScript checks. The default tests use isolated fixtures and do not require a running web server or a personal database.

```powershell
dotnet test FareLang/FareLang.slnx
node --test FareLang/FareLang.Tests/*.test.mjs scripts/*.test.mjs
```

Run the four [explicit SQL Server migration tests](docs/REV-04.02.md#local-sql-server-checks) separately. The linked command uses `.\SQLEXPRESS` by default and supports LocalDB or another local named instance.

The [REV-02 restart tests](FareLang/FareLang.Tests/SqlServerRestartTests.cs) use the same instance setting. They create and drop a unique database per test. One test follows the pilot routes, quotes and admin edits across fresh application hosts. The other expects HTTP 503 from both public APIs when the catalog is missing. These checks use synthetic data. The [independent comparison](docs/REV-02.08.md) covers the approved transfer.

```powershell
dotnet test FareLang/FareLang.Tests --filter 'FullyQualifiedName~SqlServerRestartTests'
```

For the REV-01 checks, run the filter below after the full suite. In Visual Studio, open `FareLang/FareLang.slnx`, select **Test > Test Explorer** and run all tests. The adapter discovers NUnit alongside xUnit.

```powershell
dotnet test FareLang/FareLang.slnx --no-build --filter 'FullyQualifiedName~FareQuoteNUnitTests|FullyQualifiedName~FareMatrixContractIntegrationTests|FullyQualifiedName~AdminMvcNUnitTests'
```

On [`75ed392`](https://github.com/Lanceace5432/FareLang/commit/75ed3925562e50b037172f81a270acc5214672b2), the filter ran 20 NUnit cases. Six [quote cases](FareLang/FareLang.Tests/FareQuoteNUnitTests.cs) covered validation, the 4 km boundary and discount order. Seven [repository cases](FareLang/FareLang.Tests/FareMatrixContractIntegrationTests.cs) checked effective fares and invalid edits. Seven [MVC cases](https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/AdminMvcNUnitTests.cs) covered login, authorization, anti-forgery and redirects.

## Troubleshooting

| Symptom | What to check |
|---|---|
| Port 5020 is in use | Stop the other launch profile with **Ctrl+C**. Start one profile at a time. |
| The database cannot be opened | Check `UseSqlServer` in `Data/SqlServerSetup.cs`, the local SQL Server service and `ConnectionStrings__FareLangSqlServer` in this shell. Repeat the [connection check](#check-the-sql-server-connection) before starting the app. |
| The calculator shows old data | Check `/api/routes` on the same port. The calculator refreshes in the background. If a connection fails, reconnect or select **Retry**. |
| The map shows stops without streets | Confirm the local PMTiles archive is present under `wwwroot/maps`, rebuild and reload the calculator. The optional online layer and external links such as the LTFRB form need internet. |
| Login is unavailable | Use the `https` profile, verify that the local owner is configured and restart the app after changing User Secrets. |

## Project team

Adelaine S. Entac · Andrey Benedict P. Estrope · Rhea Mae V. Cagil · Ace Lance T. Benegas
