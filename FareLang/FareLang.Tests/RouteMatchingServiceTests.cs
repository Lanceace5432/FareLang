using FareLang.Services;
using Xunit;

namespace FareLang.Tests
{
    public class RouteMatchingServiceTests
    {
        private readonly RouteMatchingService _service = new();

        [Fact]
        public void Match_VerifiedTrip725698_ReturnsRouteWithDistanceUnavailable()
        {
            // The public GTFS trip has no shape_id or shape_dist_traveled readings.
            var stops = new[]
            {
                new TripStop("LTFRB_PUJ1001", "725698", "LTFRB_2028", 1),
                new TripStop("LTFRB_PUJ1001", "725698", "LTFRB_2042", 17)
            };

            var result = _service.Match("LTFRB_2028", "LTFRB_2042", stops);

            Assert.True(result.IsMatch);
            Assert.Equal(RouteMatchStatus.DistanceUnavailable, result.Status);
            Assert.Equal("LTFRB_PUJ1001", result.RouteId);
            Assert.Equal("725698", result.TripId);
            Assert.Equal(1, result.BoardingSequence);
            Assert.Equal(17, result.AlightingSequence);
            Assert.Null(result.DistanceKm);
        }

        [Fact]
        public void Match_VerifiedReadings_SubtractsCumulativeKilometers()
        {
            var stops = new[]
            {
                new TripStop("R", "T", "B", 20, 8.75m),
                new TripStop("R", "T", "A", 5, 2.25m)
            };

            var result = _service.Match("A", "B", stops);

            Assert.True(result.IsMatch);
            Assert.Equal(RouteMatchStatus.Matched, result.Status);
            Assert.Equal("R", result.RouteId);
            Assert.Equal("T", result.TripId);
            Assert.Equal(5, result.BoardingSequence);
            Assert.Equal(20, result.AlightingSequence);
            Assert.Equal(6.50m, result.DistanceKm);
        }

        [Theory]
        [InlineData(2, 1)]
        [InlineData(2, 2)]
        public void Match_ReversedOrEqualSequences_ReturnsNoMatch(
            int boardingSequence, int alightingSequence)
        {
            var stops = new[]
            {
                new TripStop("R", "T", "A", boardingSequence),
                new TripStop("R", "T", "B", alightingSequence)
            };

            var result = _service.Match("A", "B", stops);

            Assert.False(result.IsMatch);
            Assert.Equal(RouteMatchStatus.NoMatch, result.Status);
            Assert.Null(result.RouteId);
            Assert.Null(result.TripId);
            Assert.Null(result.BoardingSequence);
            Assert.Null(result.AlightingSequence);
            Assert.Null(result.DistanceKm);
        }

        [Fact]
        public void Match_OppositeDirectionsOnOneRoute_SelectsReturnTrip()
        {
            var stops = new[]
            {
                new TripStop("R", "outbound", "A", 1, 0m),
                new TripStop("R", "outbound", "B", 4, 3m),
                new TripStop("R", "return", "B", 1, 0m),
                new TripStop("R", "return", "A", 6, 4m)
            };

            var result = _service.Match("B", "A", stops);

            Assert.Equal("return", result.TripId);
            Assert.Equal(1, result.BoardingSequence);
            Assert.Equal(6, result.AlightingSequence);
            Assert.Equal(4m, result.DistanceKm);
        }

        [Theory]
        [InlineData("A", "A")]
        [InlineData("missing", "B")]
        [InlineData("A", "missing")]
        [InlineData("a", "B")]
        [InlineData("", "B")]
        [InlineData("A", " ")]
        public void Match_IdenticalOrMissingStopIds_ReturnsNoMatch(
            string origin, string destination)
        {
            var stops = new[]
            {
                new TripStop("R", "T", "A", 1),
                new TripStop("R", "T", "B", 2),
                new TripStop("R", "T", "A", 3)
            };

            var result = _service.Match(origin, destination, stops);

            Assert.Equal(RouteMatchStatus.NoMatch, result.Status);
        }

        [Fact]
        public void Match_DifferentTripsOnSameRoute_ReturnsNoMatch()
        {
            var stops = new[]
            {
                new TripStop("R", "T1", "A", 1, 0m),
                new TripStop("R", "T2", "B", 3, 5m)
            };

            var result = _service.Match("A", "B", stops);

            Assert.Equal(RouteMatchStatus.NoMatch, result.Status);
            Assert.Null(result.DistanceKm);
        }

        [Fact]
        public void Match_RepeatedStopsInUnsortedInput_UsesFirstForwardPair()
        {
            var stops = new[]
            {
                new TripStop("R", "T", "B", 1, 0m),
                new TripStop("R", "T", "B", 9, 12m),
                new TripStop("R", "T", "A", 7, 10m),
                new TripStop("R", "T", "A", 3, 2m),
                new TripStop("R", "T", "B", 5, 6m)
            };

            var result = _service.Match("A", "B", stops);

            Assert.Equal(3, result.BoardingSequence);
            Assert.Equal(5, result.AlightingSequence);
            Assert.Equal(4m, result.DistanceKm);
        }

        [Fact]
        public void Match_DuplicateStopNames_UsesDistinctStopIds()
        {
            var stops = new[]
            {
                (StopId: "A", StopName: "Market"),
                (StopId: "B", StopName: "Market")
            };
            var trip = stops.Select((stop, index) =>
                new TripStop("R", "T", stop.StopId, index + 1));

            Assert.True(_service.Match("A", "B", trip).IsMatch);
            Assert.False(_service.Match(stops[0].StopName, "B", trip).IsMatch);
        }

        [Theory]
        [InlineData(null, 8)]
        [InlineData(2, null)]
        [InlineData(-1, 8)]
        [InlineData(8, 8)]
        [InlineData(8, 2)]
        public void Match_UnusableReadings_PreservesMatchWithoutDistance(
            int? startKm, int? endKm)
        {
            var stops = new[]
            {
                new TripStop("R", "T", "A", 1, startKm),
                new TripStop("R", "T", "B", 2, endKm)
            };

            var result = _service.Match("A", "B", stops);

            Assert.True(result.IsMatch);
            Assert.Equal(RouteMatchStatus.DistanceUnavailable, result.Status);
            Assert.Null(result.DistanceKm);
        }

        [Fact]
        public void Match_PartialReadingsOnDifferentTrips_NeverCombinesDistances()
        {
            var stops = new[]
            {
                new TripStop("R", "T2", "A", 1),
                new TripStop("R", "T2", "B", 2, 9m),
                new TripStop("R", "T1", "A", 1, 2m),
                new TripStop("R", "T1", "B", 2)
            };

            var result = _service.Match("A", "B", stops);

            Assert.Equal("T1", result.TripId);
            Assert.Equal(RouteMatchStatus.DistanceUnavailable, result.Status);
            Assert.Null(result.DistanceKm);
        }

        [Fact]
        public void Match_MultipleTrips_PrefersTripWithVerifiedDistance()
        {
            var stops = new[]
            {
                new TripStop("R", "T1", "A", 1),
                new TripStop("R", "T1", "B", 2),
                new TripStop("R", "T2", "A", 3, 1m),
                new TripStop("R", "T2", "B", 5, 8m)
            };

            var result = _service.Match("A", "B", stops);

            Assert.Equal("T2", result.TripId);
            Assert.Equal(3, result.BoardingSequence);
            Assert.Equal(5, result.AlightingSequence);
            Assert.Equal(7m, result.DistanceKm);
        }
    }
}
