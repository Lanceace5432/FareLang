using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FareLang.Data;
using FareLang.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FareLang.Tests;

public sealed class RouteSnapshotTests
{
    private static readonly FareMatrixVersion Matrix = new(
        4, new DateOnly(2020, 1, 1), FareMatrixStatus.Published, "Test", "Test",
        new Dictionary<JeepneyType, FareRule>
        {
            [JeepneyType.Modern] = new(17m, 2.4m),
            [JeepneyType.Traditional] = new(14m, 2m)
        });

    private static RouteStop Stop(string id, int sequence, decimal? km, string? confidence = "Verified") =>
        new("R", "outbound", "Modern", sequence, id, id, 14.60, 121.04, km, confidence, true);

    private static RouteStop[] UnreviewedPilot()
    {
        using var stream = typeof(RouteSnapshot).Assembly.GetManifestResourceStream("FareLang.PilotMap.json");
        using var data = JsonDocument.Parse(stream!);
        return data.RootElement.GetProperty("trips").EnumerateArray().SelectMany(trip =>
            trip.GetProperty("stops").EnumerateArray().Select((s, i) => new RouteStop(
                trip.GetProperty("routeId").GetString()!, trip.GetProperty("tripId").GetString()!, "Modern",
                i + 1, s.GetProperty("id").GetString()!, s.GetProperty("name").GetString()!,
                s.GetProperty("lat").GetDouble(), s.GetProperty("lng").GetDouble(),
                null, "Not verified", false))).ToArray();
    }

    [Fact]
    public void PathsRequireTheExactDirectionAndRemainSeparateFromReviewedKilometers()
    {
        var rows = UnreviewedPilot();
        Assert.Empty(RouteSnapshot.Build("demo", Matrix, rows).Paths);
        var result = RouteSnapshot.Build("database", Matrix, rows);
        Assert.Equal(2, result.Paths.Count);
        foreach (var group in rows.GroupBy(r => r.RouteId))
        {
            var path = result.Paths[group.Key];
            Assert.Equal(group.Select(r => r.StopId), path.StopIds);
            Assert.Equal(group.Count() - 1, path.Legs.Length);
            Assert.All(path.Legs, leg => Assert.True(leg.Length >= 2));
        }
        rows[0] = rows[0] with { Confidence = "Verified", CumulativeKm = 0m };
        Assert.Equal(2, RouteSnapshot.Build("database", Matrix, rows).Paths.Count);
        rows[1] = rows[1] with { Lat = 14.65 };
        Assert.Single(RouteSnapshot.Build("database", Matrix, rows).Paths);
    }

    [Fact]
    public void PilotMapPricesEveryPairWithoutChangingReviews()
    {
        var rows = UnreviewedPilot();
        var pairs = RouteSnapshot.Build("database", Matrix, rows).Journeys;
        Assert.Equal(157, pairs.Count);
        Assert.All(pairs, j =>
        {
            Assert.NotNull(j.MapEstimate);
            Assert.False(j.IsMatrixFare);
            Assert.False(j.FareEligible);
            Assert.Equal("Not verified", j.Confidence);
            Assert.Null(j.RegularFare);
            Assert.Null(j.DiscountedFare);
            Assert.Null(j.DistanceKm);
        });
        Assert.Equal(36, pairs.Count(j => j.MapEstimate!.DistanceKm < 1m));
        MapEstimate? Estimate(int i, int j) => Assert.Single(pairs, p =>
            p.OriginId == rows[i].StopId && p.DestinationId == rows[j].StopId).MapEstimate;
        Assert.Equal(new MapEstimate(11.997m, 36.25m, 29m), Estimate(0, 13));
        Assert.Equal(new MapEstimate(11.473m, 35m, 28m), Estimate(14, 25));
        Assert.Equal(new MapEstimate(.407m, 17m, 13.50m), Estimate(7, 8));
        var next = Matrix with { Rules = new Dictionary<JeepneyType, FareRule>(Matrix.Rules)
            { [JeepneyType.Modern] = new(21m, 3m) } };
        Assert.Equal(21m, RouteSnapshot.Build("database", next, rows).Journeys
            .First(j => j.MapEstimate!.DistanceKm < 1m).MapEstimate!.RegularFare);
    }

