using System.ComponentModel.DataAnnotations;

namespace FareLang.Models;

public class AdminRequestViewModel
{
    public const string PasswordPattern = @"(?=.*[A-Z])(?=.*[0-9\p{P}\p{S}]).{8,}";
    public const string PasswordRequirements = "Use at least 8 characters, one uppercase letter, and one symbol or number.";

    [Required(ErrorMessage = "Enter your full name.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a password.")]
    [DataType(DataType.Password)]
    [RegularExpression(PasswordPattern, ErrorMessage = PasswordRequirements)]
    public string Password { get; set; } = string.Empty;
}
