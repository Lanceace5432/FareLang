using System;
using System.Collections.Generic;
using FareLang.Services;
using Xunit;

namespace FareLang.Tests
{
    public class FareCalculationServiceTests
    {
        private static FareCalculationService CreateDefaultService()
        {
            return new FareCalculationService(
                new InMemoryFareMatrixRepository());
        }

        private static FareCalculationService CreateServiceWithRule(
            JeepneyType type,
            FareRule rule)
        {
            var version = new FareMatrixVersion(
                1,
                new DateOnly(2020, 1, 1),
                FareMatrixStatus.Published,
                "Test fare matrix",
                "Test rates only",
                new Dictionary<JeepneyType, FareRule>
                {
                    [type] = rule
                });

            return new FareCalculationService(
                new InMemoryFareMatrixRepository(
                    new[] { version }));
        }

        [Fact]
        public void Traditional_4Km_ReturnsBaseFare()
        {
            var service = CreateDefaultService();
            Assert.Equal(14.00m,
                service.CalculateRegularFare(JeepneyType.Traditional, 4));
        }

        [Fact]
        public void Traditional_8Km_ReturnsCorrectFare()
        {
            var service = CreateDefaultService();
            Assert.Equal(22.00m,
                service.CalculateRegularFare(JeepneyType.Traditional, 8));
        }

        [Fact]
        public void Modern_6Km_RoundsToNearestQuarterPeso()
        {
            var service = CreateDefaultService();
            Assert.Equal(21.75m,
                service.CalculateRegularFare(JeepneyType.Modern, 6));
        }

        [Fact]
        public void Modern_5Km_RoundsToNearestQuarterPeso()
        {
            var service = CreateDefaultService();
            Assert.Equal(19.50m,
                service.CalculateRegularFare(JeepneyType.Modern, 5));
        }

        [Fact]
        public void ZeroDistance_ThrowsOutOfRange()
        {
            var service = CreateDefaultService();
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.CalculateRegularFare(JeepneyType.Traditional, 0));
        }

