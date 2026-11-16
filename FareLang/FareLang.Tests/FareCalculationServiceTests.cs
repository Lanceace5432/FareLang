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
        public void MissingPublishedMatrix_ThrowsInvalidOperation()
        {
            var service = new FareCalculationService(
                new InMemoryFareMatrixRepository(
                    Array.Empty<FareMatrixVersion>()));

            Assert.Throws<InvalidOperationException>(() =>
                service.CalculateFareQuote(
                    JeepneyType.Modern, 6, new DateOnly(2026, 11, 5)));
        }

        [Fact]
        public void ZeroBaseFare_ThrowsInvalidOperation()
        {
            var service = CreateServiceWithRule(
                JeepneyType.Traditional, new FareRule(0m, 2m));

            Assert.Throws<InvalidOperationException>(() =>
                service.CalculateRegularFare(JeepneyType.Traditional, 6));
        }

        [Fact]
        public void ZeroRatePerKm_ThrowsInvalidOperation()
        {
            var service = CreateServiceWithRule(
                JeepneyType.Traditional, new FareRule(14m, 0m));

            Assert.Throws<InvalidOperationException>(() =>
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
    }
}
