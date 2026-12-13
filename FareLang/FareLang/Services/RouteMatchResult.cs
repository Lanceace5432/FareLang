namespace FareLang.Services
{
    public enum RouteMatchStatus
    {
        NoMatch,
        DistanceUnavailable,
        Matched
    }

    public sealed record RouteMatchResult
    {
        public static RouteMatchResult NoMatch { get; } = new();

        public RouteMatchStatus Status { get; }
        public bool IsMatch => Status != RouteMatchStatus.NoMatch;
        public string? RouteId { get; }
        public string? TripId { get; }
        public int? BoardingSequence { get; }
        public int? AlightingSequence { get; }
        public decimal? DistanceKm { get; }

        private RouteMatchResult()
        {
            Status = RouteMatchStatus.NoMatch;
        }

        internal RouteMatchResult(
            TripStop boarding, TripStop alighting, decimal? distanceKm)
        {
            RouteId = boarding.RouteId;
            TripId = boarding.TripId;
            BoardingSequence = boarding.StopSequence;
            AlightingSequence = alighting.StopSequence;
            DistanceKm = distanceKm;
            Status = distanceKm.HasValue
                ? RouteMatchStatus.Matched
                : RouteMatchStatus.DistanceUnavailable;
        }
    }
}
