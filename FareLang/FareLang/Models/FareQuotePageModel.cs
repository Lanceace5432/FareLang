
using System.ComponentModel.DataAnnotations;
using FareLang.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace FareLang.Models
{
    public class FareQuotePageModel
    {
        public const string TypeError = "Select Traditional or Modern.";
        public const string PassengerTypeError = "Select Regular, Student, Senior Citizen, or PWD.";
        public const string DistanceError = "Enter a distance from 1 to 50 km.";

        [ModelBinder(BinderType = typeof(JeepneyTypeModelBinder))]
        [Required(ErrorMessage = TypeError)]
        [EnumDataType(typeof(JeepneyType), ErrorMessage = TypeError)]
        public JeepneyType? Type { get; set; }

        [ModelBinder(BinderType = typeof(PassengerTypeModelBinder))]
        [Required(ErrorMessage = PassengerTypeError)]
        [EnumDataType(typeof(PassengerType), ErrorMessage = PassengerTypeError)]
        public PassengerType? PassengerType { get; set; }

        [Required(ErrorMessage = DistanceError)]
        [Range(typeof(decimal), "1", "50", ErrorMessage = DistanceError)]
        public decimal? DistanceKm { get; set; }

        [BindNever]
        public FareQuote? Quote { get; set; }
    }
}
