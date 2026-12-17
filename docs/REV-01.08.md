# REV-01.08 SOLID review

This walkthrough records the changes for [issue #126](https://github.com/Lanceace5432/FareLang/issues/126)
and the final review in [issue #116](https://github.com/Lanceace5432/FareLang/issues/116).
It builds on the [REV-01.01 MVC walkthrough](REV-01.01.md).

## Single responsibility

- [FareQuoteController](../FareLang/FareLang/Controllers/FareQuoteController.cs)
  binds the form and maps errors to the view. [FareCalculationService](../FareLang/FareLang/Services/FareCalculationService.cs)
  validates the request, reads one effective version for the Manila date and
  calculates both fares from its rule. The first 4 km use the base fare. The
  passenger discount applies to the unrounded subtotal, and the final amount
  rounds to the nearest PHP 0.25 with midpoint ties away from zero.
- [RoutesController](../FareLang/FareLang/Controllers/RoutesController.cs) maps
  the [RouteSnapshotService](../FareLang/FareLang/Services/RouteSnapshotService.cs)
  result to a snapshot, HTTP 204 for the same fare version or HTTP 503 for
  unavailable data. The service checks the version and assembles the snapshot
  from reviewed route data when the version differs.
- [AdminFareMatrixController](../FareLang/FareLang/Controllers/AdminFareMatrixController.cs)
  handles form validation, administrator identity, redirects and HTTP 409.
  [FareMatrixService](../FareLang/FareLang/Services/FareMatrixService.cs) applies
  the draft rules, including revision and effective-date checks, and calculates
  previews. [FareMatrixRepository](../FareLang/FareLang/Services/FareMatrixRepository.cs)
  saves the rates and publication records, and translates EF write conflicts
  to the same draft conflict the service reports for stale form revisions.

## Open/closed

A new published fare source can implement
[`IFareMatrixReader.GetVersionInEffectAsync`](../FareLang/FareLang/Services/IFareMatrixRepository.cs)
and be selected through dependency injection. The quote, guide and route
services use the same pricing algorithm with that source.
[`DiscountedMidpoint_RoundsAwayFromZeroUsingOneEffectiveRule`](../FareLang/FareLang.Tests/PassengerFareQuoteTests.cs)
demonstrates this with a reader that implements only that method. A 4.3125 km
modern jeepney quote with a synthetic rule gives PHP 20.75 regular and
PHP 16.75 discounted. The test verifies that the service reads one version.

## Liskov substitution

`IFareMatrixReader` returns the published matrix with the latest effective date
on or before the requested date, breaking same-date ties by highest version
number. Empty, draft-only and future-only data return `null`, which the quote
service reports as an unavailable matrix. Both the
[in-memory reader](../FareLang/FareLang/Services/InMemoryFareMatrixRepository.cs)
and the EF reader use that contract. EF includes the rules in an asynchronous,
untracked read. [`EffectiveReaderMatchesInMemory`](../FareLang/FareLang.Tests/SqliteFareMatrixRepositoryTests.cs)
runs the same assertions through both providers, including effective-date and
same-date tie handling.

## Interface segregation and dependency inversion

The rider quote, guide and route services take `IFareMatrixReader` through their
constructors. The rider guide controller uses `IFareGuideService`, and the
administrator controller uses `IAdminFareGuideService` and
`IFareMatrixManagementService`. `FareMatrixService` uses
[`IFareMatrixDraftRepository`](../FareLang/FareLang/Services/IFareMatrixDraftRepository.cs)
for the administrator workflow. [Program.cs](../FareLang/FareLang/Program.cs)
wires the reader and draft contracts to one EF repository per backend request.
The frontend profile uses the demo reader and has no draft repository.
[`SqlServerSetupTests`](../FareLang/FareLang.Tests/SqlServerSetupTests.cs)
verifies the scopes and registrations without opening the SQL Server connection.

The async reads and writes use the scoped context from
[`SqlServerSetup`](../FareLang/FareLang/Data/SqlServerSetup.cs)
in [#96](https://github.com/Lanceace5432/FareLang/issues/96).
Production-provider draft and route persistence with the migrated data is
tracked in [#100](https://github.com/Lanceace5432/FareLang/issues/100).

## Reproduce from the repository root

```powershell
dotnet test FareLang/FareLang.slnx
dotnet test FareLang/FareLang.slnx --filter "FullyQualifiedName~EffectiveReaderMatchesInMemory|FullyQualifiedName~PassengerFareQuoteTests|FullyQualifiedName~FareMatrixDraftTests|FullyQualifiedName~RouteSnapshotTests|FullyQualifiedName~SqlServerSetupTests|FullyQualifiedName~FrontendTests"
node --test FareLang/FareLang.Tests/*.test.mjs scripts/*.test.mjs
```

The repository equivalence check uses an isolated SQLite database. The
NUnit and Visual Studio Test Explorer evidence is tracked in
[#127](https://github.com/Lanceace5432/FareLang/issues/127).
