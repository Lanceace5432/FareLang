using System.Text.Json.Serialization;

namespace FareLang.Services;

public sealed record PublicStop(string Id, string Name, double Lat, double Lng);

public sealed record PublicJourney(
    string OriginId, string DestinationId, string Vehicle, string RouteId,
    string Confidence, decimal? DistanceKm, decimal? RegularFare, decimal? DiscountedFare, bool FareEligible)
{
    public MapEstimate? MapEstimate { get; init; }

    // Distance confidence and fare precision are independent. The guide lists
    // the minimum and whole kilometers only. Fractional add-ons are estimates.
    public bool IsMatrixFare => FareEligible && Confidence == "Verified"
        && RegularFare.HasValue && DiscountedFare.HasValue && DistanceKm is decimal km
        && (km <= FareCalculationService.BaseDistanceKm || decimal.IsInteger(km));
}

// Independent of route coverage and eligibility. Index i quotes (i + 1) / 10 km.
public sealed record EstimateFareTable(decimal[] Regular, decimal[] Discounted);

// The explorer prices mapped metres offline. The rounded 0.1 km table loses precision.
public sealed record MapFareRates(int BaseCents, int ExtraCents)
{
    internal static MapFareRates? FromRule(FareRule rule)
    {
        // Never truncate a legacy rule that cannot be expressed in whole centavos.
        static bool Fits(decimal amount) =>
            amount > 0 && amount <= int.MaxValue / 100m && decimal.Round(amount, 2) == amount;
        return Fits(rule.BaseFare) && Fits(rule.RatePerKm)
            ? new((int)(rule.BaseFare * 100m), (int)(rule.RatePerKm * 100m))
            : null;
    }
}

