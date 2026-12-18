using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FareLang.Data;

internal static class TransitModel
{
    private const string Binary = "Latin1_General_100_BIN2";
    private const string FingerprintCheck =
        "DATALENGTH([trip_fingerprint]) = 64 AND [trip_fingerprint] NOT LIKE '%[^0-9a-f]%'";

    public static void Configure(ModelBuilder model)
    {
        var routes = model.Entity<TransitRoute>();
        routes.ToTable("Routes", table => table.HasCheckConstraint("CK_Routes_Id", Unpadded("route_id")));
        routes.HasKey(r => r.RouteId);
        Identifier(routes.Property(r => r.RouteId), "route_id");
        routes.Property(r => r.RouteLongName).HasColumnName("route_long_name");
        routes.Property(r => r.RouteDesc).HasColumnName("route_desc");

        var trips = model.Entity<TransitTrip>();
        trips.ToTable("Trips", table => table.HasCheckConstraint("CK_Trips_Ids", Unpadded("route_id", "trip_id")));
        trips.HasKey(t => t.TripId);
        Identifier(trips.Property(t => t.TripId), "trip_id");
        Identifier(trips.Property(t => t.RouteId), "route_id");
        trips.HasOne<TransitRoute>().WithMany().HasForeignKey(t => t.RouteId).OnDelete(DeleteBehavior.NoAction);

        var stops = model.Entity<TransitStop>();
        stops.ToTable("Stops", table => table.HasCheckConstraint("CK_Stops_Id", Unpadded("stop_id")));
        stops.HasKey(s => s.StopId);
        Identifier(stops.Property(s => s.StopId), "stop_id");
        stops.Property(s => s.StopName).HasColumnName("stop_name");
        stops.Property(s => s.StopLat).HasColumnName("stop_lat").HasColumnType("float(53)");
        stops.Property(s => s.StopLon).HasColumnName("stop_lon").HasColumnType("float(53)");

        var visits = model.Entity<StopTime>();
        visits.ToTable("StopTimes", table => table.HasCheckConstraint("CK_StopTimes_Ids", Unpadded("trip_id", "stop_id")));
        // Repeat visits to a stop have different positions within the same trip.
        visits.HasKey(v => new { v.TripId, v.StopSequence });
        Identifier(visits.Property(v => v.TripId), "trip_id");
        visits.Property(v => v.StopSequence).HasColumnName("stop_sequence");
        Identifier(visits.Property(v => v.StopId), "stop_id");
        visits.HasOne<TransitTrip>().WithMany().HasForeignKey(v => v.TripId).OnDelete(DeleteBehavior.NoAction);
        visits.HasOne<TransitStop>().WithMany().HasForeignKey(v => v.StopId).OnDelete(DeleteBehavior.NoAction);

        // Evidence can outlive a route revision. Only a matching trip fingerprint can activate it.
        ConfigureDistances(model.Entity<TripDistanceReading>());
        ConfigureServices(model.Entity<TripServiceReview>());
    }

