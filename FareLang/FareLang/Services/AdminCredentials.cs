using FareLang.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Services;

public sealed class AdminCredentials(IConfiguration configuration, ILogger<AdminCredentials> logger,
    IWebHostEnvironment environment, FareLangDbContext? db = null)
{
    public const string Role = "Administrator";
    private static readonly PasswordHasher<string> Hasher = new();
    private readonly string? owner = configuration["Admin:Email"]?.Trim();
    private readonly string? ownerHash = configuration["Admin:PasswordHash"];

    public bool Enabled => !environment.IsEnvironment("Frontend") && db != null &&
        !string.IsNullOrWhiteSpace(owner) && !string.IsNullOrWhiteSpace(ownerHash);

    private bool IsOwner(string email) => string.Equals(owner, email.Trim(), StringComparison.OrdinalIgnoreCase);

    public async Task<string?> AuthenticateAsync(string email, string password)
    {
        if (!Enabled) return null;

        var approvedEmail = owner;
        var hash = ownerHash!;
        if (!IsOwner(email))
        {
            var normalized = email.Trim().ToUpperInvariant();
            var account = await db!.AdminAccounts
                .Where(a => a.NormalizedEmail == normalized && a.ApprovedAtUtc != null)
                .Select(a => new { a.Email, a.PasswordHash }).SingleOrDefaultAsync();
            approvedEmail = account?.Email;
            // Run password verification for unknown and pending addresses as well.
            hash = account?.PasswordHash ?? hash;
        }

        try
        {
            var result = Hasher.VerifyHashedPassword(approvedEmail ?? Role, hash, password);
            return result == PasswordVerificationResult.Failed ? null : approvedEmail;
        }
        catch (FormatException)
        {
            logger.LogError("An administrator password hash is malformed.");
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
