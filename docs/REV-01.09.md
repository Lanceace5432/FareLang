# REV-01.09 NUnit verification

[GitHub issue #127](https://github.com/Lanceace5432/FareLang/issues/127) tracks this evidence for the QA pass (#115) and OOP and SOLID review (#116).

## Run the checks

From the repository root, run the whole solution or filter to the REV-01.09 fixtures.

```powershell
dotnet test FareLang/FareLang.slnx
dotnet test FareLang/FareLang.slnx --filter 'FullyQualifiedName~FareQuoteNUnitTests|FullyQualifiedName~FareMatrixContractIntegrationTests'
```

The complete CLI run passed **260 of 260 tests**. The filtered CLI run passed **13 of 13 NUnit cases**. NUnit and the existing xUnit suite run together through the solution's test SDK.

## What the checks verify

| NUnit check | Observed behavior |
| --- | --- |
| [`QuoteAtFourKilometerBoundaryUsesInjectedRates`](../FareLang/FareLang.Tests/FareQuoteNUnitTests.cs) | The same `IFareQuoteService` call uses a constructor-injected test repository. A modern regular fare is ₱17.00 at 3.9 and 4.0 km and ₱17.25 at 4.1 km. The result carries the injected publication number and effective date. |
| [`StudentQuoteDiscountsUnroundedFare`](../FareLang/FareLang.Tests/FareQuoteNUnitTests.cs) | At 7 km, the service rounds the regular fare to ₱24.25 and applies the 20% student discount to the ₱24.20 subtotal before rounding the student fare to ₱19.25. |
| [`InvalidQuoteDistanceIsRejectedBeforeReadingTheRepository`](../FareLang/FareLang.Tests/FareQuoteNUnitTests.cs) | Requests for 0.99 km and 50.01 km throw a distance validation error without reading the repository. |
| [`BothRepositoriesReturnTheSameEffectiveQuote`](../FareLang/FareLang.Tests/FareMatrixContractIntegrationTests.cs) | Six fixed-date cases compare the async effective-version read and the dated quote across the in-memory repository and EF Core on SQLite. Empty, draft-only and future-only data produce the same unavailable result. With published data, both return matching quotes at the start date, while a draft and future publication coexist, and on the date the scheduled publication takes effect. |
| [`SaveRejectsInvalidAmountAndKeepsStoredDraft`](../FareLang/FareLang.Tests/FareMatrixContractIntegrationTests.cs) | The production `FareAmountAttribute` rejects a three-decimal edit through `FareMatrixService.SaveAsync`. A fresh EF context finds the same draft revision, note and fare. |

The `Integration` category uses a fresh SQLite in-memory database per case. The quote fixture uses a test implementation of `IFareMatrixRepository` and needs no database. Both fixtures use test data and require no credentials.

## Visual Studio Test Explorer

Open `FareLang/FareLang.slnx` and select **Test > Test Explorer > Run All Tests**. Visual Studio 2026 reported **260 passed, 0 failed and 0 skipped**. The screenshot captures only the Test Explorer pane.

The first run displayed an extra discovery entry for the parameterized effective-date check. Using `SetArgDisplayNames` preserved the test method name in discovery. The CLI and Test Explorer reruns agreed on all 260 results. [NUnit adapter settings](https://docs.nunit.org/articles/vs-test-adapter/Tips-And-Tricks.html)

![Visual Studio Test Explorer shows 260 passed, zero failed and zero skipped](screenshots/REV-01.09/test-explorer.png)
