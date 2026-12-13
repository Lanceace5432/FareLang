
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

            modelBuilder.Entity<FareMatrixVersionEntity>()
                .HasIndex(v => v.VersionNumber)
                .IsUnique();

            modelBuilder.Entity<FareRuleEntity>()
                .HasIndex(r => new
                {
                    r.FareMatrixVersionEntityId,
                    r.JeepneyType
                })
                .IsUnique();

            modelBuilder.Entity<FareMatrixVersionEntity>()
                .HasMany(v => v.Rules)
                .WithOne()
                .HasForeignKey(r => r.FareMatrixVersionEntityId);
        }
    }
}
