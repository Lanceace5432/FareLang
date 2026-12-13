using System.ComponentModel.DataAnnotations;

namespace FareLang.Data;

public enum ReportType
{
    Overcharging = 1,
    [Display(Name = "Refused discount")]
    RefusedDiscount = 2,
    [Display(Name = "Missing fare matrix")]
    MissingFareMatrix = 3,
    [Display(Name = "Other concern")]
    Other = 4
}

public enum ReportStatus
{
    Saved
}

public sealed class ReportTicketEntity
{
    [Key]
    public Guid Reference { get; set; }
    public ReportType Type { get; set; }
    public required string Details { get; set; }
    public string? TripDetails { get; set; }
    public bool ConsentGiven { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public ReportStatus Status { get; set; }
}
