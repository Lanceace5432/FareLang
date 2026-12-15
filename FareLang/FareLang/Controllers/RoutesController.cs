using System.Data.Common;
using FareLang.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers;

[AllowAnonymous]
[ApiController]
[Route("api/routes")]
public sealed class RoutesController(
    IRouteData routes, IFareMatrixRepository matrices, ILogger<RoutesController> logger) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<RouteSnapshot>> Get(CancellationToken cancellationToken,
        [FromQuery] int? currentFareVersion = null)
    {
        try
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
            var matrix = await matrices.GetVersionInEffectAsync(today) ?? throw new FareMatrixUnavailableException();
            // Visible maps can check for a new publication without rebuilding every journey.
            if (currentFareVersion == matrix.VersionNumber)
                return NoContent();

            var rows = await routes.ReadAsync(cancellationToken);
            return RouteSnapshot.Build(routes.Source, matrix, rows);
        }
        catch (Exception ex) when (ex is DbException or TimeoutException or InvalidDataException
            or InvalidOperationException or InvalidCastException or OverflowException or FormatException)
        {
            // A missing view is expected before the backend team imports the feed.
            // Keep the last known client snapshot intact and never substitute demo fares.
            logger.LogWarning("Route snapshot unavailable for {Source} ({Reason}).",
                routes.Source, ex is InvalidDataException ? ex.Message : ex.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Route and fare data are temporarily unavailable.");
        }
    }
}
