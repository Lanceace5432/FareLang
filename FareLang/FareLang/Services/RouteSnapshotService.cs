namespace FareLang.Services;

public sealed class NoRoutesAvailableException : InvalidOperationException
{
    public NoRoutesAvailableException() : base("No routes are available yet.") { }
}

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
        if (rows.Count == 0) throw new NoRoutesAvailableException();
        return RouteSnapshot.Build(Source, matrix, rows);
    }
}
