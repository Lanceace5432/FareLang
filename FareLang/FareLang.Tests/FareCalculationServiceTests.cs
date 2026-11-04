
using FareLang.Services;
using Xunit;

namespace FareLang.Tests
{
    public class FareCalculationServiceTests
    {
        [Fact]
        public void Traditional_First4Km_ReturnsBaseFare()
        {
            var repository = new InMemoryFareMatrixRepository();
            var service = new FareCalculationService(repository);

            decimal result = service.CalculateRegularFare(
                JeepneyType.Traditional, 4);

            Assert.Equal(14.00m, result);
        }

        [Fact]
        public void Traditional_8Km_ReturnsCorrectFare()
        {
            var repository = new InMemoryFareMatrixRepository();
            var service = new FareCalculationService(repository);

            decimal result = service.CalculateRegularFare(
                JeepneyType.Traditional, 8);

            Assert.Equal(22.00m, result);
        }

        [Fact]
        public void Modern_6Km_ReturnsRoundedFare()
        {
            var repository = new InMemoryFareMatrixRepository();
            var service = new FareCalculationService(repository);

            decimal result = service.CalculateRegularFare(
                JeepneyType.Modern, 6);

            Assert.Equal(21.75m, result);
        }

        [Fact]
        public void Modern_5Km_ReturnsRoundedFare()
        {
            var repository = new InMemoryFareMatrixRepository();
            var service = new FareCalculationService(repository);

            decimal result = service.CalculateRegularFare(
                JeepneyType.Modern, 5);

            Assert.Equal(19.50m, result);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(51)]
        public void InvalidDistance_ThrowsException(int distanceKm)
        {
            var repository = new InMemoryFareMatrixRepository();
            var service = new FareCalculationService(repository);

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.CalculateRegularFare(
                    JeepneyType.Traditional, distanceKm));
        }


        [Fact]
        public void UpdatedFareRule_ChangesCalculatedFare()
        {
            var originalRepository =
                new InMemoryFareMatrixRepository();

            var updatedRepository =
                new FakeFareMatrixRepository(
                    new FareRule(20.00m, 3.00m));

            var originalService =
                new FareCalculationService(originalRepository);

            var updatedService =
                new FareCalculationService(updatedRepository);

            decimal originalFare =
                originalService.CalculateRegularFare(
                    JeepneyType.Modern, 6);

            decimal updatedFare =
                updatedService.CalculateRegularFare(
                    JeepneyType.Modern, 6);

            Assert.Equal(21.75m, originalFare);
            Assert.Equal(26.00m, updatedFare);
        }

        private class FakeFareMatrixRepository
            : IFareMatrixRepository
        {
            private readonly FareRule _rule;

            public FakeFareMatrixRepository(FareRule rule)
            {
                _rule = rule;
            }

            public FareRule? GetRule(JeepneyType type)
            {
                return _rule;
            }

            public FareMatrixVersion? GetVersionInEffect(
                DateOnly date)
            {
                return null;
            }

        }

        [Fact]
        public void FareQuote_RecordsCorrectMatrixVersion()
        {
            var repository = new InMemoryFareMatrixRepository();
            var service = new FareCalculationService(repository);

            var result = service.CalculateFareQuote(
                JeepneyType.Modern,
                6,
                new DateOnly(2026, 11, 5)
            );

            Assert.Equal(21.75m, result.RegularFare);
            Assert.Equal(1, result.FareMatrixVersion);
            Assert.Equal(
                new DateOnly(2026, 9, 28),
                result.FareMatrixEffectiveDate
            );
        }


        [Fact]
        public void MissingFareMatrix_ThrowsException()
        {
            var repository = new InMemoryFareMatrixRepository(
                Array.Empty<FareMatrixVersion>());

            var service = new FareCalculationService(repository);

            Assert.Throws<InvalidOperationException>(() =>
                service.CalculateFareQuote(
                    JeepneyType.Traditional,
                    6,
                    new DateOnly(2026, 11, 5)));
        }


        [Theory]
        [InlineData(0, 2)]
        [InlineData(14, 0)]
        public void InvalidFareRate_ThrowsException(
            int baseFare,
            int ratePerKm)
        {
            var rules = new Dictionary<JeepneyType, FareRule>
            {
                [JeepneyType.Traditional] =
                    new FareRule(baseFare, ratePerKm),

                [JeepneyType.Modern] =
                    new FareRule(17.00m, 2.40m)
            };

            var version = new FareMatrixVersion(
                1,
                new DateOnly(2026, 9, 28),
                FareMatrixStatus.Published,
                "LTFRB Test",
                "Validation test",
                rules
            );

            var repository = new InMemoryFareMatrixRepository(
                new[] { version });

            var service = new FareCalculationService(repository);

            Assert.Throws<InvalidOperationException>(() =>
                service.CalculateFareQuote(
                    JeepneyType.Traditional,
                    6,
                    new DateOnly(2026, 11, 5)));
        }

    }
}