    [Fact]
    public void MapRequiresExactUnreviewedDirectionAndYieldsToReviewedData()
    {
        var rows = UnreviewedPilot();
        foreach (var change in new[] { rows[3] with { Lat = 14.65 }, rows[3] with { StopId = "changed" },
            rows[3] with { CumulativeKm = 6m, Confidence = "Verified" } })
        {
            var trips = RouteSnapshot.Build("database", Matrix, [.. rows[..3], change, .. rows[4..]]);
            Assert.Equal(66, trips.Journeys.Count(j => j.MapEstimate != null));
        }
        var reviewed = rows[..14].Select((s, i) => s with
            { CumulativeKm = i, Confidence = "Verified", FareEligible = true }).ToArray();
        Assert.All(RouteSnapshot.Build("database", Matrix, reviewed).Journeys, j =>
        {
            Assert.True(j.IsMatrixFare);
            Assert.Null(j.MapEstimate);
        });
        Assert.All(RouteSnapshot.Build("demo", Matrix, rows).Journeys, j => Assert.Null(j.MapEstimate));
    }

    [Fact]
    public void ModernMapRatesKeepExactCentavosOrWithholdUnsupportedRules()
    {
        MapFareRates? ReadRates(decimal minimum, decimal extra)
        {
            var matrix = Matrix with
            {
                Rules = new Dictionary<JeepneyType, FareRule>(Matrix.Rules)
                {
                    [JeepneyType.Modern] = new(minimum, extra)
                }
            };
            return RouteSnapshot.Build("database", matrix, [Stop("A", 1, null), Stop("B", 2, null)])
                .ModernMapRates;
        }

        Assert.Equal(new MapFareRates(1713, 237), ReadRates(17.13m, 2.37m));
        Assert.Null(ReadRates(17.135m, 2.37m));
        Assert.Null(ReadRates(17.13m, 2.375m));
        Assert.Null(ReadRates(17.13m, int.MaxValue));
    }

    [Fact]
    public void EstimateTablesUsePublishedRatesWithoutApprovingOrAddingJourneys()
    {
        var matrix = Matrix with
        {
            Rules = new Dictionary<JeepneyType, FareRule>(Matrix.Rules)
            {
                [JeepneyType.Traditional] = new(15.25m, 1.25m)
            }
        };
        var snapshot = RouteSnapshot.Build("database", matrix, [
            Stop("A", 1, null) with { FareEligible = false }, Stop("B", 2, null)
        ]);
        var trip = Assert.Single(snapshot.Journeys);
        Assert.False(trip.FareEligible);
        Assert.Null(trip.RegularFare);
        Assert.Null(trip.DiscountedFare);

        var table = snapshot.EstimateFares["Traditional"];
        Assert.Equal(15.25m, table.Regular[0]); // 0.1 km
        Assert.Equal(12.25m, table.Discounted[3]); // 0.4 km
        Assert.Equal(15.25m, table.Regular[39]); // 4 km
        Assert.Equal(15.50m, table.Regular[40]); // 4.1 km
        Assert.Equal(12.25m, table.Discounted[40]); // Discount before rounding
        Assert.Equal(72.75m, table.Regular[499]); // 50 km
        Assert.Equal(58.25m, table.Discounted[499]);
    }

    [Theory]
    [InlineData("Estimated")]
    [InlineData("Verified")]
    public void DistanceAloneCannotAuthorizeAnyFareOnAPartiallyApprovedTrip(string confidence)
    {
        var snapshot = RouteSnapshot.Build("database", Matrix, [
            Stop("A", 1, 0, confidence), Stop("B", 2, 4, confidence),
            Stop("C", 3, 7, confidence) with { FareEligible = false },
            Stop("C", 1, 0) with { TripId = "return" }, Stop("A", 2, 8) with { TripId = "return" }
        ]);
        var outbound = snapshot.Journeys.Where(j => j.OriginId != "C").ToArray();
        Assert.Equal(3, outbound.Length);
        Assert.All(outbound, j =>
        {
            Assert.Equal(confidence, j.Confidence);
            Assert.NotNull(j.DistanceKm);
            Assert.False(j.FareEligible);
            Assert.Null(j.RegularFare);
            Assert.Null(j.DiscountedFare);
        });
        var inbound = Assert.Single(snapshot.Journeys, j => j.OriginId == "C");
        Assert.True(inbound.FareEligible);
        Assert.Equal(26.50m, inbound.RegularFare);
    }

