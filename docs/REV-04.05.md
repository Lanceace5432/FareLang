# Fare workflow tests

[REV-04.05 · #112](https://github.com/Lanceace5432/FareLang/issues/112) · [NUnit fixture](../FareLang/FareLang.Tests/FareWorkflowNUnitTests.cs) · [Earlier repository checks](REV-01.09.md)

The 15 cases exercise the async management service, EF Core repository and dated rider quotes. Each case opens a private SQLite database in memory and creates the fare schema through `ApplicationDbContext`. A fresh context reads the saved rows so EF tracking cannot mask a failed write. Closing the connection drops the test data.

## Reproduce

From the repository root, follow the [SDK setup](../README.md#build-from-a-clean-checkout) and run the focused fixture, then the solution.

```powershell
dotnet test FareLang/FareLang.slnx --filter "FullyQualifiedName~FareWorkflowNUnitTests"
dotnet test FareLang/FareLang.slnx --no-build
```

In Visual Studio Test Explorer, build the solution, search for `FareWorkflowNUnitTests` and run the 15 cases. The tests supply their own rates and clock. They need no application profile, credentials, SQL Server connection or sample seeding.

## What to check

The fixture starts with a synthetic version 1 effective 28 September 2026 without a publication audit. Version 2 starts on 1 January 2027. The management clock is fixed one second before that date in Manila. Rider calls pass an explicit trip date.

| Cases | Expected result |
|---|---|
| Save and competing create (2) | Read back both rates, effective date, source, note, author and revision. A second create fails without replacing the draft or appending rules. A draft cannot change a public quote. |
| Effective prices (5) | At 6 km the Modern fare changes from ₱21.75 to ₱26.00. On the first effective day, 3.9, 4.0 and 4.1 km cost ₱20.00, ₱20.00 and ₱20.25. |
| Passenger discounts (3) | At 7 km the regular amount rounds to ₱24.25. Student, Senior Citizen and PWD fares each use the unrounded ₱24.20 subtotal. The discounted ₱19.36 rounds to ₱19.25. |
| Missing rule (1) | A rider can still use the Modern rule after the change. A Traditional quote fails instead of borrowing an older rate. |
| Publication (3) | A confirmed publication produces one audit for the saved version. A retry conflicts. Missing confirmation or an incomplete draft leaves the revision intact and creates no audit. |
| Restore and edit (1) | Restoring version 1 creates editable draft 3. Editing it preserves both historical versions, the original audit gap, the new audit and version 2 pricing. |

## Teammate edge case

The [#127 fixture](../FareLang/FareLang.Tests/FareMatrixContractIntegrationTests.cs) schedules a Modern-only version and checks Modern prices. That leaves a question for a rider requesting Traditional on the same date. `MissingRuleInEffectiveVersionCannotFallBackToAnOlderFare` checks both sides of the change at 6 km. Traditional costs ₱18.00 on 31 December, then raises `InvalidFareRuleException` on 1 January while Modern costs ₱26.00. The separate incomplete-draft case verifies that the editor cannot publish such a partial matrix.

## Test results

On 18 December 2026, the fixture passed **15/15** and the complete .NET suite passed **293/293** on `revision` at `ad43eea` with this change. The 41 JavaScript checks also passed. A separate checkout of [PR #152](https://github.com/Lanceace5432/FareLang/pull/152) at `4fd5ef3` with the same fixture passed **35/35** cases across #100, #112 and #127. To repeat the combined check when both changes are present, run the following command.

```powershell
dotnet test FareLang/FareLang.slnx --filter "FullyQualifiedName~FareWorkflowNUnitTests|FullyQualifiedName~FareDraftCreationTests|FullyQualifiedName~FareMatrixContractIntegrationTests|FullyQualifiedName~FareQuoteNUnitTests"
```

Keep [#112](https://github.com/Lanceace5432/FareLang/issues/112) open for the integrated run after [#102](https://github.com/Lanceace5432/FareLang/issues/102) and [#108](https://github.com/Lanceace5432/FareLang/issues/108). Confirm discovery in Test Explorer and repeat publication and restore against the integrated code. The retry here is sequential. SQL Server concurrency, process restart and imported data verification need separate checks.

The tests stay independent of the [sample database](../README.md#prepare-a-sample-database) and the [transfer target](REV-02.02.md). Keep the fixture data local to the tests when the backend switches to the imported database.
