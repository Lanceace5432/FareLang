using FareLang.Models;


namespace FareLang.Tests;

public class FareAmountValidationTests
{
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(0.01, true)]
    [InlineData(2.4, true)]
    [InlineData(2.401, false)]
    public void RatesMustBePositiveAndUseAtMostTwoDecimalPlaces(double rate, bool valid)
    {
        Assert.Equal(valid, new FareAmountAttribute().IsValid((decimal)rate));
    }
}
