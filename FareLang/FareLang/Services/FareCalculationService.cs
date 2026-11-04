namespace FareLang.Services
{
    public enum JeepneyType
    {
        Traditional,
        Modern
    }
    public class FareCalculationService
    {
        private readonly IFareMatrixRepository _repository;

        public FareCalculationService(
            IFareMatrixRepository repository)

        {
            _repository = repository
                ?? throw new ArgumentNullException(nameof(repository));
        }
        public decimal CalculateRegularFare(
            JeepneyType type,
            int distanceKm)
        {
            if (distanceKm < 1 || distanceKm > 50)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(distanceKm),
                    "Distance must be between 1 and 50 km.");
            }

            FareRule rule = _repository.GetRule(type)
                ?? throw new InvalidOperationException(
                    "No fare rule available for the selected jeepney type.");

            decimal extraKm = Math.Max(0, distanceKm - 4);

            decimal totalFare =
                rule.BaseFare + (extraKm * rule.RatePerKm);

            decimal roundedFare =
                Math.Round(
                    totalFare / 0.25m,
                    0,
                    MidpointRounding.AwayFromZero
                ) * 0.25m;

            return roundedFare;
        }
    }
}
