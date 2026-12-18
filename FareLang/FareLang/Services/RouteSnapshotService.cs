namespace FareLang.Services;

public interface IRouteSnapshotService
{
    string Source { get; }
    Task<RouteSnapshot?> GetAsync(int? currentFareVersion, CancellationToken cancellationToken);
}

public sealed class RouteSnapshotService(IRouteData routes, IFareMatrixReader matrices) : IRouteSnapshotService
{
    public string Source => routes.Source;

    public async Task<RouteSnapshot?> GetAsync(int? currentFareVersion, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        var matrix = await matrices.GetVersionInEffectAsync(today) ?? throw new FareMatrixUnavailableException();

        // Visible maps can check for a new publication without rebuilding every journey.
        if (currentFareVersion == matrix.VersionNumber)
            return null;

        var rows = await routes.ReadAsync(cancellationToken);
        return RouteSnapshot.Build(Source, matrix, rows);
    }
}
