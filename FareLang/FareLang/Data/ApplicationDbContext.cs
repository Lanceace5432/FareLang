using FareLang.Services;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Data;

// SQL Server adds reviewed route data and storage precision to the shared fare model.
public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : FareLangDbContext(options)
{
    public DbSet<RouteStop> ReviewedRouteStops => Set<RouteStop>();

    // Effective dates strictly increase on publication. Hold the published range
    // through commit so another writer cannot advance it after this comparison.
    public async Task LockPublicationAsync(DateOnly? expectedDate)
    {
        if (!Database.IsSqlServer()) return; // SQLite test transactions already serialize writers.
        if (Database.CurrentTransaction is null)
            throw new InvalidOperationException("Publication requires a transaction.");

        var latest = await Database.SqlQuery<DateOnly?>($"""
            SELECT MAX([EffectiveDate]) AS [Value]
            FROM [farelang].[FareMatrixVersions] WITH (UPDLOCK, HOLDLOCK)
            WHERE [Status] = {(int)FareMatrixStatus.Published}
            """).SingleAsync();
        if (latest != expectedDate) throw new FareDraftConflictException();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigureFares(modelBuilder, $"[Status] = {(int)FareMatrixStatus.Draft}");

        var versions = modelBuilder.Entity<FareMatrixVersionEntity>();
        versions.Property(v => v.CreatedAtUtc).HasPrecision(6);
        versions.Property(v => v.UpdatedAtUtc).HasPrecision(6);
        modelBuilder.Entity<FarePublication>().Property(p => p.PublishedAtUtc).HasPrecision(6);

        var rules = modelBuilder.Entity<FareRuleEntity>();
        rules.Property(r => r.BaseFare).HasPrecision(18, 2);
        rules.Property(r => r.RatePerKm).HasPrecision(18, 2);

        // This projection is read-only. Its distance may be withheld even when readings exist.
        var stops = modelBuilder.Entity<RouteStop>();
        stops.HasNoKey().ToView("reviewed_route_stops", "farelang");
        stops.Property(s => s.RouteId).HasColumnName("route_id");
        stops.Property(s => s.TripId).HasColumnName("trip_id");
        stops.Property(s => s.Vehicle).HasColumnName("vehicle");
        stops.Property(s => s.Sequence).HasColumnName("stop_sequence");
        stops.Property(s => s.StopId).HasColumnName("stop_id");
        stops.Property(s => s.Name).HasColumnName("stop_name");
        stops.Property(s => s.Lat).HasColumnName("latitude");
        stops.Property(s => s.Lng).HasColumnName("longitude");
        stops.Property(s => s.CumulativeKm).HasColumnName("cumulative_km").HasPrecision(18, 9);
        stops.Property(s => s.Confidence).HasColumnName("confidence");
        stops.Property(s => s.FareEligible).HasColumnName("fare_eligible");

        // Isolated SQLite fixtures supply their own route projection, without the SQL Server DDL.
        if (Database.IsSqlServer())
            TransitModel.Configure(modelBuilder);
    }
}
