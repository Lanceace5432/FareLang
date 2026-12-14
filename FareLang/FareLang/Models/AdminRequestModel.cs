using System.ComponentModel.DataAnnotations;

namespace FareLang.Models;

public sealed class AdminRequestModel
{
    [Required, StringLength(100), Display(Name = "Full name")]
    public string FullName { get; set; } = "";

    [Required, EmailAddress, StringLength(254), Display(Name = "Email address")]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";
}

public record PendingAdminRequest(Guid Id, string FullName, string Email, DateTime RequestedAtUtc)
{
    public static string Reference(Guid id) => id.ToString("N")[..8].ToUpperInvariant();
}
