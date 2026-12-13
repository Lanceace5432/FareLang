namespace FareLang.Services
{
    /// <summary>
    /// One stop_times occurrence with its route ID from trips. Supply a cumulative
    /// reading only when verified in kilometers for this trip and stop sequence.
    /// </summary>
    public sealed record TripStop(
        string RouteId,
        string TripId,
        string StopId,
        int StopSequence,
        decimal? VerifiedCumulativeDistanceKm = null
    );
}
