using FareLang.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;

namespace FareLang.Models;

public sealed class FareMatrixDraftModel
{
    public Guid? Revision { get; set; }

    [FareAmount, Display(Name = "Traditional base fare")]
    public decimal? TraditionalBaseFare { get; set; }

    [FareAmount, Display(Name = "Traditional rate per km")]
    public decimal? TraditionalRatePerKm { get; set; }

    [FareAmount, Display(Name = "Modern base fare")]
    public decimal? ModernBaseFare { get; set; }

    [FareAmount, Display(Name = "Modern rate per km")]
    public decimal? ModernRatePerKm { get; set; }

    [Required, Display(Name = "Effective date")]
    public DateOnly? EffectiveDate { get; set; }

    [Required, StringLength(500)]
    public string? Source { get; set; }

    [Required, StringLength(1000), Display(Name = "Change note")]
    public string? ChangeNote { get; set; }

    [BindNever] public DateOnly? LatestPublishedDate { get; set; }
    [BindNever] public FareMatrixVersion? Current { get; set; }
    [BindNever] public string? CreatedBy { get; set; }
    [BindNever] public DateTime? CreatedAtUtc { get; set; }
    [BindNever] public DateTime? UpdatedAtUtc { get; set; }
    [BindNever] public bool Conflict { get; set; }
    [BindNever] public IReadOnlyList<FarePreviewRow> Preview { get; set; } = [];
}

public sealed class FareAmountAttribute : ValidationAttribute
{
    public FareAmountAttribute() : base("{0} must be positive with at most two decimal places.") { }

    public override bool IsValid(object? value) =>
        value is decimal amount && amount > 0 && decimal.Round(amount, 2) == amount;
}

public record FarePreviewRow(JeepneyType Type, decimal DistanceKm,
    decimal? CurrentRegular, decimal? CurrentDiscounted, decimal ProposedRegular, decimal ProposedDiscounted);
