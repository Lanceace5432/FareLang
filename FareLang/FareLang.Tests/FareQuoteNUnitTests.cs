using FareLang.Services;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

public sealed class FareQuoteNUnitTests
{
    private static readonly DateOnly EffectiveDate = new(2020, 1, 1);

    [TestCase(3.9, 17.00)]
    [TestCase(4.0, 17.00)]
    [TestCase(4.1, 17.25)]
    public async Task QuoteAtFourKilometerBoundaryUsesInjectedRates(
        decimal distanceKm, decimal expectedFare)
    {
        var repository = new QuoteRepository();
        IFareQuoteService service = new FareCalculationService(repository);

        var quote = await service.CalculateFareQuoteAsync(
            JeepneyType.Modern, distanceKm, PassengerType.Regular);

        Assert.That(quote.FinalFare, Is.EqualTo(expectedFare));
        Assert.That(quote.DistanceKm, Is.EqualTo(distanceKm));
        Assert.That(quote.FareMatrixVersion, Is.EqualTo(42));
        Assert.That(quote.FareMatrixEffectiveDate, Is.EqualTo(EffectiveDate));
        Assert.That(repository.ReadCount, Is.EqualTo(1));
    }

    [Test]
    public async Task StudentQuoteDiscountsUnroundedFare()
    {
        var repository = new QuoteRepository();
        IFareQuoteService service = new FareCalculationService(repository);

        var quote = await service.CalculateFareQuoteAsync(
            JeepneyType.Modern, 7m, PassengerType.Student);

        Assert.That(quote.RegularFare, Is.EqualTo(24.25m));
        // Discounting the exact subtotal (24.20) yields 19.25 after rounding.
        Assert.That(quote.FinalFare, Is.EqualTo(19.25m));
        Assert.That(quote.DiscountPercentage, Is.EqualTo(20m));
        Assert.That(repository.ReadCount, Is.EqualTo(1));
    }

    [TestCase(0.99)]
    [TestCase(50.01)]
    public void InvalidQuoteDistanceIsRejectedBeforeReadingTheRepository(decimal distanceKm)
    {
        var repository = new QuoteRepository();
        IFareQuoteService service = new FareCalculationService(repository);

        var error = Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.CalculateFareQuoteAsync(JeepneyType.Modern, distanceKm, PassengerType.Regular));

        Assert.That(error!.ParamName, Is.EqualTo("distanceKm"));
        Assert.That(repository.ReadCount, Is.Zero);
    }

    private sealed class QuoteRepository : IFareMatrixRepository
    {
        public int ReadCount { get; private set; }

        public Task<FareMatrixVersion?> GetVersionInEffectAsync(DateOnly date)
        {
            ReadCount++;
            return Task.FromResult<FareMatrixVersion?>(new FareMatrixVersion(
                42, EffectiveDate, FareMatrixStatus.Published, "Test guide", "Test rates",
                new Dictionary<JeepneyType, FareRule> { [JeepneyType.Modern] = new(17m, 2.40m) }));
        }

        public FareMatrixVersion? GetVersionInEffect(DateOnly date) => throw new NotSupportedException();

        public FareRule? GetRule(JeepneyType type) => throw new NotSupportedException();
    }
}
