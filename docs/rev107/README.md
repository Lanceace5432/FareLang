# REV-03.04 · Handle unavailable data and offline recovery

[Issue #107](https://github.com/Lanceace5432/FareLang/issues/107) covers recovery when route or fare data is unavailable. With saved data, the calculator shows **Offline · Fares may be outdated** and **Retry** just above the LTFRB link. Hover over the warning to see the saved time. If the browser is online but the API fails, the warning reads **Fares may be outdated**. A successful refresh clears it.

## Offline calculator

[Desktop, 1440 × 900](offline-notice-1440.png) · [Phone, 390 × 844](offline-notice-390.png)

With Chrome offline, PITX (departure) to Plaza Lawton showed the street map, an estimated distance of 11.473 km and a regular Traditional fare of ₱29.00. Retry and automatic reconnection both worked in the local SQL route preview.

## Reproduce

Use Windows, Chrome, Node.js 22 or later and the project's .NET SDK. From the repository root, start the app with a configured local SQL Server pilot database containing Plaza Lawton and PITX. The check only reads the database.

~~~powershell
dotnet run --project FareLang/FareLang --launch-profile sqlserver
~~~

Alternatively, use the frontend profile to run the same scenarios against Cubao and Quiapo without SQL Server. Run one profile at a time on port 5020.

~~~powershell
dotnet run --project FareLang/FareLang --launch-profile frontend
~~~

In a second PowerShell terminal, run the [Chrome check](../../scripts/check-offline-107.cjs) and the automated suites.

~~~powershell
npm install --prefix "$env:TEMP/fl107-tools" playwright-core
$env:NODE_PATH = "$env:TEMP/fl107-tools/node_modules"
node scripts/check-offline-107.cjs http://localhost:5020
node --test FareLang/FareLang.Tests/*.test.mjs
dotnet test FareLang/FareLang.Tests
~~~

Set `$env:RIDER_SCREENSHOTS = '1'` before the browser check to replace the four captures. Testing uses fresh Chrome contexts. The calculator must have installed its service worker during an online visit before it can reopen offline. The first offline scenario installs that page while the route request is still pending.

## Original verification results

Chrome 159 on Windows passed on the SQL Server pilot and the frontend demo at 390 × 844 and 1440 × 900. All 292 .NET tests and 30 JavaScript tests passed. The browser simulates failures, a renamed stop and a changed price locally. The screenshots use the SQL Server pilot.

| Scenario | Observed result |
| --- | --- |
| Slow or empty response, missing fares, server error | Loading and failure messages distinguish these states. Retry requests fresh data without reloading the page. |
| Offline reload before a successful response | [Phone](no-data-390.png) and [desktop](no-data-1440.png) show the connection prompt. No amount is quoted. |
| Offline reload after a successful response | [Phone](saved-390.png) and [desktop](saved-1440.png) show the saved time and warning. Stop selection and manual estimates work offline. |
| Failed refresh and retry | The saved price survives an empty response. A valid replacement updates the selected stop by ID and changes the price. |
| Reconnect | The live API replaces the simulated version and updates the open distance estimate. The notice disappears. |
| Two successive outages | The second reconnect starts a fresh request before the earlier request times out. The late response cannot overwrite the saved data. |
| Cache isolation | Cache Storage contains one HTML page, the anonymous calculator. Offline navigation to the landing page, login or protected editor cannot open it. The signed-in .NET test also checks that the shell excludes the administrator identity and form token. |
