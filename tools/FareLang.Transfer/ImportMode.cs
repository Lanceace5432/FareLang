using Microsoft.Data.SqlClient;

namespace FareLang.Transfer;

internal enum ImportMode { Rehearsal, FailureRehearsal, Commit, TransitFailure, FixtureCommit }

internal static class ImportOptions
{
    public const string DisposableDatabase = "FareLang99_Rehearsal";

    public const string FixtureCommitDatabase = "FareLang99_CommitTest";

    // Both approved sources share this guard with docs/preflight-import-99.sql.
    private static readonly HashSet<string> ReservedDatabases = new(StringComparer.OrdinalIgnoreCase)
    {
        DisposableDatabase, FixtureCommitDatabase, "FareLang99_Acceptance", "FareLang119_Demo", "FareLang99_LocalDemo"
    };

    internal static void RejectPackageSettings(Func<string, string?> setting)
    {
        if (new[] { "FARELANG_PACKAGE", "FARELANG_PACKAGE_MANIFEST_SHA256", "FARELANG_EXPECTED_DATABASE" }
            .Any(key => !string.IsNullOrEmpty(setting(key))))
            throw new TransferException("Package settings require --verify-package or --commit-package.");
    }

    internal static void RejectFixtureSettings(Func<string, string?> setting)
    {
        if (new[] { "FARELANG_FIXTURE_SOURCE", "FARELANG_FIXTURE_ROUTE_IDS_FILE",
                "FARELANG_FIXTURE_COMMIT_TARGET", "FARELANG_REHEARSAL_TARGET" }
            .Any(key => !string.IsNullOrEmpty(setting(key))))
            throw new TransferException("Clear all fixture settings before using operational inputs.");
    }

    public static ImportMode Parse(string[] args) => args switch
    {
        [] => ImportMode.Rehearsal,
        ["--rehearse-failure"] => ImportMode.FailureRehearsal,
        ["--rehearse-transit-failure"] => ImportMode.TransitFailure,
        ["--commit-fixture"] => ImportMode.FixtureCommit,
        ["--commit"] => ImportMode.Commit,
        _ => throw new TransferException("Use no arguments or one transfer option. Do not combine package, PostgreSQL or fixture modes.")
    };

    public static string TargetVariable(ImportMode mode) => mode switch
    {
        ImportMode.Commit => "FARELANG_TARGET",
        ImportMode.FixtureCommit => "FARELANG_FIXTURE_COMMIT_TARGET",
        ImportMode.Rehearsal or ImportMode.FailureRehearsal or ImportMode.TransitFailure => "FARELANG_REHEARSAL_TARGET",
        _ => throw new TransferException("Invalid transfer mode.")
    };

    public static string CheckTarget(string connection, ImportMode mode)
    {
        var settings = new SqlConnectionStringBuilder(connection);
        var parts = settings.DataSource.Split('\\');
        var host = parts[0];
        bool local = host is "." or "127.0.0.1" or "::1" ||
            host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.Equals("(local)", StringComparison.OrdinalIgnoreCase) ||
            host.Equals("(localdb)", StringComparison.OrdinalIgnoreCase) ||
            host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
        if (!local || parts.Length > 2 || settings.AttachDBFilename.Length != 0 ||
            settings.FailoverPartner.Length != 0 || string.IsNullOrWhiteSpace(settings.InitialCatalog))
            throw new TransferException("Specify an explicit local SQL Server database without attach or failover.");

        CheckDatabase(settings.InitialCatalog, mode);
        return settings.InitialCatalog;
    }

    // Repeat the check against the connected database before acquiring write locks.
    public static void CheckDatabase(string database, ImportMode mode)
    {
        if (mode == ImportMode.Commit)
        {
            if (ReservedDatabases.Contains(database.Trim()))
                throw new TransferException("Operational commit is forbidden on fixture, acceptance or demo databases.");
        }
        else if (mode == ImportMode.FixtureCommit)
        {
            if (database != FixtureCommitDatabase)
                throw new TransferException("Synthetic commits require the dedicated FareLang99_CommitTest database.");
        }
        else if (mode is not (ImportMode.Rehearsal or ImportMode.FailureRehearsal or ImportMode.TransitFailure) || database != DisposableDatabase)
            throw new TransferException("Rehearsals require the dedicated local FareLang99_Rehearsal database.");
    }

    // Only change write order for the early failure. All modes lock in the
    // same canonical order. Stable ordering keeps Routes before Trips.
    public static IEnumerable<TransferMapping> WriteOrder(ImportMode mode) =>
        mode == ImportMode.TransitFailure
            ? TransferMapping.Tables.OrderBy(m => m.Target is "Routes" or "Trips" ? 0 : 1)
            : TransferMapping.Tables;

    public static void Checkpoint(ImportMode mode, TransferMapping completed)
    {
        if (mode == ImportMode.TransitFailure && completed.Target == "Trips")
        {
            Console.WriteLine("Failure rehearsal reached the checkpoint after Routes and Trips, before fare identities.");
            throw new TransferException("Injected rehearsal failure before identity writes.");
        }
        if (mode == ImportMode.FailureRehearsal && completed == TransferMapping.Rules)
        {
            Console.WriteLine("Failure rehearsal reached the checkpoint after both fare identity tables.");
            throw new TransferException("Injected rehearsal failure after both identity tables were copied.");
        }
    }
}
