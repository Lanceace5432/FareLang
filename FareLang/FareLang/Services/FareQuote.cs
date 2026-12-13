namespace FareLang.Services
{
    public record FareQuote(
        decimal RegularFare,
        int FareMatrixVersion,
        DateOnly FareMatrixEffectiveDate
    )
    {
        public JeepneyType JeepneyType { get; init; }
        public PassengerType PassengerType { get; init; }
        public decimal DistanceKm { get; init; }
        public decimal DiscountPercentage { get; init; }
        public decimal FinalFare { get; init; } = RegularFare;
        public decimal DiscountAmount => RegularFare - FinalFare;
    }
}
