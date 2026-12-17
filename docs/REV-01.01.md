# MVC request flow for [REV-01.01](https://github.com/Lanceace5432/FareLang/issues/92)

## Passenger quote

The FareQuote/Index form posts vehicle type, passenger type and distance to
FareQuoteController.Calculate. MVC binds FareQuotePageModel. The controller
checks binding errors and calls IFareQuoteService. FareCalculationService
reads one effective version through IFareMatrixRepository.GetVersionInEffectAsync
for the Manila date and applies the passenger discount before rounding.
The Index view renders the returned quote or field errors.

## Matrix edit

AdminFareMatrixController.Manage requests a FareMatrixDraftModel from
FareMatrixService.GetManagementAsync. The service loads the published rules
and draft and suggests a date for a new draft. Manage.cshtml posts to Preview
or Save. Both paths validate against the stored revision. Preview calculates
rows in memory. Save passes the authenticated creator and validated draft
to IFareMatrixDraftRepository.SaveDraftAsync and redirects to Manage on success.
Publishing is a separate action. History.cshtml receives a FareMatrixHistoryModel
with the editor, Manila date and publication records.

## Repository wiring

Both repository contracts inherit IFareMatrixReader. The backend uses
FareMatrixRepository for EF reads and draft writes. The frontend supplies
InMemoryFareMatrixRepository for published reads only. FareGuideService
uses the reader to build the public and admin guide rows.

## Reproduce from the repository root

~~~powershell
dotnet test FareLang/FareLang.Tests --filter "FullyQualifiedName~FareQuoteControllerTests.ValidInput_ReturnsCorrectFare|FullyQualifiedName~FareMatrixDraftTests|FullyQualifiedName~FareGuideAuditTests"
~~~

The quote test injects InMemoryFareMatrixRepository directly and requires no
database. It checks that a regular 6 km modern jeepney ride costs PHP 21.75
under version 1.
