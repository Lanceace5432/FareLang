
using FareLang.Controllers;
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace FareLang.Tests
{
    public class FareQuoteControllerTests
    {
        [Fact]
        public async Task ValidInput_ReturnsCorrectFare()
        {
            var repository = new InMemoryFareMatrixRepository();
            var service = new FareCalculationService(repository);
            var controller = new FareQuoteController(service);

            var model = new FareQuotePageModel
            {
                Type = JeepneyType.Modern,
                PassengerType = PassengerType.Regular,
                DistanceKm = 6
            };

            var result = await controller.Calculate(model);

            var view = Assert.IsType<ViewResult>(result);
            var returnedModel =
                Assert.IsType<FareQuotePageModel>(view.Model);

            Assert.NotNull(returnedModel.Quote);
            Assert.Equal(PassengerType.Regular, returnedModel.Quote.PassengerType);
            Assert.Equal(21.75m, returnedModel.Quote.RegularFare);
            Assert.Equal(21.75m, returnedModel.Quote.FinalFare);
            Assert.Equal(1, returnedModel.Quote.FareMatrixVersion);
        }

        [Fact]
        public async Task MissingMatrix_ShowsErrorMessage()
        {
            var repository = new InMemoryFareMatrixRepository(
                Array.Empty<FareMatrixVersion>());

            var service = new FareCalculationService(repository);
            var controller = new FareQuoteController(service);

            var model = new FareQuotePageModel
            {
                Type = JeepneyType.Modern,
                PassengerType = PassengerType.Regular,
                DistanceKm = 6
            };

            var result = await controller.Calculate(model);

            Assert.IsType<ViewResult>(result);
            Assert.False(controller.ModelState.IsValid);
            Assert.Null(model.Quote);
            var error = Assert.Single(controller.ModelState[string.Empty]!.Errors);
            Assert.Contains("No published fare matrix", error.ErrorMessage);
        }

        [Fact]
        public async Task InvalidRate_ShowsRuleErrorInsteadOfMissingMatrix()
        {
            var version = new FareMatrixVersion(
                1, new DateOnly(2020, 1, 1), FareMatrixStatus.Published,
                "Test", "Invalid rate", new Dictionary<JeepneyType, FareRule>
                {
                    [JeepneyType.Modern] = new FareRule(17m, -1m)
                });
            var controller = new FareQuoteController(new FareCalculationService(
                new InMemoryFareMatrixRepository(new[] { version })));
            var model = new FareQuotePageModel
            {
                Type = JeepneyType.Modern,
                PassengerType = PassengerType.Regular,
                DistanceKm = 6m
            };

            await controller.Calculate(model);

            Assert.Null(model.Quote);
            var error = Assert.Single(controller.ModelState[string.Empty]!.Errors);
            Assert.Contains("fare rule", error.ErrorMessage);
        }

        [Theory]
        [InlineData(null, 6, 0, "Type")]
        [InlineData(99, 6, 0, "Type")]
        [InlineData(0, null, 0, "DistanceKm")]
        [InlineData(1, 0, 0, "DistanceKm")]
        [InlineData(1, 51, 0, "DistanceKm")]
        [InlineData(1, 6, null, "PassengerType")]
        [InlineData(1, 6, -1, "PassengerType")]
        [InlineData(1, 6, 4, "PassengerType")]
        public async Task InvalidInput_ReportsTheFieldAndClearsAnyPreviousQuote(
            int? type, int? distance, int? passenger, string field)
        {
            var controller = new FareQuoteController(new FareCalculationService(
                new InMemoryFareMatrixRepository()));
            var model = new FareQuotePageModel
            {
                Type = (JeepneyType?)type,
                PassengerType = (PassengerType?)passenger,
                DistanceKm = distance,
                Quote = new FareQuote(21.75m, 1, new DateOnly(2026, 9, 28))
            };

            var view = Assert.IsType<ViewResult>(await controller.Calculate(model));

            Assert.Equal("Index", view.ViewName);
            Assert.Null(model.Quote);
            Assert.Single(controller.ModelState[field]!.Errors);
        }
    }
}
