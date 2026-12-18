using Microsoft.Data.SqlClient;

namespace FareLang.Transfer;

// REV-02.02 at b233c96. A new migration must be reviewed before it is accepted.
internal static class TargetSchema
{
    internal const string Migration = "20261217190243_InitialSqlServer";

    internal static void CheckHistory(IEnumerable<string> history)
    {
        if (!history.SequenceEqual([Migration]))
            throw new TransferException("Expected only the approved REV-02.02 migration in farelang history.");
    }

    public static async Task CheckDatabaseAsync(SqlConnection db, SqlTransaction tx, string expected, ImportMode mode)
    {
        const string sql = """
            SELECT DB_NAME(), CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')),
                   CONVERT(int, SERVERPROPERTY('ProductMajorVersion')), compatibility_level, database_id,
                   ISNULL(IS_SRVROLEMEMBER('sysadmin'), 1), ISNULL(IS_MEMBER('db_owner'), 1),
                   ISNULL(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'VIEW DEFINITION'), 0)
            FROM sys.databases WHERE database_id = DB_ID()
            """;
        await using var command = new SqlCommand(sql, db, tx);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || reader.GetString(0) != expected ||
            !reader.GetString(1).Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
            reader.GetInt32(2) < 15 || reader.GetByte(3) < 130 || reader.GetInt32(4) <= 4)
            throw new TransferException("Expected the named local user database on SQL Server 2019+ at compatibility 130+.");
        ImportOptions.CheckDatabase(reader.GetString(0), mode);
        if (mode == ImportMode.Commit &&
            (reader.GetInt32(5) != 0 || reader.GetInt32(6) != 0 || reader.GetInt32(7) != 1))
            throw new TransferException("Use the designated restricted writer with metadata visibility, not an administrator.");
    }

    public static async Task VerifyAsync(SqlConnection db, SqlTransaction tx)
    {
        const string history = """
            SELECT MigrationId FROM farelang.__EFMigrationsHistory WITH (TABLOCK, HOLDLOCK)
            """;
        CheckHistory(await ReadNamesAsync(db, tx, history));
        // An enabled filter can conceal existing rows from both the emptiness
        // check and read-back. Do not import into a filtered target.
        const string policies = """
            SELECT p.name FROM sys.security_policies p
            JOIN sys.security_predicates s ON s.object_id = p.object_id
            WHERE p.is_enabled = 1 AND OBJECT_SCHEMA_NAME(s.target_object_id) = N'farelang'
            """;
        if ((await ReadNamesAsync(db, tx, policies)).Count != 0)
            throw new TransferException("Destination row filtering is incompatible with a full empty-target check.");
        await CheckColumnsAsync(db, tx);
        await CheckKeysAsync(db, tx);

        const string checks = """
            SELECT c.name FROM sys.check_constraints c
            WHERE c.schema_id = SCHEMA_ID(N'farelang') AND c.is_disabled = 0 AND c.is_not_trusted = 0
            """;
        string[] required =
        [
            "CK_Routes_Id", "CK_Stops_Id", "CK_Trips_Ids", "CK_StopTimes_Ids",
            "CK_Distance_Confidence", "CK_Distance_Fingerprint", "CK_Distance_Ids",
            "CK_Distance_IndependentSource", "CK_Distance_Km", "CK_Distance_Method",
            "CK_Distance_Review", "CK_Distance_Sequence", "CK_Distance_Source", "CK_Distance_Stop",
            "CK_Service_Class", "CK_Service_Eligibility", "CK_Service_Fingerprint", "CK_Service_Ids",
            "CK_Service_Operator", "CK_Service_Reviewer", "CK_Service_Source", "CK_Service_Validity"
        ];
        RequireSet(required, await ReadNamesAsync(db, tx, checks), "enabled, trusted check constraints");

        const string views = """
            SELECT v.name + N'.' + c.name FROM sys.views v JOIN sys.columns c ON c.object_id = v.object_id
            WHERE v.schema_id = SCHEMA_ID(N'farelang') AND v.name IN (N'route_stops', N'reviewed_route_stops')
            """;
        string[] common = ["route_id", "trip_id", "vehicle", "stop_sequence", "stop_id", "stop_name",
            "latitude", "longitude", "cumulative_km", "confidence"];
        var outputs = common.SelectMany(c => new[] { "route_stops." + c, "reviewed_route_stops." + c })
            .Append("reviewed_route_stops.fare_eligible");
        RequireSet(outputs, await ReadNamesAsync(db, tx, views), "pilot view projections");
    }

    private static async Task CheckColumnsAsync(SqlConnection db, SqlTransaction tx)
    {
        const string sql = """
            SELECT t.name, c.name, TYPE_NAME(c.user_type_id), c.max_length, c.precision, c.scale,
                   c.is_nullable, c.is_identity, c.collation_name, d.definition
            FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id
            LEFT JOIN sys.default_constraints d ON c.default_object_id = d.object_id
            WHERE t.schema_id = SCHEMA_ID(N'farelang') AND t.name <> N'__EFMigrationsHistory'
              AND c.is_computed = 0 AND c.generated_always_type = 0
            """;
        var remaining = TransferMapping.Tables.SelectMany(m => m.Columns.Select(c => (m.Target, c))).ToHashSet();
        await using var command = new SqlCommand(sql, db, tx);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var table = reader.GetString(0);
            var name = reader.GetString(1);
            var type = reader.GetString(2);
            var length = reader.GetInt16(3);
            var precision = reader.GetByte(4);
            var scale = reader.GetByte(5);
            bool binary = name is "route_id" or "trip_id" or "stop_id" or "trip_fingerprint" or "vehicle_class"
                or "confidence" or "independent_source" || (name == "source" && table == "TripDistanceReadings");
            bool nullable = (table, name) is ("FareMatrixVersions", "CreatedBy" or "CreatedAtUtc" or "UpdatedAtUtc" or "Revision")
                or ("Routes", "route_desc")
                or ("TripDistanceReadings", "independent_source" or "reviewed_by" or "reviewed_at" or "valid_until");
            if (!remaining.Remove((table, name)) || !Fits(name, type, length, precision, scale) ||
                reader.GetBoolean(6) != nullable || reader.GetBoolean(7) != (name == "Id") ||
                (binary && (reader.IsDBNull(8) || reader.GetString(8) != "Latin1_General_100_BIN2")) ||
                (name == "fare_eligible" && (reader.IsDBNull(9) ||
                    Normalize(reader.GetString(9)) is not ("0" or "cast0asbit" or "convertbit,0"))))
                throw new TransferException("Incompatible destination column, identity, collation or eligibility default.");
        }
        if (remaining.Count != 0)
            throw new TransferException("Missing destination table or column.");
    }

    internal static bool Fits(string name, string type, int length, int precision, int scale) => name switch
    {
        "Id" or "VersionId" or "VersionNumber" or "Status" or "JeepneyType" or "FareMatrixVersionEntityId"
            or "stop_sequence" => type == "int",
        "BaseFare" or "RatePerKm" => type == "decimal" && precision == 18 && scale == 2,
        "cumulative_km" => type == "decimal" && precision == 18 && scale == 9,
        "stop_lat" or "stop_lon" => type == "float" && precision == 53,
        "EffectiveDate" => type == "date",
        "CreatedAtUtc" or "UpdatedAtUtc" or "PublishedAtUtc" or "reviewed_at" or "valid_until" =>
            type == "datetime2" && scale == 6,
        "Revision" => type == "uniqueidentifier",
        "service_active" or "fare_eligible" => type == "bit",
        "route_id" or "trip_id" or "stop_id" => type == "nvarchar" && length == 400,
        "trip_fingerprint" => type == "varchar" && length == 64,
        _ => type == "nvarchar" && length == -1
    };

    private static async Task CheckKeysAsync(SqlConnection db, SqlTransaction tx)
    {
        const string keys = """
            SELECT t.name, i.is_primary_key, i.has_filter, i.filter_definition,
                   STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY k.key_ordinal)
            FROM sys.tables t JOIN sys.indexes i ON i.object_id = t.object_id
            JOIN sys.index_columns k ON k.object_id = i.object_id AND k.index_id = i.index_id
            JOIN sys.columns c ON c.object_id = k.object_id AND c.column_id = k.column_id
            WHERE t.schema_id = SCHEMA_ID(N'farelang') AND t.name <> N'__EFMigrationsHistory'
              AND i.is_unique = 1 AND i.is_disabled = 0 AND i.ignore_dup_key = 0 AND k.key_ordinal > 0
            GROUP BY t.name, i.index_id, i.is_primary_key, i.has_filter, i.filter_definition
            """;
        var actual = new List<string>();
        await using (var cmd = new SqlCommand(keys, db, tx))
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                var key = reader.GetString(0) + (reader.GetBoolean(1) ? ".PK." : ".U.") + reader.GetString(4);
                if (reader.GetBoolean(2))
                    key += ":" + Normalize(reader.GetString(3));
                actual.Add(key);
            }
        }
        RequireSet([
            "FareMatrixVersions.PK.Id", "FareRules.PK.Id", "FarePublications.PK.VersionId",
            "Routes.PK.route_id", "Trips.PK.trip_id", "Stops.PK.stop_id", "StopTimes.PK.trip_id,stop_sequence",
            "TripDistanceReadings.PK.route_id,trip_id,trip_fingerprint,stop_sequence",
            "TripServiceReviews.PK.route_id,trip_id,trip_fingerprint",
            "FareMatrixVersions.U.VersionNumber", "FareMatrixVersions.U.Status:status=0",
            "FareRules.U.FareMatrixVersionEntityId,JeepneyType"
        ], actual, "primary or unique keys");

        const string links = """
            SELECT OBJECT_NAME(f.parent_object_id) + N'.' + COL_NAME(k.parent_object_id, k.parent_column_id)
                   + N'>' + OBJECT_NAME(f.referenced_object_id) + N'.' + COL_NAME(k.referenced_object_id, k.referenced_column_id)
                   + N':' + f.delete_referential_action_desc
            FROM sys.foreign_keys f JOIN sys.foreign_key_columns k ON k.constraint_object_id = f.object_id
            WHERE f.schema_id = SCHEMA_ID(N'farelang') AND OBJECT_SCHEMA_NAME(f.referenced_object_id) = N'farelang'
              AND f.is_disabled = 0 AND f.is_not_trusted = 0 AND f.update_referential_action = 0
            """;
        RequireSet([
            "FareRules.FareMatrixVersionEntityId>FareMatrixVersions.Id:CASCADE",
            "FarePublications.VersionId>FareMatrixVersions.Id:NO_ACTION", "Trips.route_id>Routes.route_id:NO_ACTION",
            "StopTimes.trip_id>Trips.trip_id:NO_ACTION", "StopTimes.stop_id>Stops.stop_id:NO_ACTION"
        ], await ReadNamesAsync(db, tx, links), "trusted foreign keys");
    }

    internal static string Normalize(string sql) =>
        new string(sql.Where(c => !char.IsWhiteSpace(c) && c is not ('(' or ')' or '[' or ']')).ToArray()).ToLowerInvariant();

    internal static void RequireSet(IEnumerable<string> expected, IEnumerable<string> actual, string category)
    {
        if (!expected.Order(StringComparer.Ordinal).SequenceEqual(actual.Order(StringComparer.Ordinal)))
            throw new TransferException($"Incompatible destination {category}.");
    }

    private static async Task<List<string>> ReadNamesAsync(SqlConnection db, SqlTransaction tx, string sql)
    {
        var names = new List<string>();
        await using var command = new SqlCommand(sql, db, tx);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            names.Add(reader.GetString(0));
        return names;
    }
}
