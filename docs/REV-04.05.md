# Fare workflow tests

[REV-04.05 · #112](https://github.com/Lanceace5432/FareLang/issues/112) · [NUnit fixture](../FareLang/FareLang.Tests/FareWorkflowNUnitTests.cs) · [Earlier repository checks](REV-01.09.md)

The 15 cases exercise the async management service, EF Core repository and dated rider quotes. Each case opens a private SQLite database in memory and creates the fare schema through `ApplicationDbContext`. A fresh context reads the saved rows so EF tracking cannot mask a failed write. Closing the connection drops the test data.

## Reproduce

From the repository root, follow the [SDK setup](../README.md#build-from-a-clean-checkout) and run the focused fixture, then the solution.

```powershell
dotnet test FareLang/FareLang.slnx --filter "FullyQualifiedName~FareWorkflowNUnitTests"
dotnet test FareLang/FareLang.slnx --no-build
```

Build the solution and open **Test → Test Explorer** in Visual Studio. Clear any active filters, search for `FareWorkflowNUnitTests`, right-click the group and select **Run**. The tests supply their own rates and clock. They need no application profile, credentials, SQL Server connection or sample seeding.

## What to check

The fixture starts with a synthetic version 1 effective 28 September 2026 without a publication audit. Version 2 starts on 1 January 2027. The management clock is fixed one second before that date in Manila. Rider calls pass an explicit trip date.

| Cases | Expected result |
|---|---|
| Save and competing create (2) | Read back both vehicle rules, effective date, source, note, author and revision. A second create proposes four different amounts. After the conflict, both original base fares and both per-kilometre rates remain intact. No rules are added. A draft cannot change a public quote. |
| Effective prices (5) | At 6 km the Modern fare changes from ₱21.75 to ₱26.00. On the first effective day, 3.9, 4.0 and 4.1 km cost ₱20.00, ₱20.00 and ₱20.25. |
| Passenger discounts (3) | At 7 km the regular amount rounds to ₱24.25. Student, Senior Citizen and PWD fares each use the unrounded ₱24.20 subtotal. The discounted ₱19.36 rounds to ₱19.25. |
| Missing rule (1) | A rider can still use the Modern rule after the change. A Traditional quote fails instead of borrowing an older rate. |
| Publication (3) | A confirmed publication produces one audit for the saved version. A retry conflicts. Missing confirmation or an incomplete draft leaves the revision intact and creates no audit. |
| Restore and edit (1) | Restoring version 1 creates editable draft 3. Editing it preserves both historical versions, the original audit gap, the new audit and version 2 pricing. |

## Teammate edge case

The [#127 fixture](../FareLang/FareLang.Tests/FareMatrixContractIntegrationTests.cs) schedules a Modern-only version and checks Modern prices. That leaves a question for a rider requesting Traditional on the same date. `MissingRuleInEffectiveVersionCannotFallBackToAnOlderFare` checks both sides of the change at 6 km. Traditional costs ₱18.00 on 31 December, then raises `InvalidFareRuleException` on 1 January while Modern costs ₱26.00. The separate incomplete-draft case verifies that the editor cannot publish such a partial matrix.

## Visual Studio Test Explorer

On 18 December 2026, Test Explorer discovered 293 tests on the PR branch. Filtering by `FareWorkflowNUnitTests` selected 15 cases. **All 15 passed, with 0 failed and 0 skipped.** The other 278 tests were outside the filter.

[![Test Explorer shows all 15 FareWorkflowNUnitTests passing](screenshots/REV-04.05/test-explorer.png)](screenshots/REV-04.05/test-explorer.png)

## Test results

In separate command-line runs, `dotnet test` and the Visual Studio VSTest console both passed the same 15 cases on [`cd1af70`](https://github.com/Lanceace5432/FareLang/commit/cd1af7061fc11f726214903f34a6bd68b35d7de6). The full .NET suite passed **293/293** and the JavaScript suite passed **41/41**.

An isolated copy of `revision` at `067b068` with [PR #152](https://github.com/Lanceace5432/FareLang/pull/152) at `de441fa` and this fixture passed **36/36** cases across #100, #112 and #127, including the stale editor form. To repeat the combined check when both changes are present, run the following command.

```powershell
dotnet test FareLang/FareLang.slnx --filter "FullyQualifiedName~FareWorkflowNUnitTests|FullyQualifiedName~FareDraftCreationTests|FullyQualifiedName~DraftEditorConcurrencyTests|FullyQualifiedName~FareMatrixContractIntegrationTests|FullyQualifiedName~FareQuoteNUnitTests"
```

## Remaining integration checks

Keep [#112](https://github.com/Lanceace5432/FareLang/issues/112) open for [#102](https://github.com/Lanceace5432/FareLang/issues/102) and [#108](https://github.com/Lanceace5432/FareLang/issues/108). Repeat discovery on the integrated branch. The SQLite retry is sequential. Verify publication and restore on SQL Server, including stale and duplicate requests, atomic audit writes and persistence after restart.

The tests stay independent of the [sample database](../README.md#prepare-a-sample-database) and the [transfer target](REV-02.02.md). Keep the fixture data local to the tests when the backend switches to the imported database.
