# FareLang

FareLang is an ASP.NET Core MVC app for estimating Metro Manila jeepney fares. Choose a boarding stop and destination or enter a distance from 1 to 50 km. Compare regular and discounted fares for Traditional and Modern jeepneys. Administrators can update the published rates.

## Local setup

### Run in Visual Studio

Open [FareLang.slnx](FareLang/FareLang.slnx) in Visual Studio 2026 and set **FareLang** as the startup project. Select a profile beside the Run button and press **F5**.

| Profile | Use it for | Open |
| --- | --- | --- |
| `frontend` | Sample trips and fares without SQL Server. Admin sign-in is disabled. | [Calculator](http://localhost:5020/Calculator) |
| `https` | Stored fares, imported routes and admin access. [Set up SQL Server](#set-up-the-backend) once per machine. | [Calculator](https://localhost:7044/Calculator) · [Admin](https://localhost:7044/Admin) |

Press **Shift+F5** before switching profiles. Both use port 5020.

### Build from a clean checkout

Install Git, PowerShell 7 and the .NET 10 SDK. If you already have the repository, open PowerShell at its root and skip the first two commands.

```powershell
git clone --branch revision https://github.com/Lanceace5432/FareLang.git
Set-Location FareLang
dotnet build FareLang/FareLang.slnx
```

### Run the frontend

Select `frontend` in Visual Studio or run this command from the repository root.

```powershell
dotnet run --project FareLang/FareLang --launch-profile frontend
```

In the [calculator](http://localhost:5020/Calculator), open **Details**. Choose **Cubao** for **Location**, **Quiapo** for **Destination**, then **Modern** and **Discounted**. The 10 km sample trip costs **₱25.00**. For a manual estimate, select **Distance** and enter the trip length in kilometers.

### Set up the backend

If your `https` profile already connects to a local database, press **F5** and skip the sample setup. On the Windows account with the team's LocalDB copy, you can also run `pwsh -NoProfile -File .\scripts\Start-Local.ps1` to launch `FareLang99_Acceptance` using the saved credential.

#### Prepare a sample database

For a new Windows setup, use SQL Server 2019 or later. In SQL Server Management Studio, connect to your local instance with Windows Authentication and create an empty `FareLangDemo` database.

<a id="check-the-sql-server-connection"></a>

Save the connection in the web project's .NET User Secrets so both Visual Studio and PowerShell can use it. Replace `.\SQLEXPRESS` with your instance name if needed, for example `(localdb)\MSSQLLocalDB`.

```powershell
dotnet user-secrets set "ConnectionStrings:FareLangSqlServer" 'Server=.\SQLEXPRESS;Database=FareLangDemo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True' --project FareLang/FareLang
dotnet run --project FareLang/FareLang --launch-profile https -- --check-database
```

Confirm that the output shows your local server and **FareLangDemo**. The next command creates the schema and adds sample fares for manual estimates. To choose stops, use the `frontend` profile or a database with [imported route data](docs/REV-02.02.md).

```powershell
dotnet run --project FareLang/FareLang --launch-profile https -- --migrate
```

#### Start the backend

Trust the local HTTPS certificate once with `dotnet dev-certs https --trust`. Select `https` and press **F5**, or run the following command in PowerShell.

```powershell
dotnet run --project FareLang/FareLang --launch-profile https
```

Open the [calculator](https://localhost:7044/Calculator) and select **Distance**. With the sample rates, a **7 km** trip on a **Modern** jeepney costs **₱19.25** for a **Student**. Press **Ctrl+C** to stop a PowerShell launch.

<a id="administrator-sign-in"></a>

## Demo admin account

For the local FareLang demo, start the `https` profile and open [Administrator Login](https://localhost:7044/Admin/Account/Login).

| Field | Demo login |
| --- | --- |
| Email address | `rhea@gmail.com` |
| Password | `123456` |

After signing in, select **Manage published fares** to review the rates. Use `FareLangDemo` for practice because **Save changes** publishes the new rates.

On a new machine, stop the app and run the following command in PowerShell 7. Enter the demo login above when prompted, then restart `https`. FareLang supports one local admin account. **Running the script again replaces the existing login.**

```powershell
.\scripts\Set-FareLangOwner.ps1
```

## Documentation

- [MVC request flow](docs/REV-01.01.md) and [OOP and SOLID walkthrough](docs/REV-01.10.md)
- [Database diagram](docs/farelang-erd.svg), [SQL Server data dictionary](docs/REV-02.09.md) and [migration guide](docs/REV-02.02.md)
- [Fare administration](docs/fare-publication.md) and [route coverage](docs/coverage-plan.md)
- <a id="run-the-tests"></a>[Test commands and results](docs/REV-01.05.md) and [SQL Server verification](docs/REV-02.12.md)
- [All project docs](docs/)

The offline map uses [Protomaps](https://docs.protomaps.com/basemaps/downloads) with data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) under the [ODbL](https://opendatacommons.org/licenses/odbl/1-0/) and [Natural Earth](https://www.naturalearthdata.com/).