    [Fact]
    public void MatchIsDirectionalAndNeverJoinsSeparateTrips()
    {
        var a = Stop("A", 1, 2);
        var b = Stop("B", 2, 9);
        var snapshot = RouteSnapshot.Build("database", Matrix, [
            b, a, Stop("C", 3, 12) with { TripId = "another" }
        ]);
        var journey = Assert.Single(snapshot.Journeys);
        Assert.Equal(("A", "B", "Verified"), (journey.OriginId, journey.DestinationId, journey.Confidence));
        Assert.Equal(7m, journey.DistanceKm);
        Assert.True(journey.IsMatrixFare);
        Assert.Equal(24.25m, journey.RegularFare);
        Assert.Equal(19.25m, journey.DiscountedFare);
    }

    [Fact]
    public void ReverseJourneyIsPricedOnlyFromTheExplicitReturnTrip()
    {
        var outbound = new[] { Stop("A", 1, 0), Stop("B", 2, 7) };
        var before = RouteSnapshot.Build("database", Matrix, outbound);
        Assert.DoesNotContain(before.Journeys, j => j.OriginId == "B");

        var after = RouteSnapshot.Build("database", Matrix, [
            .. outbound,
            Stop("B", 1, 2) with { TripId = "return" },
            Stop("A", 2, 10, "Estimated") with { TripId = "return" }
        ]);

        Assert.Equal(2, after.Journeys.Count);
        Assert.Contains(Assert.Single(before.Journeys), after.Journeys);
        var inbound = Assert.Single(after.Journeys, j => j.OriginId == "B" && j.DestinationId == "A");
        Assert.Equal("Estimated", inbound.Confidence);
        Assert.False(inbound.IsMatrixFare);
        Assert.Equal(8m, inbound.DistanceKm);
        Assert.Equal(26.50m, inbound.RegularFare);
        Assert.Equal(21.25m, inbound.DiscountedFare);
    }

    [Fact]
    public void ReturnUsesItsOwnBoardingStopEvenWhenBothPlatformsShareAName()
    {
        var start = Stop("A", 1, 0);
        var arrival = Stop("B-in", 2, 7) with { Name = "Terminal" };
        var departure = Stop("B-out", 1, null, "Not verified") with
        {
            Name = "Terminal", TripId = "return", Lat = 14.61
        };
        var end = start with { TripId = "return", Sequence = 2, CumulativeKm = null };

        var snapshot = RouteSnapshot.Build("database", Matrix, [end, arrival, start, departure]);

        Assert.Equal(3, snapshot.Stops.Count);
        Assert.Equal(2, snapshot.Journeys.Count);
        var outbound = Assert.Single(snapshot.Journeys, j => j.OriginId == "A");
        Assert.Equal("B-in", outbound.DestinationId);
        Assert.Equal(7m, outbound.DistanceKm);
        Assert.Equal(24.25m, outbound.RegularFare);
        var inbound = Assert.Single(snapshot.Journeys, j => j.DestinationId == "A");
        Assert.Equal("B-out", inbound.OriginId);
        Assert.Equal("Not verified", inbound.Confidence);
        Assert.Null(inbound.DistanceKm);
        Assert.Null(inbound.RegularFare);
        Assert.Null(inbound.DiscountedFare);
    }

    [Theory]
    [InlineData(6, "Estimated", "Estimated")]
    [InlineData(6, "Not verified", "Not verified")]
    [InlineData(6, "Unknown", "Not verified")]
    [InlineData(6, null, "Not verified")]
    [InlineData(null, "Verified", "Not verified")]
    [InlineData(-1, "Verified", "Not verified")]
    [InlineData(2, "Verified", "Not verified")]
    [InlineData(10, "Verified", "Not verified")]
    public void WeakestReadingControlsWholeInterval(int? middle, string? label, string expected)
    {
        var result = RouteSnapshot.Build("database", Matrix, [
            Stop("A", 1, 2), Stop("B", 2, middle, label), Stop("C", 3, 9)
        ]);
        var journey = Assert.Single(result.Journeys, j => j.OriginId == "A" && j.DestinationId == "C");
        Assert.Equal(expected, journey.Confidence);
        Assert.Equal(expected == "Estimated" ? 7m : (decimal?)null, journey.DistanceKm);
        Assert.Equal(expected == "Estimated" ? 24.25m : (decimal?)null, journey.RegularFare);
        Assert.Equal(expected == "Estimated" ? 19.25m : (decimal?)null, journey.DiscountedFare);
    }

