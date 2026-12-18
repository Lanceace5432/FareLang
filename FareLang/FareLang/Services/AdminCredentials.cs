using Microsoft.AspNetCore.Identity;

namespace FareLang.Services;

public sealed class AdminCredentials(IConfiguration configuration, ILogger<AdminCredentials> logger,
    IWebHostEnvironment environment)
{
    public const string Role = "Administrator";
    private static readonly PasswordHasher<string> Hasher = new();
    private readonly string? adminEmail = configuration["Admin:Email"]?.Trim();
    private readonly string? passwordHash = configuration["Admin:PasswordHash"];

    public bool Enabled => !environment.IsEnvironment("Frontend") &&
        !string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(passwordHash);

    public string? Authenticate(string email, string password)
    {
        if (environment.IsEnvironment("Frontend") || string.IsNullOrWhiteSpace(adminEmail)
            || string.IsNullOrWhiteSpace(passwordHash))
            return null;

        try
        {
            // Perform the same password check even when the email does not match.
            var result = Hasher.VerifyHashedPassword(adminEmail, passwordHash, password);
            if (result != PasswordVerificationResult.Failed &&
                string.Equals(adminEmail, email.Trim(), StringComparison.OrdinalIgnoreCase))
                return adminEmail;
        }
        catch (FormatException)
        {
            logger.LogError("The administrator password hash is malformed.");
        }
        return null;
    }

    public static void WritePasswordHash()
    {
        if (!Console.IsInputRedirected)
            throw new InvalidOperationException("Pipe the password to this command using the README instructions.");

        var password = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Enter a password.");

        Console.WriteLine(Hasher.HashPassword(Role, password));
    }
}
