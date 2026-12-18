
using System;

namespace FareLang.Services
{
    public enum JeepneyType
    {
        Traditional,
        Modern
    }

    public interface IFareQuoteService
    {
        Task<FareQuote> CalculateFareQuoteAsync(JeepneyType type, decimal distanceKm, PassengerType passengerType);
    }

    public class FareCalculationService : IFareQuoteService
    {
        public const decimal BaseDistanceKm = 4m;
        private const decimal RoundingIncrement = 0.25m;
        public const decimal PassengerDiscountRate = 0.20m;

        private readonly IFareMatrixReader _reader;

        public FareCalculationService(IFareMatrixReader repository)
        {
            _reader = repository ?? throw new ArgumentNullException(nameof(repository));
        }

        public decimal CalculateRegularFare(JeepneyType type, int distanceKm)
        {
            return CalculateRegularFare(type, (decimal)distanceKm);
        }

        public decimal CalculateRegularFare(JeepneyType type, decimal distanceKm)
        {
            return CalculateFareQuote(type, distanceKm).RegularFare;
        }

        public FareQuote CalculateFareQuote(JeepneyType type, decimal distanceKm)
        {
            return CalculateFareQuote(type, distanceKm, PassengerType.Regular);
        }

        public FareQuote CalculateFareQuote(
            JeepneyType type, decimal distanceKm, PassengerType passengerType)
        {
            DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
            return CalculateFareQuote(type, distanceKm, passengerType, today);
        }

        public FareQuote CalculateFareQuote(JeepneyType type, int distanceKm, DateOnly date)
        {
            return CalculateFareQuote(type, (decimal)distanceKm, date);
        }

        public FareQuote CalculateFareQuote(JeepneyType type, decimal distanceKm, DateOnly date)
        {
            return CalculateFareQuote(type, distanceKm, PassengerType.Regular, date);
        }

        public FareQuote CalculateFareQuote(
            JeepneyType type, decimal distanceKm, PassengerType passengerType, DateOnly date)
        {
            var discount = ValidateQuote(type, distanceKm, passengerType);
            // The legacy quote overloads require a provider with a synchronous read.
            if (_reader is not IFareMatrixRepository repository)
                throw new NotSupportedException("Use CalculateFareQuoteAsync with an asynchronous fare matrix reader.");
            var version = repository.GetVersionInEffect(date);
            return Price(version, type, distanceKm, passengerType, discount);
        }

        public Task<FareQuote> CalculateFareQuoteAsync(
            JeepneyType type, decimal distanceKm, PassengerType passengerType) =>
            CalculateFareQuoteAsync(type, distanceKm, passengerType, DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8)));

        public async Task<FareQuote> CalculateFareQuoteAsync(
            JeepneyType type, decimal distanceKm, PassengerType passengerType, DateOnly date)
        {
            var discount = ValidateQuote(type, distanceKm, passengerType);
            var version = await _reader.GetVersionInEffectAsync(date);
            return Price(version, type, distanceKm, passengerType, discount);
        }

        private static decimal ValidateQuote(JeepneyType type, decimal distanceKm, PassengerType passengerType)
        {
            if (!Enum.IsDefined(type))
                throw new ArgumentOutOfRangeException(nameof(type), "Invalid jeepney type.");

            ValidateDistance(distanceKm);

            return passengerType switch
            {
                PassengerType.Regular => 0m,
                PassengerType.Student or PassengerType.SeniorCitizen or PassengerType.Pwd
                    => PassengerDiscountRate,
                _ => throw new ArgumentOutOfRangeException(
                    nameof(passengerType), "Invalid passenger type.")
            };
        }

        private static FareQuote Price(FareMatrixVersion? version, JeepneyType type, decimal distanceKm,
            PassengerType passengerType, decimal discountRate)
        {
            if (version is null) throw new FareMatrixUnavailableException();

            if (!version.Rules.TryGetValue(type, out FareRule? rule) || rule == null)
                throw new InvalidFareRuleException();

            // Price both amounts from the same rule so the discount precedes rounding.
            decimal regularFare = CalculateFare(rule, distanceKm);
            decimal finalFare = discountRate == 0m
                ? regularFare
                : CalculateFare(rule, distanceKm, discountRate);

            return new FareQuote(regularFare, version.VersionNumber, version.EffectiveDate)
            {
                JeepneyType = type,
                PassengerType = passengerType,
                DistanceKm = distanceKm,
                DiscountPercentage = discountRate * 100m,
                FinalFare = finalFare
            };
        }

        /// <summary>
        /// Calculates a fare from a supplied rule without reading or publishing a matrix.
        /// The optional discount is a fraction of the unrounded fare (0 to 1).
        /// </summary>
        public static decimal CalculateFare(
            FareRule rule, decimal distanceKm, decimal discountRate = 0m)
        {
            ArgumentNullException.ThrowIfNull(rule);
            ValidateDistance(distanceKm);

            if (discountRate < 0m || discountRate > 1m)
                throw new ArgumentOutOfRangeException(nameof(discountRate));

            return ComputeFare(rule, distanceKm, discountRate);
        }

        // The minimum covers the first four kilometers, including short rides.
        // Only the pricing input uses the first row. Keep the actual trip distance.
        public static decimal CalculateRouteFare(
            FareRule rule, decimal distanceKm, decimal discountRate = 0m)
        {
            if (distanceKm <= 0m)
                throw new ArgumentOutOfRangeException(nameof(distanceKm));

            return CalculateFare(rule, Math.Max(1m, distanceKm), discountRate);
        }

        private static void ValidateDistance(decimal distanceKm)
        {
            if (distanceKm < 1m || distanceKm > 50m)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(distanceKm),
                    "Distance must be between 1 and 50 km.");
            }
        }

        private static decimal ComputeFare(
            FareRule rule, decimal distanceKm, decimal discountRate)
        {
            if (rule.BaseFare <= 0m || rule.RatePerKm <= 0m)
                throw new InvalidFareRuleException();

            try
            {
                decimal extraKm = Math.Max(0m, distanceKm - BaseDistanceKm);
                decimal subtotal = rule.BaseFare + extraKm * rule.RatePerKm;
                decimal totalFare = subtotal * (1m - discountRate);

                return Math.Round(
                    totalFare / RoundingIncrement,
                    0,
                    MidpointRounding.AwayFromZero) * RoundingIncrement;
            }
            catch (OverflowException ex)
            {
                throw new InvalidFareRuleException(ex);
            }
        }
    }
}

