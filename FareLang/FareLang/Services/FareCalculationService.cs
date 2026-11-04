namespace FareLang.Services
{
    public enum JeepneyType
    {
        Traditional,
        Modern
    }
    public class FareCalculationService
    {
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

            decimal baseFare;
            decimal ratePerKm;

            if (type == JeepneyType.Traditional)
            {
                baseFare = 14.00m;
                ratePerKm = 2.00m;
            }
            else if (type == JeepneyType.Modern)
            {
                baseFare = 17.00m;
                ratePerKm = 2.40m;
            }
            else 
            {
                throw new ArithmeticException(
                    "Invalid jeepney type.");
            }

            decimal extraKm = Math.Max(0, distanceKm - 4);

            decimal totalFare =
                baseFare + (extraKm * ratePerKm);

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
