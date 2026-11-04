
using FareLang.Services;
using Xunit;

namespace FareLang.Tests
{
    public class FareCalculationServiceTests
    {
        [Fact]
        public void Traditional_First4Km_ReturnsBaseFare()
        {
            var service = new FareCalculationService();

            decimal result = service.CalculateRegularFare(
                JeepneyType.Traditional, 4);

            Assert.Equal(14.00m, result);
        }

        [Fact]
        public void Traditional_8Km_ReturnsCorrectFare()
        {
            var service = new FareCalculationService();

            decimal result = service.CalculateRegularFare(
                JeepneyType.Traditional, 8);

            Assert.Equal(22.00m, result);
        }

        [Fact]
        public void Modern_6Km_ReturnsRoundedFare()
        {
            var service = new FareCalculationService();

            decimal result = service.CalculateRegularFare(
                JeepneyType.Modern, 6);

            Assert.Equal(21.75m, result);
        }

        [Fact]
        public void Modern_5Km_ReturnsRoundedFare()
        {
            var service = new FareCalculationService();

            decimal result = service.CalculateRegularFare(
                JeepneyType.Modern, 5);

            Assert.Equal(19.50m, result);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(51)]
        public void InvalidDistance_ThrowsException(int distanceKm)
        {
            var service = new FareCalculationService();

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.CalculateRegularFare(
                    JeepneyType.Traditional, distanceKm));
        }

    }
}
