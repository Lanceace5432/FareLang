# Section IV. Object-oriented programming and SOLID in FareLang

A student requests a 7 km Modern jeepney quote. With the sample rates, the first
4 km cost ₱17.00 and the next 3 km cost ₱2.40 each. The subtotal is ₱24.20.
FareLang applies the 20% student discount to that subtotal, then rounds each
payable amount to the nearest ₱0.25. The rider sees **₱24.25 regular** and
**₱19.25 student**. Applying the discount to the displayed regular fare would
give ₱19.50 after rounding.

## Four OOP pillars

**Encapsulation.** In [FareCalculationService.cs][quote], the public
`FareCalculationService.CalculateFareQuoteAsync` calls the private
`ValidateQuote` before reading rates. A manual distance outside 1–50 km
stops the request before any lookup. For a valid request, the service selects
one rule for both amounts. Its private [`ComputeFare`][compute] controls the
order of discounting and rounding.

**Inheritance.** In [FareMatrixDraftModel.cs][amount], `FareAmountAttribute`
derives from `ValidationAttribute`. It inherits the formatting of error
messages with the field's display name and overrides `IsValid` to require
a positive decimal equal to its value rounded to two decimal places.
When an administrator enters 20.001 for the Modern base fare, the validation
error identifies that field and the saved draft keeps its original rate.

**Abstraction.** In [IFareMatrixRepository.cs][reader],
`IFareMatrixReader.GetVersionInEffectAsync` promises the latest published
matrix effective on the requested date, or `null` if none qualifies.
`FareMatrixRepository.GetVersionInEffectAsync` in [FareMatrixRepository.cs][ef]
handles the EF Core query, loads the rules and converts database rows to a
`FareMatrixVersion`. The calculator works with the returned version.

**Polymorphism.** The same `FareCalculationService.CalculateFareQuoteAsync`
call uses the EF Core reader in the backend and an in-memory reader in the
demo. The [default interface method][default] delegates the demo lookup to
`InMemoryFareMatrixRepository.GetVersionInEffect` in
[InMemoryFareMatrixRepository.cs][memory]. With equivalent version 1 data,
[the two calls][comparison] return identical quote records for the 7 km trip.

## SOLID principles in the quote workflow

1. **Single responsibility.** [`FareQuoteController.Calculate`][controller]
   binds the form, checks model errors and returns the view. The calculator
   prices the trip. The repository selects the published version and its rules.
2. **Open/closed.** A new source of published fares can implement
   `IFareMatrixReader` and register with the app. The async pricing algorithm
   stays the same. The [NUnit test repository][fake] supplies its own rates
   through this contract.
3. **Liskov substitution.** Either reader must select the same version for the
   same date and data. If only drafts or future publications exist, both return
   `null` and the service reports `FareMatrixUnavailableException`. When two
   publications have the same effective date, [both readers select the higher
   version number][tie].
4. **Interface segregation.** Rider services need only the effective-date
   lookup. [`IFareMatrixDraftRepository`][draft] adds the administrator's
   save, discard and publish operations. A demo reader can serve quotes without
   implementing those writes.
5. **Dependency inversion.** The controller asks for `IFareQuoteService`.
   The [calculator constructor][constructor] below accepts a reader interface.
   [Program.cs][registration] registers `FareCalculationService` for the quote
   contract and resolves the reader from the selected repository. The backend
   shares one EF repository per request.

```csharp
        public FareCalculationService(IFareMatrixReader repository)
        {
            _reader = repository ?? throw new ArgumentNullException(nameof(repository));
        }
```

## NUnit results

All **13 cases** in the two fixtures passed on the [tested revision][commit].
The quote fixture injects a test repository. The integration fixture creates
an isolated SQLite database for each case.

| Check | Observed result |
| --- | --- |
| [`StudentQuoteDiscountsUnroundedFare`][discount] | One lookup returned ₱24.25 regular and ₱19.25 student for 7 km. |
| [`QuoteAtFourKilometerBoundaryUsesInjectedRates`][boundary] | The fare was ₱17.00 at 3.9 and 4 km, then ₱17.25 at 4.1 km. |
| [`InvalidQuoteDistanceIsRejectedBeforeReadingTheRepository`][invalid] | Both 0.99 and 50.01 km raised an error with zero reads. |
| [`BothRepositoriesReturnTheSameEffectiveQuote`][equivalence] | Both readers agreed in six cases. Missing, draft-only and future-only data yielded no fare. The 6 km regular fare changed from ₱21.75 to ₱26.00 on the scheduled date. |
| [`SaveRejectsInvalidAmountAndKeepsStoredDraft`][save] | After the rejected edit, a fresh context read the original ₱20.00 rate, revision and change note. |

Run the checks from the repository root at the linked commit.

```powershell
dotnet test FareLang/FareLang.slnx --filter 'FullyQualifiedName~FareQuoteNUnitTests|FullyQualifiedName~FareMatrixContractIntegrationTests'
```

The SQLite cases verify repository behavior with controlled data. The team
tracks SQL Server checks with migrated records in [REV-02.05](https://github.com/Lanceace5432/FareLang/issues/100).

[commit]: https://github.com/Lanceace5432/FareLang/commit/75ed3925562e50b037172f81a270acc5214672b2
[quote]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Services/FareCalculationService.cs#L73-L124
[compute]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Services/FareCalculationService.cs#L153-L184
[amount]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Models/FareMatrixDraftModel.cs#L7-L47
[reader]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Services/IFareMatrixRepository.cs#L3-L11
[ef]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Services/FareMatrixRepository.cs#L116-L143
[default]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Services/IFareMatrixRepository.cs#L13-L22
[memory]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Services/InMemoryFareMatrixRepository.cs#L36-L46
[comparison]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/SqliteFareMatrixRepositoryTests.cs#L85-L115
[controller]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Controllers/FareQuoteController.cs#L9-L67
[fake]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/FareQuoteNUnitTests.cs#L60-L75
[tie]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/SqliteFareMatrixRepositoryTests.cs#L12-L83
[draft]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Services/IFareMatrixDraftRepository.cs#L9-L17
[constructor]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Services/FareCalculationService.cs#L25-L28
[registration]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang/Program.cs#L132-L155
[discount]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/FareQuoteNUnitTests.cs#L30-L44
[boundary]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/FareQuoteNUnitTests.cs#L11-L28
[invalid]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/FareQuoteNUnitTests.cs#L46-L58
[equivalence]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/FareMatrixContractIntegrationTests.cs#L51-L100
[save]: https://github.com/Lanceace5432/FareLang/blob/75ed3925562e50b037172f81a270acc5214672b2/FareLang/FareLang.Tests/FareMatrixContractIntegrationTests.cs#L102-L134
