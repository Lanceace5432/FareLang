# Four OOP pillars in FareLang

The rider quote and administrator fare matrix provide the examples for
[REV-01.07](https://github.com/Lanceace5432/FareLang/issues/125). Use these examples in
[Section IV](https://github.com/Lanceace5432/FareLang/issues/128) and the
[final review](https://github.com/Lanceace5432/FareLang/issues/116).

## Encapsulation

`FareCalculationService.CalculateFareQuoteAsync` validates the jeepney type, the
1–50 km distance and the passenger type before it asks for a fare matrix. The
service keeps `ValidateQuote`, `ValidateDistance` and `ComputeFare` private. It
applies the discount to the unrounded amount and rounds to the nearest ₱0.25.
Callers supply ride details and receive a `FareQuote` with the breakdown.
[Service code](../FareLang/FareLang/Services/FareCalculationService.cs#L77)

`InvalidQuote_IsRejectedBeforeMatrixLookup` calls the public method with invalid
values, checks the parameter named by `ArgumentOutOfRangeException` and verifies
that the repository received no lookup. A 0 km request, for example, reports
`distanceKm`. [Test code](../FareLang/FareLang.Tests/PassengerFareQuoteTests.cs#L72)

## Inheritance

`FareAmountAttribute` derives from `System.ComponentModel.DataAnnotations.ValidationAttribute`.
It inherits the Data Annotations validation and error-message formatting behavior.
Its constructor supplies a message template, and its override of `IsValid(object?)`
accepts only a positive decimal whose value is unchanged when rounded to two
decimal places. `FareMatrixDraftModel` applies the attribute to all four fare fields.
[Model and attribute](../FareLang/FareLang/Models/FareMatrixDraftModel.cs#L7)

`BrowserDraftCanBeCorrectedAndRefreshedWithoutAnotherSave` submits `1.234` for
the modern base fare. MVC displays the inherited message with the field's display
name, and no draft is saved. The corrected amount of `20` saves successfully.
[Test code](https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/AdminAccessTests.cs#L457)

## Abstraction

The `FareCalculationService` constructor takes `IFareMatrixReader`. The async quote calls `GetVersionInEffectAsync(DateOnly)` and receives a `FareMatrixVersion` or `null`. The service
uses the returned rules to price the trip. `FareMatrixRepository` handles the EF
query, including loading related rows, selecting the latest publication effective
on the requested date and mapping database entities to fare rules.
[Repository contract](../FareLang/FareLang/Services/IFareMatrixRepository.cs#L3) ·
[Service constructor](../FareLang/FareLang/Services/FareCalculationService.cs#L25) ·
[EF query and mapping](https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Services/FareMatrixRepository.cs#L119)

## Polymorphism

`FareQuoteController.Calculate` calls `IFareQuoteService.CalculateFareQuoteAsync`.
The app wires the same `FareCalculationService` to `FareMatrixRepository` in the
backend and `InMemoryFareMatrixRepository` in the frontend demo. The EF implementation
executes the query asynchronously. The in-memory implementation filters its list in
`GetVersionInEffect`, which the interface's default async member calls.
[Controller](../FareLang/FareLang/Controllers/FareQuoteController.cs#L27) ·
[Registrations](../FareLang/FareLang/Program.cs#L134) ·
[In-memory lookup](../FareLang/FareLang/Services/InMemoryFareMatrixRepository.cs#L36)

`RiderQuote_IsIdenticalWithEfCoreAndInMemoryRepositories` runs the same async
quote method with each repository on equivalent published version 1 data. EF
Core uses an isolated SQLite database. Both complete quote records match for a
7 km modern jeepney trip with a student passenger. The regular fare is ₱24.25,
the student fare is ₱19.25 and version 1 took effect on September 28, 2026.
[Integration test](../FareLang/FareLang.Tests/SqliteFareMatrixRepositoryTests.cs#L87)

## Reproduce

Run these checks from the repository root. They use the existing xUnit test project
and require no local SQL Server or credentials.

```powershell
dotnet test FareLang/FareLang.slnx --filter 'FullyQualifiedName~InvalidQuote_IsRejectedBeforeMatrixLookup|FullyQualifiedName~BrowserDraftCanBeCorrectedAndRefreshedWithoutAnotherSave|FullyQualifiedName~RiderQuote_IsIdenticalWithEfCoreAndInMemoryRepositories'
```
