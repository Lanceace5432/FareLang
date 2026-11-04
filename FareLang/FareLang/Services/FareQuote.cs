namespace FareLang.Services
{
    public record FareQuote(
        decimal RegularFare,
        int FareMatrixVersion,
        DateOnly FareMatrixEffectiveDate
    );
}
