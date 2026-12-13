using FareLang.Data;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Services
{
    public sealed class PostgresRouteDataProvider : IRouteDataProvider
    {
        private readonly FareLangDbContext _db;

        public PostgresRouteDataProvider(FareLangDbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<IReadOnlyList<TripStop>> GetCandidateStopsAsync(
            string? originStopId,
            string? destinationStopId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(originStopId) ||
                string.IsNullOrWhiteSpace(destinationStopId) ||
                originStopId == destinationStopId)
            {
                return Array.Empty<TripStop>();
            }

            // The historic PUJ prefix identifies candidates only. This feed supplies
            // neither jeepney type eligibility nor verified cumulative distances.
            return await _db.Database.SqlQuery<TripStop>($"""
                SELECT t.route_id AS "RouteId", t.trip_id AS "TripId",
                       st.stop_id AS "StopId", st.stop_sequence AS "StopSequence",
                       CAST(NULL AS numeric) AS "VerifiedCumulativeDistanceKm"
                FROM public.stop_times AS st
                JOIN public.trips AS t ON t.trip_id = st.trip_id
                JOIN public.routes AS r ON r.route_id = t.route_id
                JOIN public.stops AS s ON s.stop_id = st.stop_id
                WHERE st.stop_id IN ({originStopId}, {destinationStopId})
                  AND substr(t.route_id, 1, 9) = 'LTFRB_PUJ'
                  AND EXISTS (
                      SELECT 1
                      FROM public.stop_times AS other
                      JOIN public.stops AS os ON os.stop_id = other.stop_id
                      WHERE other.trip_id = st.trip_id
                        AND other.stop_id IN ({originStopId}, {destinationStopId})
                        AND other.stop_id <> st.stop_id
                  )
                ORDER BY t.route_id, t.trip_id, st.stop_sequence, st.stop_id
                """).ToListAsync(cancellationToken);
        }
    }
}
