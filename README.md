# FareLang

FareLang helps Metro Manila riders check jeepney fares. Choose two stops, a Traditional or Modern jeepney, and a passenger type. The calculator shows the source of the distance and whether the fare may be out of date.

[Live calculator](https://farelang.vercel.app/Calculator) · [Stable branch](https://github.com/Lanceace5432/FareLang/tree/stable) · [Kanban board](https://github.com/users/Lanceace5432/projects/4) · [Route data contract](docs/route-stops.sql)

## Start here

Use the [revision branch](https://github.com/Lanceace5432/FareLang/tree/revision) for [REV-01](https://github.com/Lanceace5432/FareLang/issues/88) work and pull requests. For a local preview, [run the frontend](#run-the-frontend). To trace a quote or an administrator edit, see [Architecture](#architecture).

| What you want to run | How to identify the code | Setup |
|---|---|---|
| Calculator with sample trips | Any checkout | [Frontend](#run-the-frontend) · no database or login |
| Backend at [`47f361d`](https://github.com/Lanceace5432/FareLang/tree/47f361d19e557998569cc5d0096f6b496d2542a6) | `Data/FareLangDbContext.cs` and `UseNpgsql` | [PostgreSQL](#postgresql-backend) · owner and approved accounts |
| Backend with the [SQL Server changes](https://github.com/Lanceace5432/FareLang/issues/97) | `Data/ApplicationDbContext.cs` and `UseSqlServer` | [SQL Server](#sql-server-backend) · [one configured administrator](https://github.com/Lanceace5432/FareLang/issues/94) |

Check [Program.cs](FareLang/FareLang/Program.cs) before configuring a database. Commit `47f361d` predates the SQL Server and NUnit changes. The two backend setups use different connection keys and migrations.

## Run the frontend

Install the .NET 10 SDK. To start from a clean checkout, run these commands in PowerShell 7. If you already have the code, start at `dotnet restore` in the repository root. The first restore needs access to NuGet.

```powershell
git clone --branch revision --single-branch https://github.com/Lanceace5432/FareLang.git
cd FareLang
dotnet restore FareLang/FareLang.slnx
dotnet build FareLang/FareLang.slnx --no-restore
dotnet test FareLang/FareLang.slnx --no-build
dotnet run --project FareLang/FareLang --no-build --launch-profile frontend
```

Open [the calculator](http://localhost:5020/Calculator) and check that [`/api/routes`](http://localhost:5020/api/routes) returns `source` equal to `demo`. The default `frontend` profile uses in-memory rates and synthetic journeys. It skips User Secrets and database registration and disables administrator sign-in. Stop it with **Ctrl+C** before running the backend. Both profiles use port 5020.

Try **Cubao → Quiapo** with **Modern** and **Discounted**. The sample distance is 10 km and the sample fare is ₱25.00. Switch the destination to **Divisoria** to see a straight-line estimate for a trip with unverified route distance. These are interface fixtures. Do not use them to check a real fare.

## Published release

**16 December 2026 · 20 of 20 release tasks complete.** The [revision tasks](https://github.com/Lanceace5432/FareLang/issues/88) are tracked separately. The release includes the fare calculator, published fare guides, administrator tools, offline access and a direct link to LTFRB complaints.

**Mapped fares are estimates.** Two tasks are archived until the required datasets are available. BE-19 covers current operators, platforms and vehicle eligibility. BE-20 covers independently measured distances. Both [published fare guides](docs/fare-matrix-audit.md) were checked through 50 km. The imported routes still lack independent distance and service confirmation.

## Explore mapped trips

Open **Trip details → Explore 65 mapped trips** in the live calculator. Choose a direction and two stops. Where estimates are available, select **Use in calculator** to see the fare and mapped path for that trip.

| [Modern trip coverage](docs/coverage-plan.md) | Directions | Selectable stop pairs |
|---|---:|---:|
| Regular and discounted estimates | 46 | 21,424 |
| Stop lists only | 19 | 5,459 |
| **Total** | **65** | **26,883** |

Try **Modern → Plaza Lawton → PITX (arrival)**. The [mapped distance](docs/pilot-geometry.md) is 11.997 km. Version 1 estimates ₱36.25 regular or ₱29.00 discounted. For the return trip, start at **PITX (departure)**. Trip Details shows distance confidence and fare eligibility separately.

Reviewers can [preview real stop selections privately](docs/pilot-review.md#preview-real-stop-selections-privately) with the draft map distances and active matrix. The [approval workflow](docs/pilot-review.md#prepare-a-first-approval) checks service and measured distance independently for each direction. The public API only prices an eligible journey with a reviewed distance in range.

## Understand a result

| Distance label | Evidence | What the rider sees |
|---|---|---|
| **Verified** | Every cumulative reading from boarding through alighting was checked against a trusted along-route source. | The measured distance. The fare also depends on vehicle approval and the guide's coverage. |
| **Estimated** | At least one reading is a documented estimate, with usable readings throughout the interval. | An approximate distance and a warning that the price may vary. |
| **Not verified** | Evidence for a measured route distance is missing or inconsistent. | The calculator can show a separate mapped or straight-line estimate. The trip explorer shows stops only when it lacks usable geometry. |

An eligible, directed journey with a price takes priority. Otherwise the calculator estimates the fare for the selected vehicle and passenger using the reviewed distance, then a **Mapped route** when available, then the straight-line distance between stops. The latter can understate the road distance and fare. A price estimate does not confirm service in that direction. Check the match, eligibility, matrix date and any saved-data warning separately.

**Matrix fare** requires a verified route distance, confirmed vehicle eligibility and a fare covered directly by the guide. The first 4 km include positive rides below 1 km. Beyond 4 km, whole kilometers match guide rows. Proportional charges for fractional kilometers remain estimates even when the route distance is verified. The API exposes this distinction through `isMatrixFare`. An offline matrix fare is labeled **Saved fare**.

The server calculates estimates for the 157 Lawton–PITX stop pairs. For the other 44 mapped directions with estimates, the browser uses the distance in meters and the published Modern rates in `modernMapRates`. Straight-line estimates use the nearest 0.1 km in the published rate table. Identical stops, zero distance and distances over 50 km have no automatic estimate. The manual [fare quote](http://localhost:5020/FareQuote) accepts 1–50 km.

**Report a problem** opens the [LTFRB complaint form](https://ltfrb.gov.ph/complaints/) directly. Internet is required. FareLang sends no trip details, accepts no complaint submissions and issues no references. Old `GET /Report/Create` links redirect to the same fixed address. On PostgreSQL, the historical EF migrations remain so an existing installation keeps its migration history and records. The application no longer reads or writes passenger reports.

## Architecture

### How a quote reaches the browser

**Bind and validate.** The [Razor quote form](FareLang/FareLang/Views/FareQuote/Index.cshtml) posts vehicle, passenger and distance to [`FareQuoteController.Calculate`](FareLang/FareLang/Controllers/FareQuoteController.cs). MVC binds a `FareQuotePageModel`. Invalid input returns the same view with field errors.

**Calculate.** [`FareCalculationService.CalculateFareQuote`](FareLang/FareLang/Services/FareCalculationService.cs) asks [`IFareMatrixRepository`](FareLang/FareLang/Services/IFareMatrixRepository.cs) for the version in effect on the Philippine date. The service applies any discount before rounding. The controller passes the result back to the view.

### Dependency injection

[`Program.CreateApp`](FareLang/FareLang/Program.cs) registers the repository for constructor injection. The same calculation runs against the [in-memory repository](FareLang/FareLang/Services/InMemoryFareMatrixRepository.cs) or the [EF Core repository](FareLang/FareLang/Services/FareMatrixRepository.cs). EF Core maps the backend entities to database tables through the configured context.

### How an administrator saves a draft

[`AdminFareMatrixController.Save`](FareLang/FareLang/Controllers/AdminFareMatrixController.cs) requires the `AdminOnly` policy and a valid anti-forgery token. [`FareAmountAttribute`](FareLang/FareLang/Models/FareMatrixDraftModel.cs) overrides `ValidationAttribute.IsValid` to check amounts. [`FareMatrixService.SaveAsync`](FareLang/FareLang/Services/FareMatrixService.cs) writes through [`IFareMatrixDraftRepository`](FareLang/FareLang/Services/IFareMatrixDraftRepository.cs). Success redirects to `Manage` so refreshing the page does not repeat the POST. Riders see the change only after publication and its effective date.

Trace the 4 km boundary and discount order in [`FareCalculationServiceTests`](FareLang/FareLang.Tests/FareCalculationServiceTests.cs). See [local test results](#local-verification), [NUnit verification work](https://github.com/Lanceace5432/FareLang/issues/127) and the [Section IV task](https://github.com/Lanceace5432/FareLang/issues/128).

### Public calculator

```mermaid
flowchart LR
    Browser["Rider's browser"] --> Vercel["Vercel · public assets and routing"]
    Browser <--> Cache["Local calculator and public route snapshot"]
    Vercel --> MVC["ASP.NET Core · MVC views and /api/routes"]
    MVC --> Rules["Shared fare calculation"]
    MVC --> DB[("EF Core · published rates and reviewed stops")]
    Browser -->|Report link| LTFRB["LTFRB complaint form"]
```

| Component | Responsibility |
|---|---|
| `Views/Calculator`, `wwwroot/js/calculator-*.js` | Select a stop by name, tap a marker or match a map point to a stop within 150 m. Geolocation requires a user action. The radius is only for stop selection. |
| `GET /api/routes` | Return public stops, directed journeys and separate `estimateFares` tables for each vehicle from the same published matrix. Each table contains regular and discounted prices for 0.1–50 km. The browser can estimate offline without sending stop selections to the server. |
| `Services/RouteData.cs`, `Services/RouteSnapshot.cs` | Read demo data or reviewed stops from the database and price matching stop pairs. The backend returns HTTP 503 when reviewed stops or published rates are unavailable. |
| `Services/FareCalculationService.cs` | Apply the same calculation to route results, manual quotes, public matrices and draft previews. |
| `/FareMatrix/Traditional`, `/FareMatrix/EJeep` | Show the effective published matrix for 1–50 km. Drafts and future rates stay hidden. |
| `/Admin` | Require administrator sign-in for draft changes. |

Paths are relative to `FareLang/FareLang/`. The public frontend runs against its own same-origin API. The browser never connects directly to the database. Local preview uses the same API shape as production.

### Weak connections and offline use

Open the calculator once while online and let the stops load. The browser validates and saves a public snapshot locally. It reuses the last good copy during a timeout, invalid response or service outage. A saved result shows a timestamp and may be outdated. Reconnect or use **Refresh routes** to check again. Demo and backend snapshots have different storage keys.

On HTTPS or localhost, a service worker saves the anonymous calculator page, local assets and all six [trip batches](docs/coverage-plan.md#map-batches). Open `/` or `/Calculator` offline to select stops, view saved route paths and look up estimates. External map tiles, links, administrator access and fresh data require a connection. If the device has no saved copy, or storage is disabled or cleared, connect again to load routes. The cache excludes selections, device coordinates, administrator pages, session cookies and form tokens. Bump the cache version in `wwwroot/sw.js` when changing the offline page or its assets.

## Set up the backend

### Check the SQL Server connection before creating tables ([#96](https://github.com/Lanceace5432/FareLang/issues/96))

The backend on this branch uses [SQL Server](FareLang/FareLang/Data/SqlServerSetup.cs) through `ApplicationDbContext`. The PostgreSQL instructions below apply only to older checkouts that call `UseNpgsql`. The frontend profile uses sample data and skips database registration.

1. In SQL Server Management Studio (SSMS), use Windows Authentication to connect to a local development instance. Create an empty `FareLangDev` database if needed, then select it in the query window.
2. After building the solution, run the following from the repository root in PowerShell. Change `.\SQLEXPRESS` to your instance, such as `(localdb)\MSSQLLocalDB`, and change the database name if needed. The certificate exception is for local development only.

```powershell
$env:ConnectionStrings__FareLangSqlServer = 'Server=.\SQLEXPRESS;Database=FareLangDev;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --check-database
```

3. Run [verify-sql-server.sql](docs/verify-sql-server.sql) in SSMS. Both names must match the command output. The command reads the names and exits without starting the website, applying migrations or inserting data.

The PowerShell setting lasts for the current session. For Visual Studio, set `ConnectionStrings:FareLangSqlServer` in the web project's **Manage User Secrets**. Keep credentials out of Git. The old `FareLangDb` key cannot supply the runtime connection. If you use `FARELANG_SECRETS_DIR`, check that its files do not override your local settings.

**Stop here on an empty database until [#97](https://github.com/Lanceace5432/FareLang/issues/97) supplies the SQL Server migration.** The check above verifies connectivity only. Database-backed pages need their tables and data. Both `--migrate` and `--schema-only` stop when there are no migrations for `ApplicationDbContext`. Use one database command at a time. Select `--context ApplicationDbContext` with EF tools.

### Backend setup for other project stages

Use the [`https` profile](FareLang/FareLang/Properties/launchSettings.json) for local backend development. Run the restore and build steps above first. Check the development certificate with `dotnet dev-certs https --check --trust`. If necessary, trust it with `dotnet dev-certs https --trust`.

Choose **one** setup below. Confirm the target is a disposable development database before applying migrations. Normal startup leaves the schema alone. Keep secrets out of source control, screenshots and logs.

### SQL Server backend

Use this workflow only with `ApplicationDbContext`, the `InitialSqlServer` migration and the [login-only changes](https://github.com/Lanceace5432/FareLang/issues/94). On Windows, use a running SQL Server instance such as SQL Server Express. Your Windows account needs permission to create the development database or apply migrations to an empty database.

In PowerShell, set the connection for this session. Replace `.\SQLEXPRESS` if your local instance differs. The certificate exception is for local development only.

```powershell
$env:ConnectionStrings__FareLangSqlServer = 'Server=.\SQLEXPRESS;Database=FareLangDev;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --migrate
dotnet run --project FareLang/FareLang --no-build --launch-profile https
```

- **Sample fares.** `--migrate` applies EF Core migrations and seeds version 1 only when there are no fare versions. Try [a manual quote](https://localhost:7044/FareQuote) or the [Modern matrix](https://localhost:7044/FareMatrix/EJeep). For 7 km, version 1 gives ₱24.25 regular and ₱19.25 for a student.
- **Import target.** For a fresh database that will receive an import, replace `--migrate` with `--schema-only`. This skips seeding. It does not clear an existing database.
- **Empty map.** Neither command imports stops. An empty `farelang.reviewed_route_stops` table gives HTTP 503 at [`/api/routes`](https://localhost:7044/api/routes). Use the frontend profile for sample trips. The PostgreSQL scripts below are specific to that provider.
- **Administrator.** Open [`/Admin`](https://localhost:7044/Admin) while signed out. It redirects to [login](https://localhost:7044/Admin/Account/Login). Only the existing administrator configured through `Admin:Email` and `Admin:PasswordHash` can sign in. Keep those settings in User Secrets and leave existing credentials unchanged. There is no account request or approval step. Sign out and revisit `/Admin` to check the redirect.

In SQL Server Management Studio (SSMS), connect to the same instance with Windows Authentication, select `FareLangDev` and run this read-only check. On a new sample database, running `--migrate` twice should still give one migration, one version, two rules and zero stops.

```sql
SELECT DB_NAME() AS DatabaseName,
       (SELECT COUNT(*) FROM farelang.__EFMigrationsHistory) AS Migrations,
       (SELECT COUNT(*) FROM farelang.FareMatrixVersions) AS Versions,
       (SELECT COUNT(*) FROM farelang.FareRules) AS Rules,
       (SELECT COUNT(*) FROM farelang.reviewed_route_stops) AS Stops;
```

### PostgreSQL backend

Use this setup when `Program.cs` registers `FareLangDbContext` with `UseNpgsql`. Both backend launch profiles require `ConnectionStrings:FareLangDb`. Use .NET User Secrets locally and the backend host's secret settings in production.

1. Use a development PostgreSQL database. For Supabase, choose a direct connection or a session pooler and use the host, database, port and user from the same option. Configure certificate verification on the backend. See the [Supabase connection guide](https://supabase.com/docs/guides/database/connecting-to-postgres).
2. Set the connection string from PowerShell 7 using a masked prompt. Example structure — `Host=<host>;Port=<port>;Database=<database>;Username=<user>;Password=<password>;SSL Mode=VerifyFull;Root Certificate=<CA path>`.
3. Review the target and migrations. Run the setup command only when you intend to apply pending migrations and seed an empty database. Normal startup leaves the schema alone.

```powershell
$db = Read-Host 'Development PostgreSQL connection string' -AsSecureString
@{ 'ConnectionStrings:FareLangDb' = [System.Net.NetworkCredential]::new('', $db).Password } |
    ConvertTo-Json -Compress | dotnet user-secrets set --project FareLang/FareLang
Remove-Variable db
dotnet run --project FareLang/FareLang --launch-profile https -- --migrate
dotnet run --project FareLang/FareLang --launch-profile https
```

Open [the backend](https://localhost:7044). Use a migration role for setup and a runtime role with the permissions needed for published rates, route reads and authorized drafts. Keep `farelang` outside the Supabase Data API's exposed schemas. Existing SQLite data is never imported automatically.

#### Modern jeepney data in Supabase

On 16 December 2026, a read-only comparison matched every row in the [Modern export](docs/BE-04.md#what-was-checked) against Supabase. The import contains **65 route patterns, 65 trips, 1,152 stops and 1,642 ordered stop visits**. The source labels 63 directions as Modern jeepney candidates and two as historical electric services from 2015.

The backend's reviewed view covers both Lawton–PITX directions, with 25 distinct stops, 26 visits and 157 directed stop pairs. All 26 staged distances are map estimates. The review tables contain zero independently verified readings and zero service approvals. The explorer uses six public files to cover all 65 directions.

#### Set up a new route database

The shared Supabase database already has the import and both views. Use these steps for a new database.

1. Follow the [import instructions](docs/BE-04.md#repeat-the-check). The import yields 26,971 forward pairs before boarding, alighting and same-location exclusions. Each offline batch supports up to 2,000 readings and 5,000 pairs before deduplication.
2. [docs/route-stops.sql](docs/route-stops.sql) creates a read-only `farelang.route_stops` view over two complete trips. The pilot has 26 readings and 157 pairs. The app never installs the view or changes transit data.
3. For this revision, apply [the review migration](docs/pilot-distance-review.sql) once after BE-04. The backend reads `farelang.reviewed_route_stops`. The old view stays unpriced for existing deployments. Follow the [pilot review guide](docs/pilot-review.md) to stage estimates and check access.
4. Check the pilot against the source before expanding coverage. Keep original evidence private. Use cumulative **kilometers** along the trip and an explicit confidence label. Sequence, elapsed time and straight-line distance cannot establish route kilometers.

The matcher subtracts the boarding reading from the alighting reading on the same trip. Every intervening reading must increase. A return journey needs its own forward match. For each vehicle and stop pair a priced journey takes priority, then distance confidence, route ID, trip ID and earliest positions break ties. The browser shows the chosen route ID.

## Fare rules

The application chooses the latest published matrix effective on the Philippine calendar date. The initial fixture and seed use the following version 1 rates effective September 28, 2026.

| Project category and guide | First 4 km | Additional km |
|---|---:|---:|
| [Traditional PUJ](https://drive.google.com/file/d/15IcGdAKFdlSAqaCy8SHh759e6OP8mIZF/view) | ₱14.00 | ₱2.00 |
| [Aircon Modern and Electric PUJ](https://drive.google.com/file/d/1xBNN-_KPeCwPeeYd4cAx1UtB2wMbA9NO/view) | ₱17.00 | ₱2.40 |

Only air-conditioned Modern and electric PUJs belong to the current Modern fare category. Confirm eligibility before approving a service for matrix fares. The project charges exact fractions beyond 4 km up to 50 km. Students, senior citizens and PWDs receive 20% off the unrounded subtotal. Round each payable amount once to the nearest ₱0.25, with ties away from zero. A 7 km Modern example gives ₱24.25 regular and ₱19.25 discounted.

## PostgreSQL administrator setup

For a new PostgreSQL development environment only, provision the project owner who reviews administrator requests. Run `./scripts/Set-FareLangOwner.ps1` in PowerShell 7 or use these manual steps.

```powershell
dotnet build FareLang/FareLang
$adminEmail = Read-Host 'Approved administrator email'
$adminPassword = Read-Host 'Administrator password' -AsSecureString
$adminHash = [System.Net.NetworkCredential]::new('', $adminPassword).Password |
    dotnet FareLang/FareLang/bin/Debug/net10.0/FareLang.dll --hash-admin-password
Remove-Variable adminPassword
if ($LASTEXITCODE -ne 0 -or !$adminHash) { throw 'Could not generate the password hash.' }
@{ 'Admin:Email' = $adminEmail; 'Admin:PasswordHash' = $adminHash } |
    ConvertTo-Json -Compress | dotnet user-secrets set --project FareLang/FareLang
Remove-Variable adminHash
```

Restart the backend and open [Administrator Login](https://localhost:7044/Admin/Account/Login). Both login URLs share five attempts per minute per client IP. Sessions last up to 30 minutes and are stored in the server process. Sign-out or a restart revokes access.

### Review administrator requests

Apply the `AdminAccountRequests` migration with the backend setup command above. The backend needs SELECT, INSERT, UPDATE and DELETE on `farelang."AdminAccounts"`. Keep this table private to the backend. The frontend profile and deployments without owner credentials disable account requests.

1. Applicants open **Request account** on the login page, enter their name, email and password, and keep the reference shown after submission. The backend stores a password hash. Each email can have one pending or approved account.
2. Sign in as the configured owner and open **Pending requests** on `/Admin`. Verify the applicant and their reference through a trusted channel. The submitted email is self-reported. Requests and decisions appear in FareLang only.
3. **Approve** enables sign-in with the submitted credentials and grants fare editing and publishing access. Only the configured owner can review requests. **Decline** removes the pending record and allows a fresh application. Tell the applicant the outcome directly.

Use [Manage published fares](docs/fare-publication.md) from the administrator account. Draft preview, save, discard, confirmed publication, history and restore all use the authenticated backend. Form posts require anti-forgery tokens. Stale revisions return HTTP 409. The older development design preview still does not save changes.

## PostgreSQL deployment

These instructions describe the published PostgreSQL release.

### Host the ASP.NET backend on Render

Create a Docker web service from the repository root. Select the same Git revision as the Vercel preview. The [Dockerfile](Dockerfile) publishes the .NET 10 application, runs it as a non-root user, and listens on Render's `PORT`. Use `/` as the health check. Startup does not migrate or seed the database.

For a public read-only preview, grant the runtime database role schema usage and SELECT on `farelang."FareMatrixVersions"`, `farelang."FareRules"` and `farelang.reviewed_route_stops`. Leave the administrator settings unset. Set `FARELANG_SECRETS_DIR=/etc/secrets` and mount the connection string as a Render secret file named `ConnectionStrings__FareLangDb`. If the connection uses a custom root certificate, mount it separately and use its container path, such as `/etc/secrets/supabase.crt`, with `SSL Mode=VerifyFull`.

Check that `/api/routes` returns `source` equal to `database` and both public matrices show the expected publication. Set the Vercel preview branch's `FARELANG_BACKEND_ORIGIN` to the Render HTTPS origin and redeploy. Keep database credentials on Render.

### Deploy with Vercel

1. Publish the ASP.NET Core application with `dotnet publish FareLang/FareLang -c Release`. Host it on a .NET 10 service with an HTTPS origin and `ASPNETCORE_ENVIRONMENT=Production`. Use a single instance while admin sessions are process-local.
2. Configure `ConnectionStrings__FareLangDb`, `Admin__Email` and `Admin__PasswordHash` only on that backend. For a reviewed migration run `dotnet FareLang.dll --migrate` from the published directory before starting the web process. Provision the route view separately.
3. Import the repository root into Vercel, select the **Other** framework preset and use `stable` for the intended deployment. Set `FARELANG_BACKEND_ORIGIN` to the backend HTTPS origin, for example `https://api.example.org`. Use no path or credentials. Deploy the same revision on both hosts.
4. [vercel.ts](vercel.ts) serves assets from `FareLang/FareLang/wwwroot` and uses [external rewrites](https://vercel.com/docs/routing/rewrites) for Razor pages and the API. The backend owns rendering, persistence and sign-in. Vercel needs no database or administrator settings.
5. Check the preview over HTTPS. Verify the calculator, both matrices, sign-in, logout, the LTFRB destination and offline reload. Confirm that the proxy preserves cookies and POSTs, that sensitive pages remain uncached and that the backend receives the correct scheme and client IP from trusted proxies.

Run the [BE-14 deployment checks](docs/BE-14.md) from the revision deployed to both hosts. They check the public files and administrator redirects, cookies, anti-forgery and sign-out.

## Tests and release checks

### Local verification

Run the full suite from the repository root. The tests use isolated fixtures and in-memory SQLite. They do not verify a live import or deployment.

```powershell
dotnet test FareLang/FareLang.slnx
```

The clean checkout at `47f361d` on Windows built with zero warnings and errors and passed **234 xUnit tests**. The frontend returned HTTP 200 for `/Calculator`, `/FareQuote` and `/api/routes` with demo data.

Once the [NUnit adapter](https://github.com/Lanceace5432/FareLang/issues/108) and both fixtures are present in `FareLang.Tests`, run the focused check below. In Visual Studio, open `FareLang/FareLang.slnx`, build and search **Test Explorer** for the same fixture names. A run that finds no matching tests does not verify NUnit discovery.

```powershell
dotnet test FareLang/FareLang.slnx --no-build --filter "FullyQualifiedName~AdminLoginViewModelTests|FullyQualifiedName~FareMatrixRestoreTests"
```

Expect six NUnit cases covering invalid login fields and draft restoration. These checks are separate from the [OOP and SOLID tests required by REV-01.09](https://github.com/Lanceace5432/FareLang/issues/127). Record the tested commit, test names and results with the [final review](https://github.com/Lanceace5432/FareLang/issues/116).

### JavaScript checks

Use Node.js 22.18+.

```sh
node --test FareLang/FareLang.Tests/*.test.mjs scripts/*.test.mjs
```

### Live checks on 16 December 2026

| Check | Result |
|---|---|
| [Published guides and pilot](scripts/check-pilot-matrix.mjs) | Vercel and Render each matched 200 guide amounts, 157 mapped intervals and 314 estimated fares. |
| [Mapped fares](scripts/check-mapped-fares.cjs) | Desktop Chrome checked 42,848 amounts, 46 transfers to the calculator and all 5,459 stop pairs without estimates. |
| [Offline recovery](scripts/check-coverage.cjs) | Desktop Chrome and Pixel 7 emulation passed offline reload, switching across all six batches and reconnection. |
| [Reporting](docs/BE-12.md) | All four desktop and mobile link checks sent the fixed LTFRB URL without trip data or a referrer. LTFRB returned HTTP 403 to the automated browser. |

### Repeat the checks

For BE-04, compare the [import and pilot](docs/BE-04.md#what-was-checked) with the source export. When independent readings become available, [check distance evidence](docs/BE-04.md#check-distance-evidence) for each direction in a private worksheet.

For BE-05, [check the Plaza Lawton and PITX pilot](docs/BE-05.md) against the owner's CSV export. Compare all 157 directed journeys and confirm that the API keeps the approved fare fields empty while providing separate mapped estimates.

The [BE-06 browser check](docs/BE-06.md) exercises map selection, separate arrival and departure platforms, and offline recovery on desktop and mobile. The Plaza Lawton–PITX pilot has no verified distance or fare in either direction.

For BE-08, run the backend with the `https` profile and open [Traditional](https://localhost:7044/FareMatrix/Traditional) and [Modern](https://localhost:7044/FareMatrix/EJeep) while signed out. Compare the 7 km row with a [student quote](https://localhost:7044/FareQuote) for each vehicle. The regular and final amounts, version and effective date must agree. For the initial publication, expect ₱20.00 and ₱16.00 for Traditional, and ₱24.25 and ₱19.25 for Modern. The source comes from the publication. A plain citation displays as text, and an HTTPS URL without embedded credentials enables the source link.

For BE-16, [check the deployed calculator on a mobile browser](docs/BE-16.md). The `--preview` check takes a single database-backed origin and verifies offline reload and automatic refresh without needing a local demo server.

For BE-22, follow the [coverage checks](docs/coverage-plan.md#rebuild-and-test) to test all six batches, compare estimated fares and confirm that directions without reliable geometry show only stops.

## Project team

Adelaine S. Entac · Andrey Benedict P. Estrope · Rhea Mae V. Cagil · Ace Lance T. Benegas
