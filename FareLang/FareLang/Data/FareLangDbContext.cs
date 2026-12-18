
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

        protected FareLangDbContext(DbContextOptions options) : base(options)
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
            modelBuilder.Entity<AdminAccount>().HasIndex(a => a.NormalizedEmail).IsUnique();
            ConfigureFares(modelBuilder, $"\"Status\" = {(int)FareMatrixStatus.Draft}");
        }

        protected static void ConfigureFares(ModelBuilder modelBuilder, string draftFilter)
        {
            modelBuilder.HasDefaultSchema("farelang");
            var versions = modelBuilder.Entity<FareMatrixVersionEntity>();
            var publications = modelBuilder.Entity<FarePublication>();
            publications.HasKey(p => p.VersionId);
            publications.HasOne<FareMatrixVersionEntity>().WithOne()
                .HasForeignKey<FarePublication>(p => p.VersionId).OnDelete(DeleteBehavior.Restrict);
            versions.HasIndex(v => v.VersionNumber).IsUnique();
            versions.HasIndex(v => v.Status)
                .IsUnique()
                .HasFilter(draftFilter);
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