    [Fact]
    public void EligibleJourneyWinsWithoutBorrowingAnotherTripsBetterDistance()
    {
        var a = Stop("A", 1, 0);
        var b = Stop("B", 2, 7);
        foreach (var route in new[] { "First", "ZLast" })
        {
            var result = RouteSnapshot.Build("database", Matrix, [
                a with { FareEligible = false }, b,
                a with { RouteId = route }, b with { RouteId = route, CumulativeKm = 8, Confidence = "Estimated" }
            ]);
            var journey = Assert.Single(result.Journeys);
            Assert.Equal(route, journey.RouteId);
            Assert.Equal("Estimated", journey.Confidence);
            Assert.Equal(8m, journey.DistanceKm);
            Assert.Equal(26.50m, journey.RegularFare);
            Assert.Equal(21.25m, journey.DiscountedFare);
        }
    }

    [Fact]
    public void BestEvidenceWinsSeparatelyForEachVehicle()
    {
        var a = Stop("A", 1, 0);
        var b = Stop("B", 2, 6);
        var result = RouteSnapshot.Build("database", Matrix, [
            a with { RouteId = "E" }, b with { RouteId = "E", Confidence = "Estimated" },
            a, b, a with { Vehicle = "Traditional", RouteId = "T" },
            b with { Vehicle = "Traditional", RouteId = "T", Confidence = "Estimated" }
        ]);
        Assert.Equal(2, result.Journeys.Count);
        var modern = Assert.Single(result.Journeys, j => j.Vehicle == "Modern");
        Assert.Equal("R", modern.RouteId);
        Assert.Equal("Verified", modern.Confidence);
        Assert.Equal(21.75m, modern.RegularFare);
        var traditional = Assert.Single(result.Journeys, j => j.Vehicle == "Traditional");
        Assert.Equal("Estimated", traditional.Confidence);
        Assert.Equal(18m, traditional.RegularFare);
    }

