using System.ComponentModel.DataAnnotations;

namespace FareLang.Models;

public sealed class FareMatrixEditModel
{
    [Required]
    [RegularExpression("Traditional|EJeep")]
    [Display(Name = "Transport Category")]
    public string Category { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Date)]
    [Display(Name = "Effective Date")]
    public DateOnly? EffectiveDate { get; set; }

    [StringLength(250)]
    [Display(Name = "Supporting LTFRB Issuance")]
    public string? Reference { get; set; }

    [Required]
    [Range(typeof(decimal), "0.01", "100000")]
    [Display(Name = "Minimum Fare")]
    public decimal? MinimumFare { get; set; }

    [Required]
    [Range(typeof(decimal), "0.01", "1000")]
    [Display(Name = "Base Distance (km)")]
    public decimal? BaseDistance { get; set; }

    [Required]
    [Range(typeof(decimal), "0", "100000")]
    [Display(Name = "Extra Per km")]
    public decimal? ExtraPerKilometer { get; set; }
}