        [Fact]
        public void DistanceAbove50Km_ThrowsOutOfRange()
        {
            var service = CreateDefaultService();
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.CalculateRegularFare(JeepneyType.Traditional, 51));
        }

        [Fact]
        public void RepositoryRuleChange_ChangesCalculatedFare()
        {
            var service = CreateServiceWithRule(
                JeepneyType.Modern, new FareRule(20.00m, 3.00m));

            Assert.Equal(26.00m,
                service.CalculateRegularFare(JeepneyType.Modern, 6));
        }

        [Fact]
        public void FareQuote_IncludesVersionAndEffectiveDate()
        {
            var service = CreateDefaultService();
            var quote = service.CalculateFareQuote(
                JeepneyType.Modern, 6, new DateOnly(2026, 11, 5));

            Assert.Equal(21.75m, quote.RegularFare);
            Assert.Equal(1, quote.FareMatrixVersion);
            Assert.Equal(new DateOnly(2026, 9, 28),
                quote.FareMatrixEffectiveDate);
        }

        [Fact]
        public void MissingPublishedMatrix_ThrowsFareMatrixUnavailable()
        {
            var service = new FareCalculationService(
                new InMemoryFareMatrixRepository(
                    Array.Empty<FareMatrixVersion>()));

            Assert.Throws<FareMatrixUnavailableException>(() =>
                service.CalculateFareQuote(
                    JeepneyType.Modern, 6, new DateOnly(2026, 11, 5)));
            Assert.Throws<FareMatrixUnavailableException>(() =>
                service.CalculateRegularFare(JeepneyType.Modern, 6));
        }

        [Fact]
        public void ZeroBaseFare_ThrowsInvalidFareRule()
        {
            var service = CreateServiceWithRule(
                JeepneyType.Traditional, new FareRule(0m, 2m));

            Assert.Throws<InvalidFareRuleException>(() =>
                service.CalculateRegularFare(JeepneyType.Traditional, 6));
        }

        [Fact]
        public void ZeroRatePerKm_ThrowsInvalidFareRule()
        {
            var service = CreateServiceWithRule(
                JeepneyType.Traditional, new FareRule(14m, 0m));

            Assert.Throws<InvalidFareRuleException>(() =>
                service.CalculateRegularFare(JeepneyType.Traditional, 6));
        }

        [Fact]
        public void DecimalWholeDistance_CalculatesCorrectly()
        {
            var service = CreateDefaultService();
            var result = service.CalculateFareQuote(
                JeepneyType.Modern, 6.0m, new DateOnly(2026, 11, 5));

            Assert.Equal(21.75m, result.RegularFare);
        }


        [Fact]
        public void Traditional_RegularFare_5Point5Km_CalculatesCorrectly()
        {
            var service = CreateDefaultService();

            var result = service.CalculateRegularFare(
                JeepneyType.Traditional, 5.5m);

            Assert.Equal(17.00m, result);
        }

        [Fact]
        public void Modern_FareQuote_5Point5Km_CalculatesCorrectly()
        {
            var service = CreateDefaultService();

            var result = service.CalculateFareQuote(
                JeepneyType.Modern, 5.5m, new DateOnly(2026, 11, 5));

            Assert.Equal(20.50m, result.RegularFare);
        }

        [Fact]
        public void Traditional_FareQuote_7Point25Km_CalculatesCorrectly()
        {
            var service = CreateDefaultService();

            var result = service.CalculateFareQuote(
                JeepneyType.Traditional, 7.25m, new DateOnly(2026, 11, 5));


            Assert.Equal(20.50m, result.RegularFare);
        }


        [Fact]
        public void DecimalDistanceOverLimit_IsRejected()
        {
            var service = CreateDefaultService();
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.CalculateFareQuote(
                    JeepneyType.Traditional, 50.5m,
                    new DateOnly(2026, 11, 5)));
        }

        public static TheoryData<decimal, decimal, decimal> VersionOneFares => new()
        {
            // Distance, Traditional, Modern
            { 1m,   14.00m,  17.00m },
            { 4m,   14.00m,  17.00m },
            { 4.5m, 15.00m,  18.25m },
            { 6m,   18.00m,  21.75m },
            { 7m,   20.00m,  24.25m },
            { 8m,   22.00m,  26.50m },
            { 50m, 106.00m, 127.50m }
        };

        [Theory]
        [MemberData(nameof(VersionOneFares))]
        public void VersionOne_QuotesBothJeepneyTypes(
            decimal distanceKm, decimal traditional, decimal modern)
        {
            var service = CreateDefaultService();
            var date = new DateOnly(2026, 9, 28);

            Assert.Equal(traditional, service.CalculateFareQuote(
                JeepneyType.Traditional, distanceKm, date).RegularFare);
            Assert.Equal(modern, service.CalculateFareQuote(
                JeepneyType.Modern, distanceKm, date).RegularFare);
        }

        [Fact]
        public void Preview_UsesProposedRuleWithoutPublishingOrReadingAMatrix()
        {
            var proposal = new FareRule(20m, 3m);

            decimal preview = FareCalculationService.CalculateFare(proposal, 6.5m);

            Assert.Equal(27.50m, preview);
            var service = CreateServiceWithRule(JeepneyType.Modern, proposal);
            Assert.Equal(preview, service.CalculateFareQuote(
                JeepneyType.Modern, 6.5m, new DateOnly(2026, 11, 5)).RegularFare);
        }

        [Fact]
        public void Preview_RoundsQuarterPesoMidpointsAwayFromZero()
        {
            var rule = new FareRule(10m, 1m);

            Assert.Equal(10.00m, FareCalculationService.CalculateFare(rule, 4.1249m));
            Assert.Equal(10.25m, FareCalculationService.CalculateFare(rule, 4.125m));
            Assert.Equal(10.25m, FareCalculationService.CalculateFare(rule, 4.1251m));
            Assert.Equal(10.50m, FareCalculationService.CalculateFare(rule, 4.375m));
        }

        [Fact]
        public void ProvisionalDiscount_AppliesBeforeQuarterPesoRounding()
        {
            var rule = new FareRule(17m, 2.40m);

            Assert.Equal(24.25m, FareCalculationService.CalculateFare(rule, 7m));
            // 24.20 x 0.80 = 19.36. Discounting 24.25 would give 19.50 after rounding.
            Assert.Equal(19.25m, FareCalculationService.CalculateFare(rule, 7m, 0.20m));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(20)]
        public void Preview_InvalidDiscountFraction_IsRejected(int discountRate)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                FareCalculationService.CalculateFare(new FareRule(17m, 2.40m), 7m, discountRate));
        }

        [Fact]
        public void InvalidDistances_AreRejectedByQuotesAndPreviews()
        {
            var service = new FareCalculationService(
                new InMemoryFareMatrixRepository(Array.Empty<FareMatrixVersion>()));
            var rule = new FareRule(14m, 2m);

            foreach (decimal distance in new[] { -1m, 0.999m, 50.001m })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    service.CalculateFareQuote(JeepneyType.Traditional, distance));
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    FareCalculationService.CalculateFare(rule, distance));
            }
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(99)]
        public void UndefinedJeepneyType_IsRejectedEvenWhenARuleExists(int value)
        {
            var type = (JeepneyType)value;
            var service = CreateServiceWithRule(type, new FareRule(14m, 2m));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.CalculateRegularFare(type, 6));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.CalculateFareQuote(type, 6m, new DateOnly(2026, 11, 5)));
        }

        [Theory]
        [InlineData(0, 2)]
        [InlineData(-1, 2)]
        [InlineData(14, 0)]
        [InlineData(14, -1)]
        public void InvalidRates_AreRejectedEvenWithinBaseDistance(int baseFare, int ratePerKm)
        {
            var rule = new FareRule(baseFare, ratePerKm);
            var service = CreateServiceWithRule(JeepneyType.Traditional, rule);

            Assert.Throws<InvalidFareRuleException>(() =>
                FareCalculationService.CalculateFare(rule, 1m));
            Assert.Throws<InvalidFareRuleException>(() =>
                service.CalculateFareQuote(JeepneyType.Traditional, 1m));
        }

        [Fact]
        public void Preview_MissingRule_ThrowsArgumentNull()
        {
            Assert.Throws<ArgumentNullException>(() =>
                FareCalculationService.CalculateFare(null!, 6m));
        }

        [Fact]
        public void Preview_RatesThatOverflowDecimal_AreInvalidRules()
        {
            Assert.Throws<InvalidFareRuleException>(() =>
                FareCalculationService.CalculateFare(new FareRule(decimal.MaxValue, 1m), 4m));
            Assert.Throws<InvalidFareRuleException>(() =>
                FareCalculationService.CalculateFare(new FareRule(14m, decimal.MaxValue), 6m));
        }

        [Fact]
        public void PublishedMatrixWithoutRequestedRule_ThrowsInvalidFareRule()
        {
            var service = CreateServiceWithRule(JeepneyType.Modern, new FareRule(17m, 2.40m));

            Assert.Throws<InvalidFareRuleException>(() =>
                service.CalculateRegularFare(JeepneyType.Traditional, 4));
            Assert.Throws<InvalidFareRuleException>(() =>
                service.CalculateFareQuote(JeepneyType.Traditional, 4m));
        }
    }
}
