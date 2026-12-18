using System.Data;
using System.Globalization;
using Npgsql;

namespace FareLang.Transfer;

internal static class SourceGuard
{
    private const string Database = "farelang99_fixture";
    private const string Reader = "farelang99_reader";
    private const string Prefix = "FL99_TEST_";

    public static string Variable(ImportMode mode) => mode switch
    {
        ImportMode.Commit => "FARELANG_SOURCE",
        ImportMode.Rehearsal or ImportMode.TransitFailure or ImportMode.FailureRehearsal or ImportMode.FixtureCommit
            => "FARELANG_FIXTURE_SOURCE",
        _ => throw new TransferException("Unknown source mode.")
    };

    // Check before opening the connection. No host aliases, multi-host fallback,
    // inherited database name, role switching or production manifest in fixture runs.
    public static void Validate(string connection, RouteSelection selection, ImportMode mode)
    {
        _ = Variable(mode);
        var settings = new NpgsqlConnectionStringBuilder(connection);
        if (mode == ImportMode.Commit)
        {
            if (Database.Equals(settings.Database, StringComparison.OrdinalIgnoreCase) ||
                Reader.Equals(settings.Username, StringComparison.OrdinalIgnoreCase) ||
                selection.ToArray().Any(id => id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)))
                throw new TransferException("Fixture inputs cannot be used for an operational commit.");
            if (!selection.MatchesApprovedManifest)
                throw new TransferException("Route manifest differs from the approved #120 file. Check the original bytes.");
            return;
        }

        if (settings.Host != "127.0.0.1" || settings.Port != 5432 ||
            settings.Database != Database || settings.Username != Reader || !string.IsNullOrEmpty(settings.Options))
            throw new TransferException("Require the dedicated PostgreSQL fixture reader on IPv4 loopback port 5432.");

        var expected = Enumerable.Range(1, 63).Select(i => Prefix + "R_" + i.ToString("D3", CultureInfo.InvariantCulture))
            .Append("MJ_OSM_9279677").Append("MJ_OSM_9279638");
        selection.RequireExactMatch(expected);
    }

    // Verify the actual session in the same read-only snapshot before any data reads.
    public static async Task VerifyAsync(NpgsqlConnection db, NpgsqlTransaction tx, ImportMode mode)
    {
        const string session = """
            SELECT current_database(), current_user::text, session_user::text,
                   coalesce(inet_server_addr() = inet '127.0.0.1' AND inet_client_addr() = inet '127.0.0.1'
                            AND inet_server_port() = 5432, false),
                   to_regclass('farelang.fixture_99') IS NOT NULL,
                   current_setting('transaction_read_only') = 'on'
                     AND current_setting('transaction_isolation') = 'repeatable read'
            """;
        await using (var command = new NpgsqlCommand(session, db, tx))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            if (!await reader.ReadAsync() || !reader.GetBoolean(5))
                throw new TransferException("Expected a read-only repeatable-read snapshot.");
            CheckSession(mode, reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetBoolean(3), reader.GetBoolean(4));
        }

        if (mode == ImportMode.Commit)
            return;

        const string permissions = """
            SELECT (SELECT count(*) = 1 AND bool_and(tag = 'farelang99-synthetic-v1') FROM farelang.fixture_99)
                AND NOT (rolsuper OR rolcreaterole OR rolcreatedb OR rolreplication OR rolbypassrls)
                AND NOT EXISTS (SELECT FROM pg_auth_members WHERE member = r.oid)
                AND NOT has_database_privilege(current_database(), 'CREATE,TEMP')
                AND NOT EXISTS (
                    SELECT FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname IN ('public','farelang') AND c.relkind IN ('r','v')
                      AND (has_schema_privilege(n.oid, 'CREATE')
                           OR has_table_privilege(c.oid, 'INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES')
                           OR has_any_column_privilege(c.oid, 'INSERT,UPDATE,REFERENCES')))
            FROM pg_roles r WHERE rolname = current_user
            """;
        await using var guard = new NpgsqlCommand(permissions, db, tx);
        if (await guard.ExecuteScalarAsync() is not true)
            throw new TransferException("Fixture marker or reader permissions failed verification.");
    }

    internal static void CheckSession(ImportMode mode, string database, string role, string login, bool local, bool marked)
    {
        if (mode == ImportMode.Commit)
        {
            if (marked || database == Database || role == Reader || login == Reader)
                throw new TransferException("Operational import rejected a fixture session.");
        }
        else if (!local || !marked || database != Database || role != Reader || login != Reader)
            throw new TransferException("Connected session does not match the isolated fixture.");
    }

    public static void CheckCounts(IReadOnlyDictionary<TransferMapping, DataTable> tables,
        ImportMode mode = ImportMode.Rehearsal)
    {
        foreach (var map in TransferMapping.Tables)
        {
            var (fixture, approved) = map.Target switch
            {
                "FareMatrixVersions" => (3, 1),
                "FareRules" => (6, 2),
                "FarePublications" => (1, 0),
                "Routes" or "Trips" => (65, 65),
                "Stops" => (151, 1152),
                "StopTimes" => (215, 1642),
                "TripDistanceReadings" => (27, 26),
                "TripServiceReviews" => (2, 0),
                _ => throw new TransferException("Unknown transfer table.")
            };
            int expected = mode == ImportMode.Commit ? approved : fixture;
            if (!tables.TryGetValue(map, out var table) || table.Rows.Count != expected)
                throw new TransferException($"Expected {expected} rows in {map.Target}.");
        }
    }
}
