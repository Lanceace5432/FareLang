using Microsoft.EntityFrameworkCore;

namespace FareLang.Data;

// Share the existing model, but use a separate context identity so EF never
// selects the historical FareLangDbContext migrations for SQL Server.
public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : FareLangDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var rules = modelBuilder.Entity<FareRuleEntity>();
        rules.Property(r => r.BaseFare).HasPrecision(18, 2);
        rules.Property(r => r.RatePerKm).HasPrecision(18, 2);
    }
}
