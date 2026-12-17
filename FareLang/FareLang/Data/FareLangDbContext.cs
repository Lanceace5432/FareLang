
using FareLang.Services;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Data
{
    public class FareLangDbContext : DbContext
    {
        public FareLangDbContext(
            DbContextOptions<FareLangDbContext> options)
            : base(options)
        {
        }

        public DbSet<FareMatrixVersionEntity> FareMatrixVersions
            => Set<FareMatrixVersionEntity>();

        public DbSet<FareRuleEntity> FareRules
            => Set<FareRuleEntity>();

        public DbSet<FarePublication> FarePublications => Set<FarePublication>();
        public DbSet<AdminAccount> AdminAccounts => Set<AdminAccount>();

        protected override void OnModelCreating(
            ModelBuilder modelBuilder)
        {
            modelBuilder.HasDefaultSchema("farelang");
            modelBuilder.Entity<AdminAccount>().HasIndex(a => a.NormalizedEmail).IsUnique();

            if (Database.IsSqlServer())
            {
                var stops = modelBuilder.Entity<RouteStop>();
                stops.HasKey(s => new { s.RouteId, s.TripId, s.Sequence });
                stops.Property(s => s.RouteId).HasMaxLength(100);
                stops.Property(s => s.TripId).HasMaxLength(100);
                stops.Property(s => s.CumulativeKm).HasPrecision(10, 3);
                modelBuilder.Entity<FareRuleEntity>().Property(r => r.BaseFare).HasPrecision(18, 2);
                modelBuilder.Entity<FareRuleEntity>().Property(r => r.RatePerKm).HasPrecision(18, 2);
            }

            var versions = modelBuilder.Entity<FareMatrixVersionEntity>();
            var publications = modelBuilder.Entity<FarePublication>();
            publications.HasKey(p => p.VersionId);
            publications.HasOne<FareMatrixVersionEntity>().WithOne()
                .HasForeignKey<FarePublication>(p => p.VersionId).OnDelete(DeleteBehavior.Restrict);
            versions.HasIndex(v => v.VersionNumber).IsUnique();
            versions.HasIndex(v => v.Status)
                .IsUnique()
                .HasFilter($"\"Status\" = {(int)FareMatrixStatus.Draft}");
            versions.Property(v => v.Revision).IsConcurrencyToken();
            versions.Property(v => v.Status).IsConcurrencyToken();

            modelBuilder.Entity<FareRuleEntity>()
                .HasIndex(r => new
                {
                    r.FareMatrixVersionEntityId,
                    r.JeepneyType
                })
                .IsUnique();

            versions.HasMany(v => v.Rules)
                .WithOne()
                .HasForeignKey(r => r.FareMatrixVersionEntityId);
        }
    }
}
