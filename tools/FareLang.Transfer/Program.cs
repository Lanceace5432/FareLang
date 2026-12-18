using FareLang.Transfer;
using Microsoft.Data.SqlClient;
using Npgsql;

try
{
    var mode = ImportOptions.Parse(args);
    var targetVariable = ImportOptions.TargetVariable(mode);
    if (mode == ImportMode.Commit && new[] { "FARELANG_FIXTURE_SOURCE", "FARELANG_FIXTURE_ROUTE_IDS_FILE",
            "FARELANG_FIXTURE_COMMIT_TARGET", "FARELANG_REHEARSAL_TARGET" }
        .Any(key => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key))))
        throw new TransferException("Operational commit is disabled in a fixture session.");
    var sourceVariable = SourceGuard.Variable(mode);
    var source = Environment.GetEnvironmentVariable(sourceVariable);
    var target = Environment.GetEnvironmentVariable(targetVariable);
    if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(target))
    {
        Console.Error.WriteLine($"Set {sourceVariable} and {targetVariable} for this process.");
        return 2;
    }
    ImportOptions.CheckTarget(target, mode);
    AppContext.SetSwitch("Npgsql.DisableDateTimeInfinityConversions", true);
    var manifest = mode == ImportMode.Commit ? "FARELANG_ROUTE_IDS_FILE" : "FARELANG_FIXTURE_ROUTE_IDS_FILE";
    var routes = RouteSelection.FromFile(Environment.GetEnvironmentVariable(manifest));
    var snapshot = await Snapshot.ReadAsync(source, routes, mode);
    await snapshot.CopyAsync(target);
    return 0;
}
catch (Exception error)
{
    // Driver messages can include credentials, server names, keys and audit data.
    Console.Error.WriteLine(error switch
    {
        TransferException e => e.Message,
        PostgresException e => $"PostgreSQL error {e.SqlState}. Check the source schema and read permissions.",
        SqlException e => $"SQL Server error {e.Number}. Check the target schema and permissions.",
        _ => $"Transfer failed ({error.GetType().Name}). Check both connections and the source values."
    });
    return 1;
}
