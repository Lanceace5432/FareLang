using FareLang.Data;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Services;

public sealed record RouteStop(
    string RouteId, string TripId, string Vehicle, int Sequence, string StopId,
    string Name, double Lat, double Lng, decimal? CumulativeKm, string? Confidence, bool FareEligible);

public interface IRouteData
{
    string Source { get; }
    Task<IReadOnlyList<RouteStop>> ReadAsync(CancellationToken cancellationToken);
}

public static class RouteDataRegistration
{
    public static void AddRouteData(this IServiceCollection services, bool demo)
    {
        if (demo)
            services.AddSingleton<IRouteData, DemoRouteData>();
        else
            services.AddScoped<IRouteData, DatabaseRouteData>();
    }
}

internal sealed class DatabaseRouteData(FareLangDbContext db) : IRouteData
{
    public string Source => "database";

    // Read one extra row so an oversized feed is rejected, never silently truncated.
    public async Task<IReadOnlyList<RouteStop>> ReadAsync(CancellationToken cancellationToken) =>
        db.Database.IsSqlServer()
            ? await db.Set<RouteStop>().AsNoTracking().Take(RouteSnapshot.MaxReadings + 1).ToListAsync(cancellationToken)
            : await db.Database.SqlQuery<RouteStop>($"""
            SELECT route_id AS "RouteId", trip_id AS "TripId", vehicle AS "Vehicle",
                   stop_sequence AS "Sequence", stop_id AS "StopId", stop_name AS "Name",
                   latitude AS "Lat", longitude AS "Lng", cumulative_km AS "CumulativeKm",
                   confidence AS "Confidence", fare_eligible AS "FareEligible"
            FROM farelang.reviewed_route_stops
            LIMIT {RouteSnapshot.MaxReadings + 1}
            """).ToListAsync(cancellationToken);
}

internal sealed class DemoRouteData : IRouteData
{
    public string Source => "demo";

    // Synthetic trips only. No fixture is evidence of a verified route.
    public Task<IReadOnlyList<RouteStop>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rows = new List<RouteStop>();
        foreach (var (route, vehicle) in new[] { ("DEMO-M", "Modern"), ("DEMO-T", "Traditional") })
        {
            rows.Add(new(route, "out", vehicle, 1, "cubao", "Cubao", 14.6196, 121.0530, 0m, "Estimated", true));
            rows.Add(new(route, "out", vehicle, 2, "quiapo", "Quiapo", 14.5995, 120.9842, 10m, "Estimated", true));
            rows.Add(new(route, "out", vehicle, 3, "divisoria", "Divisoria", 14.6015, 120.9710, null, "Not verified", true));
        }
        return Task.FromResult<IReadOnlyList<RouteStop>>(rows);
    }
}
