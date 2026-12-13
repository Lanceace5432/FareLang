using FareLang.Services;

namespace FareLang.Models
{
    public sealed class JeepneyTypeModelBinder : SingleEnumModelBinder<JeepneyType>
    {
        protected override string ErrorMessage => FareQuotePageModel.TypeError;
    }
}
