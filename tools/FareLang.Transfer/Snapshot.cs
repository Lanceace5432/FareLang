using System.Data;
using Npgsql;

namespace FareLang.Transfer;

internal sealed class TransferException(string message) : Exception(message);

internal sealed class Snapshot
{
    private readonly Dictionary<TransferMapping, DataTable> tables;
    private readonly PilotComparison pilot;
    private readonly RouteSelection selection;
    private readonly ImportMode mode;

    private Snapshot(Dictionary<TransferMapping, DataTable> tables, PilotComparison pilot, RouteSelection selection, ImportMode mode)
    {
        this.tables = tables;
        this.pilot = pilot;
        this.selection = selection;
        this.mode = mode;
    }

    public static async Task<Snapshot> ReadAsync(string source, RouteSelection selection, ImportMode mode)
    {
        SourceGuard.Validate(source, selection, mode);
        var ids = selection.ToArray();
        await using var db = new NpgsqlConnection(source);
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        await using var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", db, tx);
        await readOnly.ExecuteNonQueryAsync();
        await SourceGuard.VerifyAsync(db, tx, mode);

        async Task<DataTable> ReadTableAsync(string table, string query, bool scoped)
        {
            await using var command = new NpgsqlCommand(query, db, tx);
            if (scoped)
                command.Parameters.AddWithValue("routes", ids);
            await using var reader = await command.ExecuteReaderAsync();
            var rows = await SourceValues.ReadAsync(table, reader);
            Console.WriteLine($"Read {rows.Rows.Count} rows from {table}.");
            return rows;
        }

        // Resolve the entire manifest before reading fare or evidence data.
        var tables = new Dictionary<TransferMapping, DataTable>();
        var routes = TransferMapping.Routes;
        var selected = await ReadTableAsync(routes.Target, routes.SourceQuery, true);
        selection.RequireExactMatch(selected.AsEnumerable().Select(row => row.Field<string>("route_id")!));
        tables.Add(routes, selected);
        foreach (var map in TransferMapping.Tables)
        {
            if (map == routes)
                continue;
            tables.Add(map, await ReadTableAsync(map.Target, map.SourceQuery, map.Filter != null));
        }

        const string scope = " WHERE route_id = ANY (@routes)";
        var pilot = new PilotComparison(
            await ReadTableAsync("route_stops", PilotComparison.BaseQuery + scope, true),
            await ReadTableAsync("reviewed_route_stops", PilotComparison.SourceQuery + scope, true));
        SourceGuard.CheckCounts(tables, mode);
        await tx.CommitAsync();
        return new Snapshot(tables, pilot, selection, mode);
    }

    internal static Snapshot FromPackage(Dictionary<TransferMapping, DataTable> tables,
        PilotComparison pilot, RouteSelection selection)
    {
        if (!selection.MatchesApprovedManifest)
            throw new TransferException("Expected the original approved route manifest.");
        SourceGuard.CheckCounts(tables, ImportMode.Commit);
        return new Snapshot(tables, pilot, selection, ImportMode.Commit);
    }

    internal void Validate()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        var current = SnapshotValidation.Validate(tables, selection, today);
        pilot.Validate(current, tables);
        if (mode == ImportMode.Commit)
            ApprovedSnapshot.Validate(tables, current);
    }

    public async Task CopyAsync(string target)
    {
        Validate();
        await new TargetImport(tables, pilot).ExecuteAsync(target, mode);
    }
}
