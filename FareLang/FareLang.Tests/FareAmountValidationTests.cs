using FareLang.Models;
using NUnit.Framework;

namespace FareLang.Tests;

public class FareAmountValidationTests
{
    [TestCase(-1, false)]
    [TestCase(0, false)]
    [TestCase(0.01, true)]
    [TestCase(2.4, true)]
    [TestCase(2.401, false)]
    public void RatesMustBePositiveAndUseAtMostTwoDecimalPlaces(double rate, bool valid)
    {
        NUnit.Framework.Assert.That(new FareAmountAttribute().IsValid((decimal)rate), Is.EqualTo(valid));
    }
}
