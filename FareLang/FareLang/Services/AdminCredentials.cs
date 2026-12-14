using Microsoft.AspNetCore.Identity;

namespace FareLang.Services;

public sealed class AdminCredentials(IConfiguration configuration, ILogger<AdminCredentials> logger,
    IWebHostEnvironment environment)
{
    public const string Role = "Administrator";
    private static readonly PasswordHasher<string> Hasher = new();

    public string? Authenticate(string email, string password)
    {
        if (environment.IsEnvironment("Frontend"))
            return null;

        var approvedEmail = configuration["Admin:Email"]?.Trim();
        var hash = configuration["Admin:PasswordHash"];
        if (string.IsNullOrWhiteSpace(approvedEmail) || string.IsNullOrWhiteSpace(hash))
            return null;

        try
        {
            var result = Hasher.VerifyHashedPassword(approvedEmail, hash, password);
            if (result != PasswordVerificationResult.Failed &&
                string.Equals(approvedEmail, email.Trim(), StringComparison.OrdinalIgnoreCase))
                return approvedEmail;
        }
        catch (FormatException)
        {
            logger.LogError("Admin:PasswordHash is malformed. Generate a new administrator password hash.");
        }
        return null;
    }

    public static void WritePasswordHash()
    {
        if (!Console.IsInputRedirected)
            throw new InvalidOperationException("Pipe the password to this command using the README instructions.");

        var password = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 15 or > 256)
            throw new InvalidOperationException("Choose a password between 15 and 256 characters.");

        Console.WriteLine(Hasher.HashPassword(Role, password));
    }
}
