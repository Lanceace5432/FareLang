using FareLang.Services;
using Xunit;

namespace FareLang.Tests
{
    public class PassengerFareQuoteTests
    {
        private static readonly DateOnly VersionOneDate = new(2026, 9, 28);

        public static TheoryData<JeepneyType, PassengerType, decimal, decimal, decimal>
            VersionOneQuotes => new()
        {
            // Jeepney, passenger, distance, regular fare, final fare
            { JeepneyType.Traditional, PassengerType.Regular,        1m,  14.00m,  14.00m },
            { JeepneyType.Traditional, PassengerType.Student,        4m,  14.00m,  11.25m },
            { JeepneyType.Traditional, PassengerType.SeniorCitizen, 4.5m, 15.00m,  12.00m },
            { JeepneyType.Traditional, PassengerType.Pwd,            8m,  22.00m,  17.50m },
            { JeepneyType.Traditional, PassengerType.Student,       50m, 106.00m,  84.75m },
            { JeepneyType.Modern,      PassengerType.Pwd,            1m,  17.00m,  13.50m },
            { JeepneyType.Modern,      PassengerType.SeniorCitizen,  4m,  17.00m,  13.50m },
            { JeepneyType.Modern,      PassengerType.Student,       4.5m, 18.25m,  14.50m },
            { JeepneyType.Modern,      PassengerType.Regular,        7m,  24.25m,  24.25m },
            { JeepneyType.Modern,      PassengerType.Student,        7m,  24.25m,  19.25m },
            { JeepneyType.Modern,      PassengerType.Pwd,           50m, 127.50m, 102.00m }
        };

        [Theory]
        [MemberData(nameof(VersionOneQuotes))]
        public void VersionOne_ReturnsPassengerBreakdown(
            JeepneyType type, PassengerType passenger, decimal distanceKm,
            decimal regularFare, decimal finalFare)
        {
            var service = new FareCalculationService(new InMemoryFareMatrixRepository());

            var quote = service.CalculateFareQuote(type, distanceKm, passenger, VersionOneDate);

            Assert.Equal(type, quote.JeepneyType);
            Assert.Equal(passenger, quote.PassengerType);
            Assert.Equal(distanceKm, quote.DistanceKm);
            Assert.Equal(regularFare, quote.RegularFare);
            Assert.Equal(passenger == PassengerType.Regular ? 0m : 20m, quote.DiscountPercentage);
            Assert.Equal(regularFare - finalFare, quote.DiscountAmount);
            Assert.Equal(finalFare, quote.FinalFare);
        }

        [Fact]
        public void DiscountedMidpoint_RoundsAwayFromZeroUsingOneEffectiveRule()
        {
            var effectiveDate = new DateOnly(2027, 1, 1);
            var quoteDate = new DateOnly(2027, 2, 15);
            var version = new FareMatrixVersion(
                3, effectiveDate, FareMatrixStatus.Published, "Test", "Updated rate",
                new Dictionary<JeepneyType, FareRule>
                {
                    [JeepneyType.Modern] = new FareRule(20m, 2.50m)
                });
            var repository = new RecordingRepository(version);
            var service = new FareCalculationService(repository);

            var quote = service.CalculateFareQuote(
                JeepneyType.Modern, 4.3125m, PassengerType.SeniorCitizen, quoteDate);

            Assert.Equal(quoteDate, Assert.Single(repository.LookupDates));
            Assert.Equal(3, quote.FareMatrixVersion);
            Assert.Equal(effectiveDate, quote.FareMatrixEffectiveDate);
            // The unrounded 20.78125 gives 16.625 after discount, exactly a midpoint.
            Assert.Equal(20.75m, quote.RegularFare);
            Assert.Equal(16.75m, quote.FinalFare);
            Assert.Equal(4.00m, quote.DiscountAmount);
        }

        [Theory]
        [InlineData(JeepneyType.Modern, 0, PassengerType.Student, "distanceKm")]
        [InlineData(JeepneyType.Modern, 51, PassengerType.Student, "distanceKm")]
        [InlineData((JeepneyType)99, 7, PassengerType.Student, "type")]
        [InlineData(JeepneyType.Modern, 7, (PassengerType)(-1), "passengerType")]
        [InlineData(JeepneyType.Modern, 7, (PassengerType)99, "passengerType")]
        public async Task InvalidQuote_IsRejectedBeforeMatrixLookup(
            JeepneyType type, int distanceKm, PassengerType passenger, string parameter)
        {
            var repository = new RecordingRepository();
            var service = new FareCalculationService(repository);

            var error = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                service.CalculateFareQuoteAsync(type, distanceKm, passenger));

            Assert.Equal(parameter, error.ParamName);
            Assert.Empty(repository.LookupDates);
        }

        [Fact]
        public void LegacyQuote_UsesRegularPassengerWithoutDiscount()
        {
            var service = new FareCalculationService(new InMemoryFareMatrixRepository());

            var quote = service.CalculateFareQuote(JeepneyType.Modern, 7, VersionOneDate);

            Assert.Equal(PassengerType.Regular, quote.PassengerType);
            Assert.Equal(0m, quote.DiscountPercentage);
            Assert.Equal(0m, quote.DiscountAmount);
            Assert.Equal(24.25m, quote.FinalFare);
            Assert.Equal(quote.RegularFare, quote.FinalFare);
        }

        private sealed class RecordingRepository(FareMatrixVersion? version = null) : IFareMatrixRepository
        {
            public List<DateOnly> LookupDates { get; } = new();

            public FareMatrixVersion? GetVersionInEffect(DateOnly date)
            {
                LookupDates.Add(date);
                return version;
            }

            public FareRule? GetRule(JeepneyType type) =>
                throw new InvalidOperationException("Use the rule from the selected matrix.");
        }
    }
}
