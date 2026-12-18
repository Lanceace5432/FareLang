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
    // Both fare columns use decimal(18,2). Validate before preview or persistence.
    private const decimal Maximum = 9_999_999_999_999_999.99m;

    public FareAmountAttribute() : base("{0} must be positive with at most two decimal places.") { }

    public override bool IsValid(object? value) =>
        value is decimal amount && amount is > 0 and <= Maximum && decimal.Round(amount, 2) == amount;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext) =>
        value is decimal amount && amount > Maximum
            ? new ValidationResult($"{validationContext.DisplayName} cannot exceed {Maximum:N2}.",
                validationContext.MemberName is { } name ? [name] : null)
            : base.IsValid(value, validationContext);
}

public record FarePreviewRow(JeepneyType Type, decimal DistanceKm,
    decimal? CurrentRegular, decimal? CurrentDiscounted, decimal ProposedRegular, decimal ProposedDiscounted);