public sealed record RouteSnapshot(
    string Source, int Version, DateOnly EffectiveDate,
    IReadOnlyCollection<PublicStop> Stops, IReadOnlyCollection<PublicJourney> Journeys,
    IReadOnlyDictionary<string, EstimateFareTable> EstimateFares)
{
    // A map is a visual reference even when a distance has been independently reviewed.
    public Dictionary<string, MappedPath> Paths { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MapFareRates? ModernMapRates { get; init; }
    public const int MaxReadings = 2_000;
    private const int MaxPairs = 5_000;

    public static RouteSnapshot Build(string source, FareMatrixVersion matrix, IReadOnlyList<RouteStop> rows)
    {
        if (matrix.Status != FareMatrixStatus.Published)
            throw new FareMatrixUnavailableException();
        if (rows.Count is 0 or > MaxReadings)
            throw new InvalidDataException("The route view is empty or exceeds the stop limit.");

        var stops = new Dictionary<string, PublicStop>();
        var journeys = new Dictionary<(string Origin, string Destination, string Vehicle), PublicJourney>();
        var paths = new Dictionary<string, MappedPath>();
        var remaining = MaxPairs;
        var trips = rows.GroupBy(s => (s.RouteId, s.TripId))
            .OrderBy(g => g.Key.RouteId, StringComparer.Ordinal)
            .ThenBy(g => g.Key.TripId, StringComparer.Ordinal);
        foreach (var trip in trips)
        {
            var ordered = trip.OrderBy(s => s.Sequence).ToArray();
            decimal[]? mapped = null;
            if (source == "database" && PilotMap.Match(ordered, out mapped) is { } path)
                paths.Add(trip.Key.RouteId, path);
            // Eligibility is a service decision for this direction. A partial
            // approval cannot authorize any segment of the trip.
            var eligible = ordered.All(s => s.FareEligible);
            remaining -= ordered.Length * (ordered.Length - 1) / 2;
            if (remaining < 0)
                throw new InvalidDataException("The route view exceeds the journey limit.");

            var type = ordered[0].Vehicle switch
            {
                "Traditional" => JeepneyType.Traditional,
                "Modern" => JeepneyType.Modern,
                _ => throw new InvalidDataException("Unknown jeepney type.")
            };
            if (!matrix.Rules.TryGetValue(type, out var rule) || rule == null)
                throw new InvalidFareRuleException();

            for (var i = 0; i < ordered.Length; i++)
            {
                var origin = ordered[i];
                if (origin.Vehicle != ordered[0].Vehicle || origin.Sequence < 0 ||
                    (i > 0 && origin.Sequence == ordered[i - 1].Sequence))
                    throw new InvalidDataException("Trip vehicle or stop sequence is inconsistent.");
                AddStop(stops, origin);

                // Every reading on the interval must support its confidence. A
                // missing reading, unknown label or backwards step breaks the chain.
                var rank = Rank(origin.Confidence);
                for (var j = i + 1; j < ordered.Length; j++)
                {
                    var end = ordered[j];
                    rank = Math.Min(rank, Rank(end.Confidence));
                    if (ordered[j - 1].CumulativeKm is not >= 0m ||
                        end.CumulativeKm is null || end.CumulativeKm <= ordered[j - 1].CumulativeKm)
                        rank = 0;
                    if (origin.StopId == end.StopId)
                        continue;

                    var km = rank > 0 ? end.CumulativeKm - origin.CumulativeKm : null;
                    var candidate = km is > 0m and <= 50m ? rank : 0;
                    var key = (origin.StopId, end.StopId, origin.Vehicle);
                    // A usable fare on this vehicle takes priority over a distance
                    // from another service. Never combine evidence between trips.
                    if (journeys.TryGetValue(key, out var existing))
                    {
                        var current = (existing.RegularFare.HasValue, Rank(existing.Confidence));
                        if (current.CompareTo((eligible && candidate > 0, candidate)) >= 0)
                            continue; // Ties keep the first route, trip and forward pair.
                    }

                    journeys[key] = candidate == 0
                        ? new(origin.StopId, end.StopId, origin.Vehicle, origin.RouteId,
                            "Not verified", null, null, null, eligible)
                        {
                            MapEstimate = mapped == null ? null : PilotMap.Quote(rule, mapped[j] - mapped[i])
                        }
                        : new(origin.StopId, end.StopId, origin.Vehicle, origin.RouteId,
                            candidate == 2 ? "Verified" : "Estimated", km,
                            eligible ? FareCalculationService.CalculateRouteFare(rule, km!.Value) : null,
                            eligible ? FareCalculationService.CalculateRouteFare(rule, km!.Value, FareCalculationService.PassengerDiscountRate) : null,
                            eligible);
                }
            }
        }

        if (journeys.Count == 0)
            throw new InvalidDataException("No connected stops are available.");
        return new(source, matrix.VersionNumber, matrix.EffectiveDate, stops.Values, journeys.Values,
            BuildEstimateFares(matrix))
        {
            Paths = paths,
            ModernMapRates = source == "database" ? MapFareRates.FromRule(matrix.Rules[JeepneyType.Modern]) : null
        };
    }

    internal static Dictionary<string, EstimateFareTable> BuildEstimateFares(FareMatrixVersion matrix)
    {
        const int steps = 50 * 10;
        var tables = new Dictionary<string, EstimateFareTable>();
        foreach (var type in Enum.GetValues<JeepneyType>())
        {
            if (!matrix.Rules.TryGetValue(type, out var rule) || rule == null)
                throw new InvalidFareRuleException();

            var table = new EstimateFareTable(new decimal[steps], new decimal[steps]);
            for (var i = 0; i < steps; i++)
            {
                var km = (i + 1) / 10m;
                table.Regular[i] = FareCalculationService.CalculateRouteFare(rule, km);
                table.Discounted[i] = FareCalculationService.CalculateRouteFare(
                    rule, km, FareCalculationService.PassengerDiscountRate);
            }
            tables.Add(type.ToString(), table);
        }
        return tables;
    }

    private static int Rank(string? confidence) => confidence switch
    {
        "Verified" => 2,
        "Estimated" => 1,
        _ => 0
    };

    private static void AddStop(Dictionary<string, PublicStop> stops, RouteStop row)
    {
        // The view supplies NCR stops. Reject coordinates outside the map envelope.
        static bool Invalid(string text) => string.IsNullOrWhiteSpace(text) || text.Length > 128;
        if (Invalid(row.RouteId) || Invalid(row.TripId) || Invalid(row.StopId) || Invalid(row.Name)
            || row.Lat is not (>= 14.35 and <= 14.785) || row.Lng is not (>= 120.93 and <= 121.15))
            throw new InvalidDataException("Invalid stop metadata.");
        var stop = new PublicStop(row.StopId, row.Name, row.Lat, row.Lng);
        if (!stops.TryAdd(row.StopId, stop) && stops[row.StopId] != stop)
            throw new InvalidDataException("Conflicting stop names or coordinates.");
    }
}
