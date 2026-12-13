using System.Data;
using FareLang.Data;
using FareLang.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FareLang.Tests
{
    // Local relational coverage: run the application query against an isolated
    // SQLite database attached as public. No website, migrations or live feed.
    public class PostgresRouteDataProviderTests : IAsyncLifetime
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");
        private readonly FareLangDbContext _db;
        private readonly IRouteDataProvider _provider;
        private readonly RouteMatchingService _matcher = new();

        public PostgresRouteDataProviderTests()
        {
            var options = new DbContextOptionsBuilder<FareLangDbContext>()
                .UseSqlite(_connection).Options;
            _db = new FareLangDbContext(options);
            _provider = new PostgresRouteDataProvider(_db);
        }

        public async Task InitializeAsync()
        {
            await _connection.OpenAsync();
            await _db.Database.ExecuteSqlRawAsync("""
                ATTACH DATABASE ':memory:' AS public;
                CREATE TABLE public.routes (
                    route_id TEXT PRIMARY KEY, route_long_name TEXT, route_desc TEXT);
                CREATE TABLE public.trips (trip_id TEXT PRIMARY KEY, route_id TEXT);
                CREATE TABLE public.stop_times (
                    trip_id TEXT, stop_sequence INTEGER, stop_id TEXT);
                CREATE TABLE public.stops (
                    stop_id TEXT PRIMARY KEY, stop_name TEXT, stop_lat REAL, stop_lon REAL);
                """);
        }

        public async Task DisposeAsync()
        {
            await _db.DisposeAsync();
            await _connection.DisposeAsync();
        }

        private async Task SeedTripAsync(string routeId, string tripId, params string[] stopIds)
        {
            await _db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT OR IGNORE INTO public.routes (route_id) VALUES ({routeId});
                INSERT INTO public.trips (trip_id, route_id) VALUES ({tripId}, {routeId});
                """);

            // Insert out of order so physical row order cannot stand in for stop_sequence.
            for (int i = stopIds.Length - 1; i >= 0; i--)
            {
                await _db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT OR IGNORE INTO public.stops (stop_id) VALUES ({stopIds[i]});
                    INSERT INTO public.stop_times (trip_id, stop_sequence, stop_id)
                    VALUES ({tripId}, {i + 1}, {stopIds[i]});
                    """);
            }
        }

        [Fact]
        public async Task ExportedTrip725698_AllOrderedPairs_RespectSequenceWithoutDistance()
        {
            const string routeId = "LTFRB_PUJ1001";
            const string tripId = "725698";
            string[] ids =
            {
                "LTFRB_2028", "LTFRB_2027", "LTFRB_2069", "LTFRB_2026",
                "LTFRB_2025", "LTFRB_2024", "LTFRB_2029", "LTFRB_2030",
                "LTFRB_2031", "LTFRB_2032", "LTFRB_2033", "LTFRB_2034",
                "LTFRB_2049", "LTFRB_2048", "LTFRB_1863", "LTFRB_1862",
                "LTFRB_2042"
            };
            await SeedTripAsync(routeId, tripId, ids);
            // Only the endpoint names were supplied. Use placeholders for the two shared names.
            await _db.Database.ExecuteSqlRawAsync("""
                UPDATE public.stops SET stop_name = 'Alchan' WHERE stop_id = 'LTFRB_2028';
                UPDATE public.stops SET stop_name = 'Jose Rizal University' WHERE stop_id = 'LTFRB_2042';
                UPDATE public.stops SET stop_name = 'Shared 5-6' WHERE stop_id IN ('LTFRB_2025', 'LTFRB_2024');
                UPDATE public.stops SET stop_name = 'Shared 7-8' WHERE stop_id IN ('LTFRB_2029', 'LTFRB_2030');
                """);

            var stops = ids.Select((id, i) => new TripStop(routeId, tripId, id, i + 1)).ToArray();
            int forward = 0, reversed = 0, identical = 0;
            foreach (var origin in stops)
            foreach (var destination in stops)
            {
                string pair = $"{origin.StopId} ({origin.StopSequence}) to " +
                              $"{destination.StopId} ({destination.StopSequence})";
                var rows = await _provider.GetCandidateStopsAsync(origin.StopId, destination.StopId);
                var expected = origin == destination
                    ? Array.Empty<TripStop>()
                    : new[] { origin, destination }.OrderBy(stop => stop.StopSequence).ToArray();
                Assert.True(rows.SequenceEqual(expected), $"{pair} returned unexpected candidates.");

                var match = _matcher.Match(origin.StopId, destination.StopId, rows);
                if (origin.StopSequence < destination.StopSequence)
                {
                    forward++;
                    Assert.True(match.Status == RouteMatchStatus.DistanceUnavailable &&
                                match.IsMatch && match.DistanceKm == null &&
                                match.RouteId == routeId && match.TripId == tripId &&
                                match.BoardingSequence == origin.StopSequence &&
                                match.AlightingSequence == destination.StopSequence,
                        $"{pair} expected a forward match without distance, got {match}.");
                }
                else
                {
                    if (origin == destination)
                        identical++;
                    else
                        reversed++;

                    Assert.True(match.Status == RouteMatchStatus.NoMatch &&
                                !match.IsMatch && match.DistanceKm == null,
                        $"{pair} expected no match, got {match}.");
                }
            }

            Assert.Equal((136, 136, 17), (forward, reversed, identical));
            Assert.Equal(ConnectionState.Open, _connection.State);
        }

        [Theory]
        [InlineData(null, "B")]
        [InlineData("A", null)]
        [InlineData("", "B")]
        [InlineData("A", "  ")]
        [InlineData("A", "A")]
        public async Task InvalidEndpoints_SkipDatabase(string? origin, string? destination)
        {
            // Accessing the database on this context would fail because it has no provider.
            await using var db = new FareLangDbContext(new DbContextOptions<FareLangDbContext>());
            var provider = new PostgresRouteDataProvider(db);

            Assert.Empty(await provider.GetCandidateStopsAsync(origin, destination));
        }

        [Fact]
        public async Task ExactTextIds_KeepCaseWhitespaceAndQuotes()
        {
            const string route = "LTFRB_PUJ_test";
            await SeedTripAsync(route, "007", "A's", "B");

            Assert.Empty(await _provider.GetCandidateStopsAsync("unknown", "B"));
            Assert.Empty(await _provider.GetCandidateStopsAsync("a's", "B"));
            Assert.Empty(await _provider.GetCandidateStopsAsync(" A's ", "B"));
            var rows = await _provider.GetCandidateStopsAsync("A's", "B");
            Assert.Equal(new[] { new TripStop(route, "007", "A's", 1), new TripStop(route, "007", "B", 2) }, rows);
        }

        [Fact]
        public async Task RepeatedStops_KeepAllOccurrencesAndMatchEarliestForwardPair()
        {
            await SeedTripAsync("LTFRB_PUJ_loop", "loop", "B", "X", "A", "A", "B", "B");

            var rows = await _provider.GetCandidateStopsAsync("A", "B");
            Assert.Equal(new[] { 1, 3, 4, 5, 6 }, rows.Select(row => row.StopSequence));
            Assert.All(rows, row => Assert.Null(row.VerifiedCumulativeDistanceKm));
            var match = _matcher.Match("A", "B", rows);
            Assert.Equal(3, match.BoardingSequence);
            Assert.Equal(5, match.AlightingSequence);
            Assert.Equal(RouteMatchStatus.DistanceUnavailable, match.Status);
            Assert.Null(match.DistanceKm);
        }

        [Fact]
        public async Task SeparateTripsOnSameRoute_CannotSupplyEachOthersEndpoints()
        {
            await SeedTripAsync("LTFRB_PUJ_test", "first", "A", "X");
            await SeedTripAsync("LTFRB_PUJ_test", "second", "X", "B");

            var rows = await _provider.GetCandidateStopsAsync("A", "B");
            Assert.Empty(rows);
            Assert.Equal(RouteMatchStatus.NoMatch, _matcher.Match("A", "B", rows).Status);
        }

        [Theory]
        [InlineData("LTFRB_BUS001")]
        [InlineData("LTFRBXPUJ001")]
        [InlineData("ltfrb_puj001")]
        public async Task OtherRoutePrefixes_AreExcluded(string routeId)
        {
            await SeedTripAsync(routeId, "other", "A", "B");

            Assert.Empty(await _provider.GetCandidateStopsAsync("A", "B"));
        }

        [Fact]
        public async Task SyntheticReturnTrip_MatcherChoosesTheCorrectDirection()
        {
            await SeedTripAsync("LTFRB_PUJ_test", "outbound", "A", "B");
            await SeedTripAsync("LTFRB_PUJ_test", "return", "B", "Y", "A");

            var rows = await _provider.GetCandidateStopsAsync("B", "A");
            Assert.Equal(4, rows.Count);
            var match = _matcher.Match("B", "A", rows);
            Assert.Equal("return", match.TripId);
            Assert.Equal(1, match.BoardingSequence);
            Assert.Equal(3, match.AlightingSequence);
            Assert.Equal(RouteMatchStatus.DistanceUnavailable, match.Status);
            Assert.Null(match.DistanceKm);
        }

        [Fact]
        public async Task MissingStopRecord_DoesNotReturnHalfATrip()
        {
            await SeedTripAsync("LTFRB_PUJ_test", "orphan", "A");
            await _db.Database.ExecuteSqlRawAsync("""
                INSERT INTO public.stop_times (trip_id, stop_sequence, stop_id)
                VALUES ('orphan', 2, 'missing');
                """);

            Assert.Empty(await _provider.GetCandidateStopsAsync("A", "missing"));
        }

        [Fact]
        public async Task CancelledRequest_PropagatesCancellation()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                _provider.GetCandidateStopsAsync("A", "B", cancellation.Token));
        }

        [Fact]
        public async Task MissingSchema_PropagatesDatabaseErrorAndReleasesConnection()
        {
            var options = new DbContextOptionsBuilder<FareLangDbContext>()
                .UseSqlite("Data Source=:memory:").Options;
            await using var db = new FareLangDbContext(options);
            var provider = new PostgresRouteDataProvider(db);

            await Assert.ThrowsAsync<SqliteException>(() =>
                provider.GetCandidateStopsAsync("A", "B"));

            Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
            await db.Database.OpenConnectionAsync();
            Assert.Equal(ConnectionState.Open, db.Database.GetDbConnection().State);
        }
    }
}
