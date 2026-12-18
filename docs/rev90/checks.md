# Issue 90 workflow results

Chrome on Windows with SQL Server Express LocalDB. Desktop screenshots use 1440 x 900 CSS pixels and phone screenshots use 390 x 844. The phone checks used Chrome viewport emulation. All amounts below are test data.

## Reproduce

Follow the [local startup and administrator instructions](../../README.md). For publication tests, set the PowerShell environment variable below before setup and launch. Pick an unused database name for each run. Use a disposable configured administrator. Publishing changes the selected database permanently.

~~~powershell
$env:ConnectionStrings__FareLangSqlServer = 'Server=(localdb)\MSSQLLocalDB;Database=FareLangWorkflowCheck;Integrated Security=true;TrustServerCertificate=true'
dotnet run --project FareLang/FareLang -c Release --launch-profile https -- --migrate
dotnet run --project FareLang/FareLang -c Release --launch-profile https
~~~

Run `dotnet test FareLang/FareLang.Tests` and `node --test FareLang/FareLang.Tests/*.test.mjs`. For the separate SQL Server run, set `FARELANG_TEST_SQL_INSTANCE` to `(localdb)\MSSQLLocalDB` and use `dotnet test FareLang/FareLang.Tests --filter FullyQualifiedName~SqlServerMigrationIntegrationTests`.

## Earlier workflow screenshots

| Result | Desktop 1440 x 900 | Phone 390 x 844 | Check |
| --- | --- | --- | --- |
| Pass | [Landing page](story-1440.png) | [Landing page](story-390.png) | All three original ride chapters are visible. The current calculator uses inline distance entry. The old /FareQuote, Review, Draft and History pages return 404. |
| Pass | [Calculator](calculator-1440.png) | [Calculator](calculator-390.png) | Only the fare, estimate label, breakdown and controls remain in the card. [Discount help](hover-1440.png) appears on hover and disappears on pointer exit. |
| Pass | [Manage fares](rates-1440.png) | [Manage fares](rates-390.png) | Sign in and open Manage published fares. Enter rates, date, source and reason. Confirm the rates and date. Save changes publishes in one transaction. |
| Pass | SQL Server LocalDB | Chrome | Saving a PHP 17.00 Modern base created v3 with no draft left. The calculator loaded v3 and retained it offline. Invalid rates left the previous publication intact in integration tests. |
## Final checks

Screenshots show intermediate workflow checks. The final calculator uses the Distance label and highlights unavailable fares. Both matrices retain their PDF links.

- Passed 290 .NET tests, 30 JavaScript tests and four additional SQL Server LocalDB checks. Chrome passed scripts/check-rider-105.cjs at 390 x 844 and 1440 x 900.
- Direct publication requires confirmation. Reusing an outdated form returns HTTP 409 and leaves the published version intact.
- Earlier pilot run checked all 157 local directed stop pairs for mapped Traditional estimates using the Traditional fare table. These paths are Modern service references, not confirmation of Traditional service.
- Checked both fare guides on phones and desktop, with 50 fare rows each.
- Pending full imported transit data and SSMS screenshots.
