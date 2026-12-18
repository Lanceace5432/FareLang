# REV-01 verification for MVC, OOP and SOLID

On 18 December 2026, the CLI and Visual Studio Test Explorer each passed **278 tests**
with zero failures and zero skips. The [tested commit `75ed392`](https://github.com/Lanceace5432/FareLang/commit/75ed3925562e50b037172f81a270acc5214672b2)
combines [`revision` at `8f82fd3`](https://github.com/Lanceace5432/FareLang/commit/8f82fd3aa3c16be2c51acf2f58b748cd5985af11)
with the [MVC regression tests](https://github.com/Lanceace5432/FareLang/pull/147) and [runtime cleanup](https://github.com/Lanceace5432/FareLang/pull/148).
The [Section IV walkthrough](https://github.com/Lanceace5432/FareLang/blob/a7d872506206b8ef10d7dae9244c6d9cd693f58d/docs/REV-01.10.md)
links directly to that code.

## Reproduce the run

From a clone with the review branch available, use a separate checkout. The run used
Windows, .NET SDK 11.0.100 and the .NET 10 runtime. Both projects target `net10.0`.

```powershell
git worktree add --detach ../FareLang-verify 75ed3925562e50b037172f81a270acc5214672b2
Set-Location ../FareLang-verify
dotnet restore FareLang/FareLang.slnx
dotnet build FareLang/FareLang.slnx --no-restore
dotnet test FareLang/FareLang.slnx --no-build
dotnet test FareLang/FareLang.slnx --no-build --filter 'FullyQualifiedName~FareQuoteNUnitTests|FullyQualifiedName~FareMatrixContractIntegrationTests|FullyQualifiedName~AdminMvcNUnitTests'
node --test FareLang/FareLang.Tests/*.test.mjs scripts/*.test.mjs
```

The clean build had zero warnings and zero errors. The solution ran 258 xUnit and
20 NUnit cases. All 20 NUnit cases passed again under the filter. The JavaScript
suite passed all 41 cases. In Visual Studio 2026, open `FareLang/FareLang.slnx`,
select **Test > Test Explorer**, clear the search and run all tests.

![Visual Studio Test Explorer shows 278 passed, 0 failed and 0 skipped](screenshots/REV-01.05/test-explorer.png)

## Evidence for the design review

| Review item | What the check established |
| --- | --- |
| Encapsulation and inheritance | [InvalidQuote_IsRejectedBeforeMatrixLookup](../FareLang/FareLang.Tests/PassengerFareQuoteTests.cs) rejected five invalid requests before a lookup. [SaveRejectsInvalidAmountAndKeepsStoredDraft](../FareLang/FareLang.Tests/FareMatrixContractIntegrationTests.cs) exercised the `FareAmountAttribute` override. A new context read the original draft after the invalid edit. |
| Abstraction and polymorphism | [RiderQuote_IsIdenticalWithEfCoreAndInMemoryRepositories](../FareLang/FareLang.Tests/SqliteFareMatrixRepositoryTests.cs) ran the same quote service with both implementations of `IFareMatrixReader`. Both returned the same 7 km student quote. |
| Single responsibility | [FareQuoteController](../FareLang/FareLang/Controllers/FareQuoteController.cs) binds and validates the form. [FareCalculationService](../FareLang/FareLang/Services/FareCalculationService.cs) calculates the price. [FareMatrixRepository](../FareLang/FareLang/Services/FareMatrixRepository.cs) loads effective rules. All 11 controller and 35 route snapshot cases passed. |
| Open/closed and dependency inversion | [QuoteAtFourKilometerBoundaryUsesInjectedRates](../FareLang/FareLang.Tests/FareQuoteNUnitTests.cs) injected a test repository into the production service. The 3.9, 4 and 4.1 km cases read once each. [Program.CreateApp](../FareLang/FareLang/Program.cs) selects the reader at startup. |
| Liskov substitution | All six [BothRepositoriesReturnTheSameEffectiveQuote](../FareLang/FareLang.Tests/FareMatrixContractIntegrationTests.cs) cases passed with equivalent in-memory and SQLite data. Missing, draft-only and future-only data gave no effective fare. Scheduled prices took effect on their publication date. |
| Interface segregation | The rider quote, guide and route services consume [IFareMatrixReader](../FareLang/FareLang/Services/IFareMatrixRepository.cs). The admin service requires [IFareMatrixDraftRepository](../FareLang/FareLang/Services/IFareMatrixDraftRepository.cs). [SqlServerSetupTests](../FareLang/FareLang.Tests/SqlServerSetupTests.cs) verified the scoped registrations. |

The [OOP and SOLID integration fix](https://github.com/Lanceace5432/FareLang/commit/eb5245b27c27e827055a8b7e399679956bb1c1d7)
uses one asynchronous recording reader for invalid input and midpoint rounding.
All 18 passenger quote cases passed after integration. The [seven MVC NUnit cases](../FareLang/FareLang.Tests/AdminMvcNUnitTests.cs)
and [63 admin xUnit cases](../FareLang/FareLang.Tests/AdminAccessTests.cs)
passed against the shared test host. They cover field errors, authorization, anti-forgery
rejection, Post/Redirect/Get, replay of a signed-out cookie and removed account routes.

## Local SQL Server checks

Two fresh SQL Server Express databases used Windows authentication. The app's
`--check-database` output matched [the target query](verify-sql-server.sql) on each.
The [schema verification query](verify-sql-server-schema.sql) ran through `sqlcmd`
after both passes. Each database returned identical results on its two runs.

| Command | Migration rows | Versions | Rules | Publications | Reviewed stops |
| --- | ---: | ---: | ---: | ---: | ---: |
| `--schema-only` twice | 1 | 0 | 0 | 0 | 0 |
| `--migrate` twice | 1 | 1 | 2 | 0 | 0 |

The HTTPS profile used the sample database and a temporary administrator supplied
to the process. A Modern student quote at 7 km returned ₱24.25 regular and ₱19.25
discounted. Anonymous access redirected to login. A tokenless login returned HTTP 400.
A successful login redirected to `/Admin`.

An invalid draft returned HTTP 400 to a client without an HTML preference. Repeating
the request with `Accept: text/html` displayed the field error for `1.234` and left
the database at one version. Correcting the rate redirected to Manage. Two refreshes
kept the same draft revision. Replaying a stale create or edit returned HTTP 409.
The final counts were two versions, four rules and zero publications. Signing out
restored the login challenge. Both temporary databases were removed after verification.

The SQL Server checks used sample fares. [Source transfer #99](https://github.com/Lanceace5432/FareLang/issues/99)
and [verification with migrated records #100](https://github.com/Lanceace5432/FareLang/issues/100) track the import work.
