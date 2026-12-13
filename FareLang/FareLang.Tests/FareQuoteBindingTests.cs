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
            var (_, state) = await BindFormAsync(type, distance);

            Assert.Equal(ModelValidationState.Invalid, state.GetFieldValidationState(field));
        }

        [Theory]
        [InlineData("1", null, "?DistanceKm=6", "DistanceKm")]
        [InlineData(null, "6", "?Type=1", "Type")]
        public async Task Post_QueryCannotSupplyMissingFormField(
            string? type, string? distance, string query, string field)
        {
            var (model, state) = await BindFormAsync(type, distance, query);

            Assert.Equal(ModelValidationState.Invalid, state.GetFieldValidationState(field));
            if (type == null)
                Assert.Null(model.Type);
            else
                Assert.Null(model.DistanceKm);
        }

        [Theory]
        [InlineData("Traditional,Modern")]
        [InlineData("0,1")]
        [InlineData("Modern, Modern")]
        public async Task Post_CombinedJeepneyTypes_AreRejectedBeforeConversion(string type)
        {
            var (model, state) = await BindFormAsync(type, "6");

            Assert.Null(model.Type);
            Assert.Equal(ModelValidationState.Invalid, state.GetFieldValidationState("Type"));
        }

        [Theory]
        [InlineData("0", "1")]
        [InlineData("1", "1")]
        [InlineData("Traditional", "Modern")]
        public async Task Post_DuplicateJeepneyTypeFields_AreRejected(string first, string second)
        {
            var (model, state) = await BindFormAsync(new[] { first, second }, "6");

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
            var (model, state) = await BindFormAsync(type, "4.5", "?Type=99&DistanceKm=51");

            Assert.True(state.IsValid);
            Assert.Equal(expected, model.Type);
            Assert.Equal(4.5m, model.DistanceKm);
        }

        private static async Task<(FareQuotePageModel, ModelStateDictionary)> BindFormAsync(
            StringValues type, string? distance, string query = "")
        {
            var fields = new Dictionary<string, StringValues>
            {
                ["__Invariant"] = "DistanceKm"
            };
            if (type.Count > 0)
                fields["Type"] = type;
            if (distance != null)
                fields["DistanceKm"] = distance;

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
