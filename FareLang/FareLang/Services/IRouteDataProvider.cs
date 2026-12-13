namespace FareLang.Services
{
    public interface IRouteDataProvider
    {
        /// <summary>
        /// Returns both endpoints' occurrences on shared candidate trips in either
        /// direction. RouteMatchingService.Match decides boarding and alighting order.
        /// </summary>
        Task<IReadOnlyList<TripStop>> GetCandidateStopsAsync(
            string? originStopId,
            string? destinationStopId,
            CancellationToken cancellationToken = default);
    }
}
