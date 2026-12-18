# FareLang

<img align="right" src="FareLang/FareLang/wwwroot/images/fare-matrix/traditional-mobile.png" width="22%" alt="Traditional jeepney">

**Magkano po?** FareLang helps Metro Manila commuters estimate jeepney fares. Pick two stops to compare regular and discounted fares for traditional and modern jeepneys.

**[Open FareLang](https://farelang.vercel.app/)** · [Calculator](https://farelang.vercel.app/Calculator) · [Traditional guide](https://farelang.vercel.app/FareMatrix/Traditional) · [Modern guide](https://farelang.vercel.app/FareMatrix/EJeep)

<a id="run-the-frontend"></a>

> **`main`** is for [deployment](#deploy-from-main). To run the app on your laptop with sample trips or SQL Server, use [`local`](https://github.com/Lanceace5432/FareLang/blob/local/README.md#local-setup).

## Try a fare

Choose a boarding stop and destination in **Details**, then select the jeepney and passenger types. The map shows the trip distance. For comparison, the **7 km** row in each fare guide gives these example prices.

| Jeepney | Regular | Discounted |
| :--- | ---: | ---: |
| Traditional | ₱20.00 | ₱16.00 |
| Modern | ₱24.25 | ₱19.25 |

**Why ₱19.25?** The Modern fare starts at ₱17.00 for the first 4 km. Three more kilometers at ₱2.40 bring it to ₱24.20. For students, seniors and PWDs, FareLang takes 20% off that subtotal, then rounds ₱19.36 to the nearest ₱0.25.

These examples use [fare matrix v1](docs/fare-matrix-audit.md). The live guides show the published rates. Distances on the map may be estimates.

## Inside FareLang

| Question | Where to look |
| :--- | :--- |
| How does a trip become a quote? | [MVC request flow](docs/REV-01.01.md) · [Fare calculation](FareLang/FareLang/Services/FareCalculationService.cs) |
| Which trips can riders explore? | [Route coverage](docs/coverage-plan.md) · [Distance estimates](docs/BE-06.md) |
| What happens if the connection drops? | [Saved fares and recovery](docs/BE-16.md) |
| Who can change fares? | [Admin workflow and publication history](docs/fare-publication.md) |

<a id="set-up-the-backend"></a>

## Deploy from main

Deploy Render and Vercel from the **same `main` commit** at the repository root.

1. **Supabase PostgreSQL** holds the published rates and reviewed stops. Verify an active fare version and a populated `farelang.reviewed_route_stops` view. [App startup](FareLang/FareLang/Program.cs) leaves the schema and data unchanged.
2. **Render** runs the ASP.NET Core MVC backend on .NET 10. Use the [Dockerfile](Dockerfile) and set `ConnectionStrings__FareLangDb` to the Npgsql connection string. The app listens on `PORT` (default `10000`).
3. **Vercel** serves `FareLang/FareLang/wwwroot` and [forwards requests](vercel.ts) to Render. Set `FARELANG_BACKEND_ORIGIN` to the Render HTTPS origin without a path, credentials, query or fragment.

For admin access, set `Admin__Email` and `Admin__PasswordHash` on Render. If using mounted secret files, set `FARELANG_SECRETS_DIR`. Keep credentials off Vercel and out of Git and the Docker image.

### Check the release

Open [fare data](https://farelang.vercel.app/api/fares) and [route data](https://farelang.vercel.app/api/routes). Both should report `source` as `database`. Confirm a fare version and effective date, then choose two stops in the [calculator](https://farelang.vercel.app/Calculator) and compare the result with the matching guide.

<details>
<summary>Deployment checks and troubleshooting</summary>

If fares load but routes return HTTP 503, check the [reviewed stops view](FareLang/FareLang/Services/RouteData.cs). If a rider sees **Fares may be outdated**, reconnect and choose **Retry**.

From the deployed commit, run the [release checks](docs/BE-14.md) in PowerShell 7.

```powershell
./scripts/Test-Deployment.ps1 -Origin https://farelang.vercel.app -CheckAssets
```

The script compares public files and checks the admin redirect, cookies and form protection. It sends one empty sign-in request. Authenticated checks require separate credentials.

</details>

## Project team

[Adelaine Entac](https://github.com/adelaineentac) · [Andrey Benedict Estrope](https://github.com/dreinotfound) · [Rhea Mae Cagil](https://github.com/rheacagil) · [Ace Lance Benegas](https://github.com/Lanceace5432)

<sub>Map tiles by [Protomaps](https://docs.protomaps.com/basemaps/downloads). Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) under the [ODbL](https://opendatacommons.org/licenses/odbl/1-0/), with [Natural Earth](https://www.naturalearthdata.com/).</sub>
