using FareLang.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace FareLang.Models
{
    public sealed class JeepneyTypeModelBinder : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext bindingContext)
        {
            var name = bindingContext.ModelName;
            var values = bindingContext.ValueProvider.GetValue(name);
            if (values == ValueProviderResult.None)
                return Task.CompletedTask;

            bindingContext.ModelState.SetModelValue(name, values);
            var raw = values.FirstValue;

            // Enum parsing can combine comma-separated names into a defined value.
            if (values.Length != 1 || string.IsNullOrWhiteSpace(raw) || raw.Contains(',') ||
                !Enum.TryParse<JeepneyType>(raw, ignoreCase: true, out var type) ||
                !Enum.IsDefined(type))
            {
                bindingContext.ModelState.TryAddModelError(name, FareQuotePageModel.TypeError);
                bindingContext.Result = ModelBindingResult.Failed();
                return Task.CompletedTask;
            }

            bindingContext.Result = ModelBindingResult.Success(type);
            return Task.CompletedTask;
        }
    }
}
