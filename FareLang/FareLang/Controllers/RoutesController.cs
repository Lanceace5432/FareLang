using System.Data.Common;
using FareLang.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers;

[AllowAnonymous]
[ApiController]
[Route("api/routes")]
public sealed class RoutesController(
    IRouteSnapshotService snapshots, ILogger<RoutesController> logger) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<RouteSnapshot>> Get(CancellationToken cancellationToken,
        [FromQuery] int? currentFareVersion = null)
    {
        try
        {
            var snapshot = await snapshots.GetAsync(currentFareVersion, cancellationToken);
            return snapshot is null ? NoContent() : snapshot;
        }
        catch (NoRoutesAvailableException)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                type: "urn:farelang:no-routes", title: "No routes are available yet.");
        }
        catch (Exception ex) when (ex is FareMatrixUnavailableException or InvalidFareRuleException)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                type: "urn:farelang:no-fares", title: "Fares are temporarily unavailable.");
        }
        catch (Exception ex) when (ex is DbException or TimeoutException or InvalidDataException
            or InvalidOperationException or InvalidCastException or OverflowException or FormatException)
        {
            // A missing view is expected before the backend team imports the feed.
            // Keep the last known client snapshot intact and never substitute demo fares.
            logger.LogWarning("Route snapshot unavailable for {Source} ({Reason}).",
                snapshots.Source, ex is InvalidDataException ? ex.Message : ex.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Route and fare data are temporarily unavailable.");
        }
    }
}
