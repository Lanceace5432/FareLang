
using FareLang.Services;
using Xunit;

namespace FareLang.Tests
{
    public class FareMatrixVersionTests
    {
        private InMemoryFareMatrixRepository CreateRepository()
        {
            var rules = new Dictionary<JeepneyType, FareRule>
            {
                [JeepneyType.Traditional] =
                    new FareRule(14.00m, 2.00m),

                [JeepneyType.Modern] =
                    new FareRule(17.00m, 2.40m)
            };

            var versions = new List<FareMatrixVersion>
            {
                new FareMatrixVersion(
                    1, new DateOnly(2026, 9, 28),
                    FareMatrixStatus.Published,
                    "LTFRB", "Initial rates", rules),

                new FareMatrixVersion(
                    2, new DateOnly(2027, 1, 1),
                    FareMatrixStatus.Published,
                    "LTFRB", "Updated rates", rules),

                new FareMatrixVersion(
                    3, new DateOnly(2027, 2, 1),
                    FareMatrixStatus.Draft,
                    "LTFRB", "Unpublished rates", rules)
            };

            return new InMemoryFareMatrixRepository(versions);
        }

        [Fact]
        public void FutureVersion_IsNotSelected()
        {
            var repository = CreateRepository();

            var result = repository.GetVersionInEffect(
                new DateOnly(2026, 11, 5));

            Assert.Equal(1, result?.VersionNumber);
        }

        [Fact]
        public void DraftVersion_IsNotSelected()
        {
            var repository = CreateRepository();

            var result = repository.GetVersionInEffect(
                new DateOnly(2027, 3, 1));

            Assert.Equal(2, result?.VersionNumber);
        }

        [Fact]
        public void NoEffectiveVersion_ReturnsNull()
        {
            var repository = CreateRepository();

            var result = repository.GetVersionInEffect(
                new DateOnly(2026, 1, 1));

            Assert.Null(result);
        }

        public FareMatrixVersion? GetVersionInEffect(
            DateOnly date)
        {
            return null;
        }
    }
}
