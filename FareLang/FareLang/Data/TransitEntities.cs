namespace FareLang.Data;

public sealed class TransitRoute
{
    public required string RouteId { get; set; }
    public required string RouteLongName { get; set; }
    public string? RouteDesc { get; set; }
}

public sealed class TransitTrip
{
    public required string TripId { get; set; }
    public required string RouteId { get; set; }
}

public sealed class TransitStop
{
    public required string StopId { get; set; }
    public required string StopName { get; set; }
    public double StopLat { get; set; }
    public double StopLon { get; set; }
}

public sealed class StopTime
{
    public required string TripId { get; set; }
    public int StopSequence { get; set; }
    public required string StopId { get; set; }
}

public sealed class TripDistanceReading
{
    public required string RouteId { get; set; }
    public required string TripId { get; set; }
    public required string TripFingerprint { get; set; }
    public int StopSequence { get; set; }
    public required string StopId { get; set; }
    public decimal CumulativeKm { get; set; }
    public required string Confidence { get; set; }
    public required string Source { get; set; }
    public required string Method { get; set; }
    public string? IndependentSource { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? ValidUntil { get; set; }
}

public sealed class TripServiceReview
{
    public required string RouteId { get; set; }
    public required string TripId { get; set; }
    public required string TripFingerprint { get; set; }
    public required string OperatorName { get; set; }
    public required string VehicleClass { get; set; }
    public bool ServiceActive { get; set; }
    public bool FareEligible { get; set; }
    public required string Source { get; set; }
    public required string ReviewedBy { get; set; }
    public DateTime ReviewedAt { get; set; }
    public DateTime ValidUntil { get; set; }
}
