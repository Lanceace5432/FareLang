# REV-03.04 · Handle unavailable data and offline recovery

[Issue #107](https://github.com/Lanceace5432/FareLang/issues/107) covers the calculator in [PR #157](https://github.com/Lanceace5432/FareLang/pull/157). The online calculator hides the status notice once fresh data arrives. If the network or API fails, the calculator keeps the last valid public data and displays its timestamp. Without saved data, stop and distance inputs stay disabled until a successful response.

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

## Results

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
