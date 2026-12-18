# FareLang

<img align="right" src="FareLang/FareLang/wwwroot/images/fare-matrix/modern-mobile.png" width="22%" alt="Modern jeepney">

**Magkano mula Cubao hanggang Quiapo?** Try a sample trip with FareLang, a jeepney fare calculator for Metro Manila. Compare regular and discounted fares by stop or distance.

**[Run the demo](#local-setup)** · [SQL Server](#set-up-the-backend) · [Admin](#administrator-sign-in) · [Tests](#run-the-tests) · [Docs](#documentation)

> **`revision`** is for local development. For the hosted app, [open FareLang](https://farelang.vercel.app/) or see [deployment on `main`](https://github.com/Lanceace5432/FareLang/blob/main/README.md).

## Local setup

The `frontend` profile includes a map, sample trips and fare guides. No database or admin account is required.

### Build from a clean checkout

You need Git, the **.NET 10 SDK**, repository access and a connection to NuGet for the first build. In PowerShell, start with the last command if you already have `revision` checked out.

```powershell
git clone --branch revision https://github.com/Lanceace5432/FareLang.git
Set-Location FareLang
dotnet build FareLang/FareLang.slnx
```

### Run the frontend

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile frontend
```

Open [localhost:5020/Calculator](http://localhost:5020/Calculator). Under **Details**, choose **Cubao → Quiapo**, then **Modern** and **Discounted**.

| Sample trip | Regular | Discount | You pay |
| :--- | ---: | ---: | ---: |
| 10 km | ₱31.50 | ₱6.50 | **₱25.00** |

Try **Distance → Modern → Student → 10 km** to check the same result manually. Compare the [Traditional](http://localhost:5020/FareMatrix/Traditional) and [Modern](http://localhost:5020/FareMatrix/EJeep) guides for other distances.

<details>
<summary>Run in Visual Studio or change the demo port</summary>

Open [FareLang.slnx](FareLang/FareLang.slnx) in Visual Studio 2026. Select **FareLang** as the startup project, choose **frontend** and press **F5**. Use **https** after setting up SQL Server.

Both profiles use port `5020`. Stop the running profile with **Shift+F5** or **Ctrl+C** before switching. To run the demo on [port 5124](http://localhost:5124/Calculator), append `-- --urls http://localhost:5124` to the frontend command.

</details>

## Documentation

| Topic | Project guides |
| :--- | :--- |
| Fare calculation | [MVC](docs/REV-01.01.md) · [OOP and SOLID](docs/REV-01.10.md) · [Fare calculations](docs/fare-matrix-audit.md) |
| Fare management | [Publish and restore](docs/REV-02.07.md) · [Workflow tests](docs/REV-04.05.md) |
| Data model | [ERD](docs/farelang-erd.svg) · [Data dictionary](docs/REV-02.09.md) · [SQL Server verification](docs/REV-02.12.md) |

## Set up the backend

Use **`https`** for stored fares and admin sign-in. Stop the demo first. If your local database is already configured, [start the backend](#start-the-backend).

<details>
<summary>Already have the team’s provisioned LocalDB copy?</summary>

On the Windows account with the saved application credential, run the [local launcher](scripts/Start-Local.ps1) in PowerShell 7.

```powershell
pwsh -NoProfile -File .\scripts\Start-Local.ps1
```

It opens the separate `FareLang99_Acceptance` copy without importing or seeding. Skip the sample setup below. Leave the frozen transfer database unchanged.

</details>

### Prepare a sample database

Use SQL Server 2019 or later on Windows. In SQL Server Management Studio (SSMS), connect with Windows Authentication and create a **new, empty** database named `FareLangDemo`.

From the repository root, replace `.\SQLEXPRESS` with your instance if needed. This overwrites the project’s local connection setting. The certificate exception is for local development only.

```powershell
$db = 'Server=.\SQLEXPRESS;Database=FareLangDemo;' +
      'Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet user-secrets set "ConnectionStrings:FareLangSqlServer" $db --project FareLang/FareLang
```

### Check the SQL Server connection

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --check-database
```

**Stop if the instance or database differs from SSMS.** Only after confirming your new `FareLangDemo` database, apply the [schema and sample fares](docs/REV-02.02.md).

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --migrate
```

This seeds one fare version and two rules. Transit tables start empty. Use **Distance** for quotes or `frontend` for sample stops.

### Start the backend

Trust the local HTTPS certificate once, then launch the app.

```powershell
dotnet dev-certs https --trust
dotnet run --project FareLang/FareLang --no-build --launch-profile https
```

Open [localhost:7044/Calculator](https://localhost:7044/Calculator). With the sample rates, **Modern → Student → 7 km** gives **₱19.25**.

<a id="demo-admin-account"></a>

## Administrator sign-in

With `https` running, open [Administrator Login](https://localhost:7044/Admin/Account/Login). The `frontend` profile disables sign-in. Use your own sample database when practicing fare changes.

<details>
<summary>Configure a local owner for the first time</summary>

Stop the app. In PowerShell 7, run the [owner setup script](scripts/Set-FareLangOwner.ps1). It prompts for an email and password and replaces any existing local owner settings in .NET User Secrets.

```powershell
.\scripts\Set-FareLangOwner.ps1
```

Restart `https` and sign in. Keep credentials out of Git.

</details>

## Run the tests

After building, run the default .NET suite. The JavaScript tests require Node.js 22.18 or later.

```powershell
dotnet test FareLang/FareLang.slnx --no-build
node --test FareLang/FareLang.Tests/*.test.mjs scripts/*.test.mjs
```

[SQL Server integration tests](docs/REV-04.02.md) run separately against disposable databases.

## Project team

[Adelaine Entac](https://github.com/adelaineentac) · [Andrey Benedict Estrope](https://github.com/dreinotfound) · [Rhea Mae Cagil](https://github.com/rheacagil) · [Ace Lance Benegas](https://github.com/Lanceace5432)

<sub>Map tiles by [Protomaps](https://docs.protomaps.com/basemaps/downloads). Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) under the [ODbL](https://opendatacommons.org/licenses/odbl/1-0/), with [Natural Earth](https://www.naturalearthdata.com/).</sub>
