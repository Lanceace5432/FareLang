
using System.ComponentModel.DataAnnotations;
using FareLang.Services;

namespace FareLang.Models
{
    public class FareQuotePageModel
    {
        [EnumDataType(typeof(JeepneyType))]
        public JeepneyType Type { get; set; }

        [Range(typeof(decimal), "1", "50")]
        public decimal DistanceKm { get; set; } = 4m;

        public FareQuote? Quote { get; set; }
    }
}
