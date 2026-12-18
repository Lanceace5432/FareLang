using FareLang.Services;

namespace FareLang.Models
{
    public sealed class PassengerTypeModelBinder : SingleEnumModelBinder<PassengerType>
    {
        protected override string ErrorMessage => FareQuotePageModel.PassengerTypeError;
    }
}
