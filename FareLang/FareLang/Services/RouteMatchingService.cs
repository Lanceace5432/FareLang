namespace FareLang.Services
{
    public sealed class RouteMatchingService
    {
        /// <summary>
        /// Match exact stop IDs using the earliest boarding and first subsequent
        /// alighting on each trip. Prefer trips with a verified distance, breaking
        /// ties by route ID and then trip ID in ordinal order.
        /// </summary>
        public RouteMatchResult Match(
            string originStopId,
            string destinationStopId,
            IEnumerable<TripStop> tripStops)
        {
            ArgumentNullException.ThrowIfNull(tripStops);

            if (string.IsNullOrWhiteSpace(originStopId) ||
                string.IsNullOrWhiteSpace(destinationStopId) ||
                originStopId == destinationStopId)
            {
                return RouteMatchResult.NoMatch;
            }

            var trips = tripStops
                .Where(stop => stop.StopId == originStopId || stop.StopId == destinationStopId)
                .Where(stop => !string.IsNullOrWhiteSpace(stop.RouteId) &&
                               !string.IsNullOrWhiteSpace(stop.TripId))
                .GroupBy(stop => (stop.RouteId, stop.TripId))
                .OrderBy(trip => trip.Key.RouteId, StringComparer.Ordinal)
                .ThenBy(trip => trip.Key.TripId, StringComparer.Ordinal);

            RouteMatchResult? withoutDistance = null;
            foreach (var trip in trips)
            {
                var boarding = trip
                    .Where(stop => stop.StopId == originStopId)
                    .MinBy(stop => stop.StopSequence);

                if (boarding == null)
                    continue;

                var alighting = trip
                    .Where(stop => stop.StopId == destinationStopId &&
                                   stop.StopSequence > boarding.StopSequence)
                    .MinBy(stop => stop.StopSequence);

                if (alighting == null)
                    continue;

                if (boarding.VerifiedCumulativeDistanceKm is decimal start &&
                    alighting.VerifiedCumulativeDistanceKm is decimal end &&
                    start >= 0m && end > start)
                {
                    return new RouteMatchResult(boarding, alighting, end - start);
                }

                withoutDistance ??= new RouteMatchResult(boarding, alighting, null);
            }

            return withoutDistance ?? RouteMatchResult.NoMatch;
        }
    }
}
