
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

        public DbSet<ReportTicketEntity> ReportTickets => Set<ReportTicketEntity>();

        protected override void OnModelCreating(
            ModelBuilder modelBuilder)
        {
            modelBuilder.HasDefaultSchema("farelang");

            modelBuilder.Entity<ReportTicketEntity>()
                .Property(t => t.Status).HasConversion<string>();

            var versions = modelBuilder.Entity<FareMatrixVersionEntity>();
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
