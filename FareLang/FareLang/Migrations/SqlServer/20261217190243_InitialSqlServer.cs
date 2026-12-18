using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FareLang.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class InitialSqlServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "farelang");

            migrationBuilder.CreateTable(
                name: "FareMatrixVersions",
                schema: "farelang",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ChangeNote = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(6)", precision: 6, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(6)", precision: 6, nullable: true),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FareMatrixVersions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Routes",
                schema: "farelang",
                columns: table => new
                {
                    route_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    route_long_name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    route_desc = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Routes", x => x.route_id);
                    table.CheckConstraint("CK_Routes_Id", "DATALENGTH([route_id]) = DATALENGTH(RTRIM([route_id]))");
                });

            migrationBuilder.CreateTable(
                name: "Stops",
                schema: "farelang",
                columns: table => new
                {
                    stop_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    stop_name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    stop_lat = table.Column<double>(type: "float(53)", nullable: false),
                    stop_lon = table.Column<double>(type: "float(53)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stops", x => x.stop_id);
                    table.CheckConstraint("CK_Stops_Id", "DATALENGTH([stop_id]) = DATALENGTH(RTRIM([stop_id]))");
                });

            migrationBuilder.CreateTable(
                name: "TripDistanceReadings",
                schema: "farelang",
                columns: table => new
                {
                    route_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    trip_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    trip_fingerprint = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    stop_sequence = table.Column<int>(type: "int", nullable: false),
                    stop_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    cumulative_km = table.Column<decimal>(type: "decimal(18,9)", precision: 18, scale: 9, nullable: false),
                    confidence = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_BIN2"),
                    source = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_BIN2"),
                    method = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    independent_source = table.Column<string>(type: "nvarchar(max)", nullable: true, collation: "Latin1_General_100_BIN2"),
                    reviewed_by = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    reviewed_at = table.Column<DateTime>(type: "datetime2(6)", precision: 6, nullable: true),
                    valid_until = table.Column<DateTime>(type: "datetime2(6)", precision: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripDistanceReadings", x => new { x.route_id, x.trip_id, x.trip_fingerprint, x.stop_sequence });
                    table.CheckConstraint("CK_Distance_Confidence", "[confidence] IN (N'Estimated', N'Verified') AND DATALENGTH([confidence]) = DATALENGTH(RTRIM([confidence]))");
                    table.CheckConstraint("CK_Distance_Fingerprint", "DATALENGTH([trip_fingerprint]) = 64 AND [trip_fingerprint] NOT LIKE '%[^0-9a-f]%'");
                    table.CheckConstraint("CK_Distance_Ids", "DATALENGTH([route_id]) = DATALENGTH(RTRIM([route_id])) AND DATALENGTH([trip_id]) = DATALENGTH(RTRIM([trip_id])) AND DATALENGTH([stop_id]) = DATALENGTH(RTRIM([stop_id]))");
                    table.CheckConstraint("CK_Distance_IndependentSource", "[confidence] <> N'Verified' OR\n([independent_source] IS NOT NULL AND [independent_source] COLLATE Latin1_General_100_BIN2 LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%')\n AND TRIM([independent_source]) <> TRIM([source]))");
                    table.CheckConstraint("CK_Distance_Km", "([stop_sequence] = 1 AND [cumulative_km] = 0) OR\n([stop_sequence] > 1 AND [cumulative_km] > 0)");
                    table.CheckConstraint("CK_Distance_Method", "[method] COLLATE Latin1_General_100_BIN2 LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%')");
                    table.CheckConstraint("CK_Distance_Review", "([reviewed_by] IS NULL AND [reviewed_at] IS NULL AND [valid_until] IS NULL) OR\n([reviewed_by] IS NOT NULL AND [reviewed_at] IS NOT NULL AND [valid_until] IS NOT NULL\n AND [reviewed_by] COLLATE Latin1_General_100_BIN2 LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%') AND [valid_until] > [reviewed_at])");
                    table.CheckConstraint("CK_Distance_Sequence", "[stop_sequence] >= 1");
                    table.CheckConstraint("CK_Distance_Source", "[source] COLLATE Latin1_General_100_BIN2 LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%')");
                    table.CheckConstraint("CK_Distance_Stop", "[stop_id] COLLATE Latin1_General_100_BIN2 LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%')");
                });

            migrationBuilder.CreateTable(
                name: "TripServiceReviews",
                schema: "farelang",
                columns: table => new
                {
                    route_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    trip_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    trip_fingerprint = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    operator_name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    vehicle_class = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_BIN2"),
                    service_active = table.Column<bool>(type: "bit", nullable: false),
                    fare_eligible = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    source = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    reviewed_by = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    reviewed_at = table.Column<DateTime>(type: "datetime2(6)", precision: 6, nullable: false),
                    valid_until = table.Column<DateTime>(type: "datetime2(6)", precision: 6, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripServiceReviews", x => new { x.route_id, x.trip_id, x.trip_fingerprint });
                    table.CheckConstraint("CK_Service_Class", "[vehicle_class] COLLATE Latin1_General_100_BIN2 LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%')");
                    table.CheckConstraint("CK_Service_Eligibility", "[fare_eligible] = 0 OR\n([service_active] = 1 AND [vehicle_class] IN (N'Air-conditioned Modern', N'Electric')\n AND DATALENGTH([vehicle_class]) = DATALENGTH(RTRIM([vehicle_class])))");
                    table.CheckConstraint("CK_Service_Fingerprint", "DATALENGTH([trip_fingerprint]) = 64 AND [trip_fingerprint] NOT LIKE '%[^0-9a-f]%'");
                    table.CheckConstraint("CK_Service_Ids", "DATALENGTH([route_id]) = DATALENGTH(RTRIM([route_id])) AND DATALENGTH([trip_id]) = DATALENGTH(RTRIM([trip_id]))");
                    table.CheckConstraint("CK_Service_Operator", "[operator_name] COLLATE Latin1_General_100_BIN2 LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%')");
                    table.CheckConstraint("CK_Service_Reviewer", "[reviewed_by] COLLATE Latin1_General_100_BIN2 LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%')");
                    table.CheckConstraint("CK_Service_Source", "[source] COLLATE Latin1_General_100_BIN2 LIKE (N'%[^ ' + NCHAR(9) + N'-' + NCHAR(13) + N']%')");
                    table.CheckConstraint("CK_Service_Validity", "[valid_until] > [reviewed_at]");
                });

            migrationBuilder.CreateTable(
                name: "FarePublications",
                schema: "farelang",
                columns: table => new
                {
                    VersionId = table.Column<int>(type: "int", nullable: false),
                    PublishedBy = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2(6)", precision: 6, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FarePublications", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_FarePublications_FareMatrixVersions_VersionId",
                        column: x => x.VersionId,
                        principalSchema: "farelang",
                        principalTable: "FareMatrixVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FareRules",
                schema: "farelang",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FareMatrixVersionEntityId = table.Column<int>(type: "int", nullable: false),
                    JeepneyType = table.Column<int>(type: "int", nullable: false),
                    BaseFare = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RatePerKm = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FareRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FareRules_FareMatrixVersions_FareMatrixVersionEntityId",
                        column: x => x.FareMatrixVersionEntityId,
                        principalSchema: "farelang",
                        principalTable: "FareMatrixVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Trips",
                schema: "farelang",
                columns: table => new
                {
                    trip_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    route_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Trips", x => x.trip_id);
                    table.CheckConstraint("CK_Trips_Ids", "DATALENGTH([route_id]) = DATALENGTH(RTRIM([route_id])) AND DATALENGTH([trip_id]) = DATALENGTH(RTRIM([trip_id]))");
                    table.ForeignKey(
                        name: "FK_Trips_Routes_route_id",
                        column: x => x.route_id,
                        principalSchema: "farelang",
                        principalTable: "Routes",
                        principalColumn: "route_id");
                });

            migrationBuilder.CreateTable(
                name: "StopTimes",
                schema: "farelang",
                columns: table => new
                {
                    trip_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    stop_sequence = table.Column<int>(type: "int", nullable: false),
                    stop_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StopTimes", x => new { x.trip_id, x.stop_sequence });
                    table.CheckConstraint("CK_StopTimes_Ids", "DATALENGTH([trip_id]) = DATALENGTH(RTRIM([trip_id])) AND DATALENGTH([stop_id]) = DATALENGTH(RTRIM([stop_id]))");
                    table.ForeignKey(
                        name: "FK_StopTimes_Stops_stop_id",
                        column: x => x.stop_id,
                        principalSchema: "farelang",
                        principalTable: "Stops",
                        principalColumn: "stop_id");
                    table.ForeignKey(
                        name: "FK_StopTimes_Trips_trip_id",
                        column: x => x.trip_id,
                        principalSchema: "farelang",
                        principalTable: "Trips",
                        principalColumn: "trip_id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_FareMatrixVersions_Status",
                schema: "farelang",
                table: "FareMatrixVersions",
                column: "Status",
                unique: true,
                filter: "[Status] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FareMatrixVersions_VersionNumber",
                schema: "farelang",
                table: "FareMatrixVersions",
                column: "VersionNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FareRules_FareMatrixVersionEntityId_JeepneyType",
                schema: "farelang",
                table: "FareRules",
                columns: new[] { "FareMatrixVersionEntityId", "JeepneyType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StopTimes_stop_id",
                schema: "farelang",
                table: "StopTimes",
                column: "stop_id");

            migrationBuilder.CreateIndex(
                name: "IX_Trips_route_id",
                schema: "farelang",
                table: "Trips",
                column: "route_id");

            CreateView(migrationBuilder, RouteStops);
            CreateView(migrationBuilder, ReviewedRouteStops);
        }

        // A view must be the first statement in its batch, including in idempotent EF scripts.
        private static void CreateView(MigrationBuilder migrationBuilder, string ddl) =>
            migrationBuilder.Sql($"EXEC(N'{ddl.Replace("'", "''")}')");

        // Same reviewed directions and SHA-256 fingerprints as docs/route-stops.sql.
        private const string Directions = """
            SELECT * FROM (VALUES
                (N'MJ_OSM_9279677', N'MJ_TR_9279677', '0a0d9b978f44c38240711a0ca4c9099e451cd98e8bd8135480ae7ff5cc1f6de3'),
                (N'MJ_OSM_9279638', N'MJ_TR_9279638', '9f909c401d614a9de4a510da63607db38569d707c1670d80f4049c9d009a13f8')
            ) AS p(route_id, trip_id, fingerprint)
            """;

        private const string RouteStops = $"""
            CREATE VIEW farelang.route_stops AS
            WITH pins AS ({Directions}),
            visits AS (
                SELECT t.route_id, t.trip_id, v.stop_sequence, v.stop_id,
                       s.stop_name, s.stop_lat, s.stop_lon
                FROM pins AS p
                JOIN farelang.Routes AS r ON r.route_id = p.route_id
                JOIN farelang.Trips AS t ON t.route_id = r.route_id AND t.trip_id = p.trip_id
                JOIN farelang.StopTimes AS v ON v.trip_id = t.trip_id
                LEFT JOIN farelang.Stops AS s ON s.stop_id = v.stop_id
            ), payloads AS (
                -- Recreate the ordered UTF-8 JSONB text. PostgreSQL float8::numeric
                -- uses 15 significant digits for these coordinates and leaves '/' unescaped.
                SELECT route_id, trip_id,
                       N'[' + STRING_AGG(CONCAT(CAST(N'[' AS nvarchar(max)), stop_sequence,
                           N', "', REPLACE(STRING_ESCAPE(stop_id COLLATE DATABASE_DEFAULT, 'json'), N'\/', N'/'),
                           N'", "', REPLACE(STRING_ESCAPE(stop_name, 'json'), N'\/', N'/'),
                           N'", ', FORMAT(stop_lat, 'G15', 'en-US'),
                           N', ', FORMAT(stop_lon, 'G15', 'en-US'), N']'), N', ')
                           WITHIN GROUP (ORDER BY stop_sequence) + N']' AS payload
                FROM visits
                GROUP BY route_id, trip_id
                HAVING COUNT(stop_name) = COUNT(*)
            ), matching AS (
                SELECT route_id, trip_id,
                       LOWER(CONVERT(varchar(64), HASHBYTES('SHA2_256',
                           CONVERT(varchar(max), payload COLLATE Latin1_General_100_BIN2_UTF8)), 2)) AS fingerprint
                FROM payloads
            )
            SELECT DISTINCT v.route_id, v.trip_id, N'Modern' AS vehicle, v.stop_sequence,
                   v.stop_id, v.stop_name, v.stop_lat AS latitude, v.stop_lon AS longitude,
                   CAST(NULL AS decimal(18,9)) AS cumulative_km, N'Not verified' AS confidence
            FROM visits AS v
            JOIN matching AS m ON m.route_id = v.route_id AND m.trip_id = v.trip_id
            JOIN pins AS p ON p.route_id = m.route_id AND p.trip_id = m.trip_id AND p.fingerprint = m.fingerprint
            """;

        private const string ReviewedRouteStops = $"""
            CREATE VIEW farelang.reviewed_route_stops AS
            WITH pins AS ({Directions}),
            readings AS (
                -- route_stops already verified the entire direction against this fingerprint.
                SELECT p.route_id, p.trip_id, p.vehicle, p.stop_sequence, p.stop_id, p.stop_name,
                       p.latitude, p.longitude, d.cumulative_km, d.confidence,
                       COALESCE(s.fare_eligible, CAST(0 AS bit)) AS fare_eligible,
                       LAG(d.cumulative_km) OVER (
                           PARTITION BY p.route_id, p.trip_id ORDER BY p.stop_sequence
                       ) AS previous_km
                FROM farelang.route_stops AS p
                JOIN pins AS t ON t.route_id = p.route_id AND t.trip_id = p.trip_id
                CROSS JOIN (SELECT SYSUTCDATETIME() AS as_of) AS clock
                LEFT JOIN farelang.TripDistanceReadings AS d
                    ON d.route_id = p.route_id AND d.trip_id = p.trip_id AND d.trip_fingerprint = t.fingerprint
                   AND d.stop_sequence = p.stop_sequence AND d.stop_id = p.stop_id
                   AND d.reviewed_at <= clock.as_of AND clock.as_of < d.valid_until
                LEFT JOIN farelang.TripServiceReviews AS s
                    ON s.route_id = p.route_id AND s.trip_id = p.trip_id AND s.trip_fingerprint = t.fingerprint
                   AND s.reviewed_at <= clock.as_of AND clock.as_of < s.valid_until
            ), checked AS (
                SELECT *, MIN(CASE WHEN cumulative_km IS NOT NULL AND
                        (stop_sequence = 1 OR cumulative_km > previous_km) THEN 1 ELSE 0 END)
                    OVER (PARTITION BY route_id, trip_id) AS complete
                FROM readings
            )
            SELECT DISTINCT route_id, trip_id, vehicle, stop_sequence, stop_id, stop_name, latitude, longitude,
                   CASE WHEN complete = 1 THEN cumulative_km END AS cumulative_km,
                   CASE WHEN complete = 1 THEN confidence ELSE N'Not verified' END AS confidence,
                   fare_eligible
            FROM checked
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW farelang.reviewed_route_stops;");
            migrationBuilder.Sql("DROP VIEW farelang.route_stops;");

            migrationBuilder.DropTable(
                name: "FarePublications",
                schema: "farelang");

            migrationBuilder.DropTable(
                name: "FareRules",
                schema: "farelang");

            migrationBuilder.DropTable(
                name: "StopTimes",
                schema: "farelang");

            migrationBuilder.DropTable(
                name: "TripDistanceReadings",
                schema: "farelang");

            migrationBuilder.DropTable(
                name: "TripServiceReviews",
                schema: "farelang");

            migrationBuilder.DropTable(
                name: "FareMatrixVersions",
                schema: "farelang");

            migrationBuilder.DropTable(
                name: "Stops",
                schema: "farelang");

            migrationBuilder.DropTable(
                name: "Trips",
                schema: "farelang");

            migrationBuilder.DropTable(
                name: "Routes",
                schema: "farelang");
        }
    }
}
