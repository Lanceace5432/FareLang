
using System;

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

        public FareCalculationService(IFareMatrixRepository repository)
        {
            _repository = repository
                ?? throw new ArgumentNullException(nameof(repository));
        }

        public decimal CalculateRegularFare(JeepneyType type, int distanceKm)
        {
            ValidateDistance(distanceKm);

            FareRule rule = _repository.GetRule(type)
                ?? throw new InvalidOperationException("No applicable fare rule found.");

            return ComputeFare(rule, distanceKm);
        }

        public decimal CalculateRegularFare(JeepneyType type, decimal distanceKm)
        {
            int wholeKm = RequireWholeKilometers(distanceKm);
            return CalculateRegularFare(type, wholeKm);
        }

        public FareQuote CalculateFareQuote(JeepneyType type, int distanceKm, DateOnly date)
        {
            ValidateDistance(distanceKm);

            FareMatrixVersion version = _repository.GetVersionInEffect(date)
                ?? throw new InvalidOperationException("No published fare matrix in effect.");

            if (!version.Rules.TryGetValue(type, out FareRule? rule))
            {
                throw new InvalidOperationException("No fare rule for this jeepney type.");
            }

            decimal fare = ComputeFare(rule, distanceKm);
            return new FareQuote(fare, version.VersionNumber, version.EffectiveDate);
        }

        public FareQuote CalculateFareQuote(JeepneyType type, decimal distanceKm, DateOnly date)
        {
            int wholeKm = RequireWholeKilometers(distanceKm);
            return CalculateFareQuote(type, wholeKm, date);
        }

        private static void ValidateDistance(int distanceKm)
        {
            if (distanceKm < 1 || distanceKm > 50)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(distanceKm), "Distance must be between 1 and 50 km.");
            }
        }

        private static int RequireWholeKilometers(decimal distanceKm)
        {
            if (distanceKm < 1m || distanceKm > 50m)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(distanceKm), "Distance must be between 1 and 50 km.");
            }

            if (distanceKm != decimal.Truncate(distanceKm))
            {
                throw new ArgumentException(
                    "Fractional distances are not supported yet.", nameof(distanceKm));
            }

            return (int)distanceKm;
        }

        private static decimal ComputeFare(FareRule rule, int distanceKm)
        {
            if (rule.BaseFare <= 0m || rule.RatePerKm <= 0m)
            {
                throw new InvalidOperationException("Fare matrix contains invalid rates.");
            }

            decimal extraKm = Math.Max(0, distanceKm - 4);
            decimal totalFare = rule.BaseFare + (extraKm * rule.RatePerKm);

            return Math.Round(totalFare / 0.25m, 0,
                MidpointRounding.AwayFromZero) * 0.25m;
        }
    }
}