    [Theory]
    [InlineData(-0.5, false)]
    [InlineData(0, false)]
    [InlineData(0.001, true)]
    [InlineData(0.999, true)]
    [InlineData(1, true)]
    [InlineData(50, true)]
    [InlineData(50.5, false)]
    public void UnsupportedDistanceNeverProducesAPrice(double km, bool supported)
    {
        var result = RouteSnapshot.Build("database", Matrix, [Stop("A", 1, 0), Stop("B", 2, (decimal)km)]);
        var journey = Assert.Single(result.Journeys);
        Assert.Equal(supported ? "Verified" : "Not verified", journey.Confidence);
        Assert.Equal(supported ? (decimal)km : (decimal?)null, journey.DistanceKm);
        Assert.Equal(supported, journey.RegularFare.HasValue);
        Assert.Equal(supported, journey.DiscountedFare.HasValue);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    public void All157SyntheticJourneysRequireReviewedDistancesAndTheirOwnServiceApproval(
        bool reviewed, bool outboundEligible, bool returnEligible)
    {
        // Fictional readings with the pilot's stop counts and one shared terminal.
        RouteStop[] Trip(string id, bool eligible, decimal[] readings) =>
            readings.Select((km, i) =>
            {
                var shared = id == "out" ? i == 0 : i == readings.Length - 1;
                return Stop(shared ? "Hub" : id + i, i + 1, reviewed ? km : null,
                    reviewed ? "Verified" : "Not verified") with { TripId = id, FareEligible = eligible };
            }).ToArray();
        var outbound = Trip("out", outboundEligible,
            [0, .30m, .61m, .93m, 1.23m, 1.50m, 1.82m, 2.75m, 4.12m, 5.95m, 7.84m, 8.65m, 10.13m, 11.82m]);
        var inbound = Trip("back", returnEligible,
            [0, 4.85m, 5.83m, 6.54m, 7.15m, 7.52m, 7.79m, 8.11m, 8.38m, 8.75m, 9.05m, 10.68m]);

        var snapshot = RouteSnapshot.Build("database", Matrix, [.. outbound, .. inbound]);
        var pairs = snapshot.Journeys.ToDictionary(j => (j.OriginId, j.DestinationId));
        Assert.Equal(25, snapshot.Stops.Count);
        Assert.Equal(157, pairs.Count);
        Assert.Equal(reviewed ? 36 : 0, pairs.Values.Count(j => j.DistanceKm < 1m));
        static decimal RoundFare(decimal fare) => Math.Round(fare * 4m, MidpointRounding.AwayFromZero) / 4m;
        foreach (var trip in new[] { outbound, inbound })
        foreach (var from in trip)
        foreach (var to in trip.Skip(from.Sequence))
        {
            var journey = pairs[(from.StopId, to.StopId)];
            var km = to.CumulativeKm - from.CumulativeKm;
            Assert.Equal(km, journey.DistanceKm);
            Assert.Equal(from.Confidence, journey.Confidence);
            Assert.Equal(from.FareEligible, journey.FareEligible);
            Assert.Equal(from.FareEligible && km.HasValue && (km <= 4m || km % 1m == 0m), journey.IsMatrixFare);
            decimal? subtotal = km.HasValue && from.FareEligible ? 17m + 2.4m * Math.Max(0m, km.Value - 4m) : null;
            Assert.Equal(subtotal.HasValue ? RoundFare(subtotal.Value) : (decimal?)null, journey.RegularFare);
            Assert.Equal(subtotal.HasValue ? RoundFare(subtotal.Value * .8m) : (decimal?)null, journey.DiscountedFare);
        }
    }

    [Fact]
    public void RepeatedStopsUseFirstForwardPairAtEqualConfidence()
    {
        var result = RouteSnapshot.Build("database", Matrix, [
            Stop("A", 1, 0), Stop("B", 2, 4), Stop("A", 3, 7), Stop("B", 4, 12)
        ]);
        Assert.Equal(2, result.Journeys.Count);
        Assert.Equal(4m, Assert.Single(result.Journeys, j => j.OriginId == "A").DistanceKm);
        Assert.Equal(3m, Assert.Single(result.Journeys, j => j.OriginId == "B").DistanceKm);
    }

    [Fact]
    public void InvalidOrOversizedSnapshotsAreRejected()
    {
        var a = Stop("A", 1, 0);
        var b = Stop("B", 2, 6);
        foreach (var invalid in new[] { b with { Vehicle = "Bus" }, b with { Sequence = 1 },
            b with { Lat = double.NaN }, b with { Lng = -71 }, b with { StopId = "A" } })
            Assert.Throws<InvalidDataException>(() => RouteSnapshot.Build("database", Matrix, [a, invalid]));
        var tooManyPairs = Enumerable.Range(0, 101).Select(i => Stop($"S{i}", i, i)).ToArray();
        Assert.Throws<InvalidDataException>(() => RouteSnapshot.Build("database", Matrix, tooManyPairs));
        Assert.Throws<InvalidDataException>(() => RouteSnapshot.Build("database", Matrix,
            Enumerable.Repeat(a, RouteSnapshot.MaxReadings + 1).ToArray()));
        Assert.Throws<FareMatrixUnavailableException>(() =>
            RouteSnapshot.Build("database", Matrix with { Status = FareMatrixStatus.Draft }, [a, b]));
    }

    [Fact]
    public async Task DemoIsExplicitAndNeedsNoDatabase()
    {
        await using var app = CreateHost(null);
        await app.StartAsync();
        using var client = app.GetTestClient();
        var snapshot = await client.GetFromJsonAsync<RouteSnapshot>("/api/routes");
        Assert.Equal("demo", snapshot!.Source);
        Assert.Null(snapshot.ModernMapRates);
        Assert.Equal(3, snapshot.Stops.Count);
        Assert.Equal(6, snapshot.Journeys.Count);
        Assert.DoesNotContain(snapshot.Journeys, j => j.Confidence == "Verified");
        Assert.Contains(snapshot.Journeys, j => j.Vehicle == "Modern" && j.Confidence == "Estimated");
        Assert.Contains(snapshot.Journeys, j => j.Vehicle == "Traditional" && j.Confidence == "Not verified");
    }

    [Theory]
    [InlineData("/api/routes")]
    [InlineData("/api/fares")]
    public async Task MissingPublicationReturnsAnActionableErrorWithoutDemoPrices(string endpoint)
    {
        await using var app = CreateHost(null, []);
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var response = await client.GetAsync(endpoint);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("urn:farelang:no-fares", body.GetProperty("type").GetString());
        Assert.False(body.TryGetProperty("estimateFares", out _));
    }

    [Fact]
    public async Task MissingViewFailsSafelyAndRealQueryReadsOnlyPublishedFields()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var app = CreateHost(connection);
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var missing = await client.GetAsync("/api/routes");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, missing.StatusCode);
        Assert.DoesNotContain("route_stops", await missing.Content.ReadAsStringAsync());

