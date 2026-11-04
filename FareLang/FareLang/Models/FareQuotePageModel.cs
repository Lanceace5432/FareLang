
using System.ComponentModel.DataAnnotations;
using FareLang.Services;

namespace FareLang.Models
{
    public class FareQuotePageModel
    {
        [EnumDataType(typeof(JeepneyType))]
        public JeepneyType Type { get; set; }

        [Range(1, 50)]
        public int DistanceKm { get; set; } = 4;

        public FareQuote? Quote { get; set; }
    }
}
