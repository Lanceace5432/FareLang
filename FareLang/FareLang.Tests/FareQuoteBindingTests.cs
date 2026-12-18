using FareLang.Controllers;
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace FareLang.Tests
{
    public class FareQuoteBindingTests
    {
        [Theory]
        [InlineData(null, "6", "Type")]
        [InlineData("", "6", "Type")]
        [InlineData("99", "6", "Type")]
        [InlineData("Bus", "6", "Type")]
        [InlineData("0", null, "DistanceKm")]
        [InlineData("0", "", "DistanceKm")]
        [InlineData("0", "0.99", "DistanceKm")]
        [InlineData("1", "50.01", "DistanceKm")]
        [InlineData("1", "six", "DistanceKm")]
        public async Task Post_InvalidField_ReportsFieldError(
            string? type, string? distance, string field)
        {
            var (_, state) = await BindFormAsync(type, distance, "0");

            Assert.Equal(ModelValidationState.Invalid, state.GetFieldValidationState(field));
        }

        [Theory]
        [InlineData("1", null, "0", "?DistanceKm=6", "DistanceKm")]
        [InlineData(null, "6", "0", "?Type=1", "Type")]
        [InlineData("1", "6", null, "?PassengerType=1", "PassengerType")]
        public async Task Post_QueryCannotSupplyMissingFormField(
            string? type, string? distance, string? passenger, string query, string field)
        {
            var (model, state) = await BindFormAsync(type, distance, passenger, query);

            Assert.Equal(ModelValidationState.Invalid, state.GetFieldValidationState(field));
            if (type == null)
                Assert.Null(model.Type);
            else if (distance == null)
                Assert.Null(model.DistanceKm);
            else
                Assert.Null(model.PassengerType);
        }

        [Theory]
        [InlineData("Traditional,Modern")]
        [InlineData("0,1")]
        [InlineData("Modern, Modern")]
        public async Task Post_CombinedJeepneyTypes_AreRejectedBeforeConversion(string type)
        {
            var (model, state) = await BindFormAsync(type, "6", "0");

            Assert.Null(model.Type);
            Assert.Equal(ModelValidationState.Invalid, state.GetFieldValidationState("Type"));
        }

        [Theory]
        [InlineData("0", "1")]
        [InlineData("1", "1")]
        [InlineData("Traditional", "Modern")]
        public async Task Post_DuplicateJeepneyTypeFields_AreRejected(string first, string second)
        {
            var (model, state) = await BindFormAsync(new[] { first, second }, "6", "0");

            Assert.Null(model.Type);
            Assert.Equal(ModelValidationState.Invalid, state.GetFieldValidationState("Type"));
        }

        [Theory]
        [InlineData("0", JeepneyType.Traditional)]
        [InlineData("1", JeepneyType.Modern)]
        [InlineData("Traditional", JeepneyType.Traditional)]
        [InlineData("Modern", JeepneyType.Modern)]
        public async Task Post_ValidFields_BindsJeepneyTypeAndFractionalDistance(
            string type, JeepneyType expected)
        {
            var (model, state) = await BindFormAsync(type, "4.5", "0", "?Type=99&DistanceKm=51");

            Assert.True(state.IsValid);
            Assert.Equal(expected, model.Type);
            Assert.Equal(4.5m, model.DistanceKm);
        }

        [Theory]
        [InlineData("0", PassengerType.Regular)]
        [InlineData("1", PassengerType.Student)]
        [InlineData("2", PassengerType.SeniorCitizen)]
        [InlineData("3", PassengerType.Pwd)]
        [InlineData("Regular", PassengerType.Regular)]
        [InlineData("Student", PassengerType.Student)]
        [InlineData("SeniorCitizen", PassengerType.SeniorCitizen)]
        [InlineData("Pwd", PassengerType.Pwd)]
        public async Task Post_ValidPassengerType_BindsFormValue(
            string passenger, PassengerType expected)
        {
            var (model, state) = await BindFormAsync("1", "7", passenger, "?PassengerType=99");

            Assert.True(state.IsValid);
            Assert.Equal(expected, model.PassengerType);
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("", null)]
        [InlineData(" ", null)]
        [InlineData("-1", null)]
        [InlineData("4", null)]
        [InlineData("Visitor", null)]
        [InlineData("Student,SeniorCitizen", null)]
        [InlineData("Regular, Student", null)]
        [InlineData("1,2", null)]
        [InlineData("1", "1")]
        [InlineData("0", "1")]
        [InlineData("Student", "SeniorCitizen")]
        public async Task Post_MissingInvalidOrMultiplePassengerTypes_PreventQuote(
            string? first, string? second)
        {
            var passenger = second == null
                ? new StringValues(first)
                : new StringValues(new[] { first, second });
            var (model, state) = await BindFormAsync("1", "7", passenger);

            Assert.Null(model.PassengerType);
            Assert.Equal(ModelValidationState.Invalid, state.GetFieldValidationState("PassengerType"));
            Assert.Null(await SubmitAsync(model, state));
        }

        [Theory]
        [InlineData(PassengerType.Regular)]
        [InlineData(PassengerType.Student)]
        public async Task Post_ClientSuppliedAmounts_CannotOverrideServerQuote(PassengerType passenger)
        {
            var posted = new Dictionary<string, StringValues>
            {
                ["DiscountRate"] = "0.99",
                ["DiscountPercentage"] = "99",
                ["DiscountAmount"] = "99",
                ["BaseFare"] = "1",
                ["RatePerKm"] = "1",
                ["RegularFare"] = "1",
                ["FinalFare"] = "0",
                ["Quote"] = "forged",
                ["Quote.RegularFare"] = "1",
                ["Quote.DiscountPercentage"] = "99",
                ["Quote.DiscountAmount"] = "1",
                ["Quote.FinalFare"] = "0",
                ["Quote.FareMatrixVersion"] = "99"
            };
            var (model, state) = await BindFormAsync("1", "7", passenger.ToString(), extraFields: posted);

            Assert.True(state.IsValid);
            Assert.Null(model.Quote);
            Assert.All(posted.Keys, key => Assert.DoesNotContain(key, state.Keys));

            var quote = Assert.IsType<FareQuote>(await SubmitAsync(model, state));
            Assert.Equal(JeepneyType.Modern, quote.JeepneyType);
            Assert.Equal(passenger, quote.PassengerType);
            Assert.Equal(7m, quote.DistanceKm);
            Assert.Equal(24.25m, quote.RegularFare);
            Assert.Equal(passenger == PassengerType.Regular ? 0m : 20m, quote.DiscountPercentage);
            Assert.Equal(passenger == PassengerType.Regular ? 0m : 5m, quote.DiscountAmount);
            Assert.Equal(passenger == PassengerType.Regular ? 24.25m : 19.25m, quote.FinalFare);
            Assert.Equal(1, quote.FareMatrixVersion);
        }

        private static async Task<FareQuote?> SubmitAsync(FareQuotePageModel model, ModelStateDictionary state)
        {
            var controller = new FareQuoteController(new FareCalculationService(
                new InMemoryFareMatrixRepository()));
            controller.ModelState.Merge(state);
            var result = await controller.Calculate(model);
            if (result is BadRequestObjectResult) return null;
            return Assert.IsType<FareQuote>(Assert.IsType<JsonResult>(result).Value);
        }

        private static async Task<(FareQuotePageModel, ModelStateDictionary)> BindFormAsync(
            StringValues type, string? distance, StringValues passenger, string query = "",
            Dictionary<string, StringValues>? extraFields = null)
        {
            var fields = extraFields == null
                ? new Dictionary<string, StringValues>()
                : new Dictionary<string, StringValues>(extraFields);
            fields["__Invariant"] = "DistanceKm";
            if (type.Count > 0)
                fields["Type"] = type;
            if (distance != null)
                fields["DistanceKm"] = distance;
            if (passenger.Count > 0)
                fields["PassengerType"] = passenger;

            using var services = new ServiceCollection()
                .AddLogging()
                .AddMvcCore()
                .AddApplicationPart(typeof(FareQuoteController).Assembly)
                .AddDataAnnotations()
                .Services.BuildServiceProvider();

            var http = new DefaultHttpContext { RequestServices = services };
            http.Request.Method = HttpMethods.Post;
            http.Request.ContentType = "application/x-www-form-urlencoded";
            http.Request.Form = new FormCollection(fields);
            http.Request.QueryString = new QueryString(query);

            // Bind the actual action parameter so MVC applies its binding source and allow-list.
            var action = services.GetRequiredService<IActionDescriptorCollectionProvider>()
                .ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
                .Single(a => a.ControllerTypeInfo.AsType() == typeof(FareQuoteController) &&
                             a.ActionName == nameof(FareQuoteController.Calculate));
            var parameter = Assert.IsType<ControllerParameterDescriptor>(Assert.Single(action.Parameters));
            var context = new ActionContext(http, new RouteData(), action);
            var options = services.GetRequiredService<IOptions<MvcOptions>>().Value;
            var values = await CompositeValueProvider.CreateAsync(context, options.ValueProviderFactories);
            var metadataProvider = (ModelMetadataProvider)services.GetRequiredService<IModelMetadataProvider>();
            var metadata = metadataProvider.GetMetadataForParameter(parameter.ParameterInfo);
            var binder = services.GetRequiredService<IModelBinderFactory>().CreateBinder(
                new ModelBinderFactoryContext { Metadata = metadata, BindingInfo = parameter.BindingInfo });
            var result = await services.GetRequiredService<ParameterBinder>()
                .BindModelAsync(context, binder, values, parameter, metadata, null, null);

            return (Assert.IsType<FareQuotePageModel>(result.Model), context.ModelState);
        }
    }
}
