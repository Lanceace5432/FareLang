using FareLang.Models;
using FareLang.Services;

namespace FareLang.Tests;

public class FareMatrixPageModelTests
{
    [Theory]
    [InlineData("LTFRB PUJ Fare Guides")]
    [InlineData("http://example.test/guide")]
    [InlineData("https://user@example.test/guide")]
    [InlineData("javascript:void(0)")]
    public void NonPublicOrNonHttpsCitationsAreNotLinks(string source)
    {
        var version = new FareMatrixVersion(2, new DateOnly(2026, 1, 1), FareMatrixStatus.Published,
            source, "", new Dictionary<JeepneyType, FareRule>());
        var model = new FareMatrixPageModel(false, false, version, []);
        Assert.Null(model.SourceLink);
    }

    [Fact]
    public async Task WrappedDatabaseTimeoutLeavesTheMatrixUnavailable()
    {
        var model = await new FareGuideService(new TimedOutRepository()).LoadAsync(modern: true);
        Assert.Null(model.Version);
        Assert.Empty(model.Fares);
    }

    private sealed class TimedOutRepository : IFareMatrixRepository
    {
        public FareMatrixVersion? GetVersionInEffect(DateOnly date) =>
            throw new InvalidOperationException("Transient database failure", new TimeoutException());

        public FareRule? GetRule(JeepneyType type) => throw new NotSupportedException();
    }
}
