using System.ComponentModel.DataAnnotations;
using FareLang.Data;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Models;

public sealed class ReportTypeModelBinder : SingleEnumModelBinder<ReportType>
{
    protected override string ErrorMessage => "Select a valid concern.";
}

public sealed class ReportFormModel
{
    [Required(ErrorMessage = "Select a concern.")]
    [EnumDataType(typeof(ReportType))]
    [ModelBinder(BinderType = typeof(ReportTypeModelBinder))]
    [Display(Name = "Type of concern")]
    public ReportType? Type { get; set; }

    [StringLength(500)]
    [Display(Name = "Trip and fare (optional)")]
    public string? TripDetails { get; set; }

    [Required(ErrorMessage = "Describe what happened.")]
    [StringLength(2000)]
    [Display(Name = "What happened?")]
    public string? Details { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please give consent to submit your report.")]
    public bool ConsentGiven { get; set; }
}
