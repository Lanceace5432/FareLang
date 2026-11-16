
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
        public void ValidInput_ReturnsCorrectFare()
        {
            var repository = new InMemoryFareMatrixRepository();
            var service = new FareCalculationService(repository);
            var controller = new FareQuoteController(service);

            var model = new FareQuotePageModel
            {
                Type = JeepneyType.Modern,
                DistanceKm = 6
            };

            var result = controller.Calculate(model);

            var view = Assert.IsType<ViewResult>(result);
            var returnedModel =
                Assert.IsType<FareQuotePageModel>(view.Model);

            Assert.NotNull(returnedModel.Quote);
            Assert.Equal(21.75m, returnedModel.Quote.RegularFare);
            Assert.Equal(1, returnedModel.Quote.FareMatrixVersion);
        }

        [Fact]
        public void MissingMatrix_ShowsErrorMessage()
        {
            var repository = new InMemoryFareMatrixRepository(
                Array.Empty<FareMatrixVersion>());

            var service = new FareCalculationService(repository);
            var controller = new FareQuoteController(service);

            var model = new FareQuotePageModel
            {
                Type = JeepneyType.Modern,
                DistanceKm = 6
            };

            var result = controller.Calculate(model);

            Assert.IsType<ViewResult>(result);
            Assert.False(controller.ModelState.IsValid);
            Assert.Null(model.Quote);
        }
    }
}