    private static void ConfigureDistances(EntityTypeBuilder<TripDistanceReading> readings)
    {
        readings.HasKey(r => new { r.RouteId, r.TripId, r.TripFingerprint, r.StopSequence });
        Identifier(readings.Property(r => r.RouteId), "route_id");
        Identifier(readings.Property(r => r.TripId), "trip_id");
        Fingerprint(readings.Property(r => r.TripFingerprint));
        readings.Property(r => r.StopSequence).HasColumnName("stop_sequence");
        Identifier(readings.Property(r => r.StopId), "stop_id");
        readings.Property(r => r.CumulativeKm).HasColumnName("cumulative_km").HasPrecision(18, 9);
        readings.Property(r => r.Confidence).HasColumnName("confidence").UseCollation(Binary);
        readings.Property(r => r.Source).HasColumnName("source").UseCollation(Binary);
        readings.Property(r => r.Method).HasColumnName("method");
        readings.Property(r => r.IndependentSource).HasColumnName("independent_source").UseCollation(Binary);
        readings.Property(r => r.ReviewedBy).HasColumnName("reviewed_by");
        readings.Property(r => r.ReviewedAt).HasColumnName("reviewed_at").HasPrecision(6);
        readings.Property(r => r.ValidUntil).HasColumnName("valid_until").HasPrecision(6);

        readings.ToTable("TripDistanceReadings", table =>
        {
            table.HasCheckConstraint("CK_Distance_Ids", Unpadded("route_id", "trip_id", "stop_id"));
            table.HasCheckConstraint("CK_Distance_Fingerprint", FingerprintCheck);
            table.HasCheckConstraint("CK_Distance_Stop", Nonblank("stop_id"));
            table.HasCheckConstraint("CK_Distance_Sequence", "[stop_sequence] >= 1");
            table.HasCheckConstraint("CK_Distance_Km", """
                ([stop_sequence] = 1 AND [cumulative_km] = 0) OR
                ([stop_sequence] > 1 AND [cumulative_km] > 0)
                """.ReplaceLineEndings("\n"));
            table.HasCheckConstraint("CK_Distance_Confidence",
                $"[confidence] IN (N'Estimated', N'Verified') AND {Unpadded("confidence")}");
            table.HasCheckConstraint("CK_Distance_Source", Nonblank("source"));
            table.HasCheckConstraint("CK_Distance_Method", Nonblank("method"));
            table.HasCheckConstraint("CK_Distance_IndependentSource", $"""
                [confidence] <> N'Verified' OR
                ([independent_source] IS NOT NULL AND {Nonblank("independent_source")}
                 AND TRIM([independent_source]) <> TRIM([source]))
                """.ReplaceLineEndings("\n"));
            table.HasCheckConstraint("CK_Distance_Review", $"""
                ([reviewed_by] IS NULL AND [reviewed_at] IS NULL AND [valid_until] IS NULL) OR
                ([reviewed_by] IS NOT NULL AND [reviewed_at] IS NOT NULL AND [valid_until] IS NOT NULL
                 AND {Nonblank("reviewed_by")} AND [valid_until] > [reviewed_at])
                """.ReplaceLineEndings("\n"));
        });
    }

    private static void ConfigureServices(EntityTypeBuilder<TripServiceReview> reviews)
    {
        reviews.HasKey(r => new { r.RouteId, r.TripId, r.TripFingerprint });
        Identifier(reviews.Property(r => r.RouteId), "route_id");
        Identifier(reviews.Property(r => r.TripId), "trip_id");
        Fingerprint(reviews.Property(r => r.TripFingerprint));
        reviews.Property(r => r.OperatorName).HasColumnName("operator_name");
        reviews.Property(r => r.VehicleClass).HasColumnName("vehicle_class").UseCollation(Binary);
        reviews.Property(r => r.ServiceActive).HasColumnName("service_active");
        reviews.Property(r => r.FareEligible).HasColumnName("fare_eligible").HasDefaultValue(false);
        reviews.Property(r => r.Source).HasColumnName("source");
        reviews.Property(r => r.ReviewedBy).HasColumnName("reviewed_by");
        reviews.Property(r => r.ReviewedAt).HasColumnName("reviewed_at").HasPrecision(6);
        reviews.Property(r => r.ValidUntil).HasColumnName("valid_until").HasPrecision(6);

        reviews.ToTable("TripServiceReviews", table =>
        {
            table.HasCheckConstraint("CK_Service_Ids", Unpadded("route_id", "trip_id"));
            table.HasCheckConstraint("CK_Service_Fingerprint", FingerprintCheck);
            table.HasCheckConstraint("CK_Service_Operator", Nonblank("operator_name"));
            table.HasCheckConstraint("CK_Service_Class", Nonblank("vehicle_class"));
            table.HasCheckConstraint("CK_Service_Source", Nonblank("source"));
            table.HasCheckConstraint("CK_Service_Reviewer", Nonblank("reviewed_by"));
            table.HasCheckConstraint("CK_Service_Validity", "[valid_until] > [reviewed_at]");
            table.HasCheckConstraint("CK_Service_Eligibility", $"""
                [fare_eligible] = 0 OR
                ([service_active] = 1 AND [vehicle_class] IN (N'Air-conditioned Modern', N'Electric')
                 AND {Unpadded("vehicle_class")})
                """.ReplaceLineEndings("\n"));
        });
    }

    private static void Identifier(PropertyBuilder<string> property, string column) =>
        property.HasColumnName(column).HasMaxLength(200).UseCollation(Binary);

    private static void Fingerprint(PropertyBuilder<string> property) =>
        property.HasColumnName("trip_fingerprint").HasMaxLength(64).IsUnicode(false).UseCollation(Binary);

    // Even a binary SQL Server comparison pads shorter strings with spaces.
    private static string Unpadded(params string[] columns) =>
        string.Join(" AND ", columns.Select(c => $"DATALENGTH([{c}]) = DATALENGTH(RTRIM([{c}]))"));

    // Match a character outside the space, tab and line-break range.
    private static string Nonblank(string column) =>
        $"[{column}] COLLATE {Binary} LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%')";
}