        await using var command = connection.CreateCommand();
        command.CommandText = """
            ATTACH DATABASE ':memory:' AS farelang;
            CREATE TABLE farelang.reviewed_route_stops (
                route_id TEXT, trip_id TEXT, vehicle TEXT, stop_sequence INTEGER, stop_id TEXT,
                stop_name TEXT, latitude REAL, longitude REAL, cumulative_km NUMERIC, confidence TEXT,
                fare_eligible INTEGER NOT NULL);
            INSERT INTO farelang.reviewed_route_stops VALUES
                ('M', 'private-trip', 'Modern', 2, 'B', 'End', 14.61, 121.04, 7, 'Verified', 1),
                ('M', 'private-trip', 'Modern', 1, 'A', 'Start', 14.60, 121.04, 0, 'Verified', 1);
            """;
        await command.ExecuteNonQueryAsync();
        using var response = await client.GetAsync("/api/routes?distanceKm=2&regularFare=0");
        response.EnsureSuccessStatusCode();
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private-trip", text);
        Assert.Contains("\"distanceKm\":7", text);
        using var json = JsonDocument.Parse(text);
        var rates = json.RootElement.GetProperty("modernMapRates");
        Assert.Equal(1700, rates.GetProperty("baseCents").GetInt32());
        Assert.Equal(240, rates.GetProperty("extraCents").GetInt32());
        var estimates = json.RootElement.GetProperty("estimateFares");
        foreach (var vehicle in new[] { "Traditional", "Modern" })
        {
            var table = estimates.GetProperty(vehicle);
            Assert.Equal(500, table.GetProperty("regular").GetArrayLength());
            Assert.Equal(500, table.GetProperty("discounted").GetArrayLength());
        }
        Assert.Equal(14m, estimates.GetProperty("Traditional").GetProperty("regular")[3].GetDecimal());
        Assert.Equal(13.50m, estimates.GetProperty("Modern").GetProperty("discounted")[3].GetDecimal());
        var snapshot = await response.Content.ReadFromJsonAsync<RouteSnapshot>();
        Assert.Equal("database", snapshot!.Source);
        Assert.Equal(4, snapshot.Version);
        Assert.Equal(24.25m, Assert.Single(snapshot.Journeys).RegularFare);
        command.CommandText = "UPDATE farelang.reviewed_route_stops SET fare_eligible = 0";
        await command.ExecuteNonQueryAsync();
        var pending = await client.GetFromJsonAsync<RouteSnapshot>("/api/routes");
        var journey = Assert.Single(pending!.Journeys);
        Assert.False(journey.FareEligible);
        Assert.Equal(7m, journey.DistanceKm);
        Assert.Null(journey.RegularFare);
        Assert.Null(journey.DiscountedFare);

        command.CommandText = "DELETE FROM farelang.reviewed_route_stops";
        await command.ExecuteNonQueryAsync();
        using var empty = await client.GetAsync("/api/routes");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, empty.StatusCode);
        var problem = await empty.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("urn:farelang:no-routes", problem.GetProperty("type").GetString());
    }

    private static WebApplication CreateHost(SqliteConnection? connection, FareMatrixVersion[]? versions = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers();
        builder.Services.AddSingleton<IFareMatrixReader>(new InMemoryFareMatrixRepository(versions ?? [Matrix]));
        builder.Services.AddScoped<IRouteSnapshotService, RouteSnapshotService>();
        if (connection != null)
            builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(connection));
        builder.Services.AddRouteData(demo: connection == null);
        var app = builder.Build();
        app.MapControllers();
        return app;
    }
}
