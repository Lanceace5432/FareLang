using System.Data;
using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace FareLang.Transfer;

internal sealed class TargetImport(IReadOnlyDictionary<TransferMapping, DataTable> tables, PilotComparison pilot)
{
    public async Task ExecuteAsync(string target, ImportMode mode)
    {
        string expected = ImportOptions.CheckTarget(target, mode);
        await using var db = new SqlConnection(target);
        await db.OpenAsync();
        await using var tx = (SqlTransaction)await db.BeginTransactionAsync(IsolationLevel.Serializable);
        IdentityState? before = null;

        async Task StageAsync()
        {
            var preflight = Stopwatch.StartNew();
            Console.WriteLine("Checking target, locks, schema and identities.");
            await TargetSchema.CheckDatabaseAsync(db, tx, expected, mode);
            await LockEmptyAsync(db, tx);
            await TargetSchema.VerifyAsync(db, tx);
            var initial = await IdentityState.ReadAsync(db, tx);
            initial.RequireFresh();
            before = initial;
            Console.WriteLine("Target preflight passed. Nine empty tables locked, two unused identities.");
            Console.WriteLine($"Target preflight elapsed: {preflight.ElapsedMilliseconds} ms.");

            foreach (var map in ImportOptions.WriteOrder(mode))
            {
                var name = $"[farelang].[{map.Target}]";
                using var copy = new SqlBulkCopy(db, SqlBulkCopyOptions.CheckConstraints |
                    SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls, tx) { DestinationTableName = name };
                foreach (var column in map.Columns)
                    copy.ColumnMappings.Add(column, column);
                await CopyTableAsync(mode, copy, map.Target, tables[map].Rows.Count,
                    () => copy.WriteToServerAsync(tables[map]));
                ImportOptions.Checkpoint(mode, map);
            }

            // Check the final state after all dependent rows have been loaded.
            foreach (var map in TransferMapping.Tables)
            {
                var projection = string.Join(", ", map.Columns.Select(column => $"[{column}]"));
                await VerifyAsync(db, tx, tables[map], $"SELECT {projection} FROM [farelang].[{map.Target}]");
            }
            await VerifyAsync(db, tx, pilot.Base, PilotComparison.BaseQuery);
            var reviewed = await ReadTargetAsync(db, tx, PilotComparison.TargetQuery);
            pilot.CheckOutput(reviewed, tables);
            Console.WriteLine($"Verified {reviewed.Rows.Count} reviewed visits against current evidence.");
            var loaded = await IdentityState.ReadAsync(db, tx);
            loaded.CheckHeadroom(tables);
            Console.WriteLine("Both identity counters allow new IDs above the imported keys.");
        }

        async Task InspectRollbackAsync()
        {
            if (before is not { } baseline)
                return; // Preflight failed before bulk copy could start.
            // The original transaction has ended. Take a separate read-only
            // observation on the same connection, never an automatic repair.
            await using var check = (SqlTransaction)await db.BeginTransactionAsync(IsolationLevel.Serializable);
            await LockEmptyAsync(db, check);
            var after = await IdentityState.ReadAsync(db, check);
            await check.RollbackAsync();
            Console.WriteLine("Post-rollback: nine tables empty. " +
                $"Version identity changed={baseline.Versions != after.Versions}, rule identity changed={baseline.Rules != after.Rules}.");
            if (after != baseline)
                throw new TransferException("Identity allocation changed. Retire this target and prepare a fresh one.");
        }

        Console.WriteLine($"Transfer mode: {mode}.");
        await ImportTransaction.RunAsync(mode, StageAsync, () => tx.CommitAsync(), () => tx.RollbackAsync(), InspectRollbackAsync);
        Console.WriteLine(mode is ImportMode.Commit or ImportMode.FixtureCommit
            ? "Import committed and acknowledged."
            : "Rehearsal rolled back. Empty tables and original identity counters verified.");
    }

    internal static async Task CopyTableAsync(ImportMode mode, SqlBulkCopy copy, string table,
        int rows, Func<Task> write)
    {
        // Bound memory-grant waits in the early failure test only. Never retry a write.
        if (mode == ImportMode.TransitFailure)
            copy.BulkCopyTimeout = 120;

        Console.WriteLine($"Bulk copy starting: {table}, {rows} rows, timeout {copy.BulkCopyTimeout} s.");
        var elapsed = Stopwatch.StartNew();
        try
        {
            await write();
        }
        catch
        {
            Console.Error.WriteLine($"Bulk copy failed: {table} after {elapsed.ElapsedMilliseconds} ms.");
            throw;
        }
        Console.WriteLine($"Bulk copy staged: {table}, {rows} rows in {elapsed.ElapsedMilliseconds} ms (uncommitted).");
    }

    private static async Task LockEmptyAsync(SqlConnection db, SqlTransaction tx)
    {
        // All sessions acquire every table in the same parent-first order,
        // including empty publications and review evidence. Never append.
        foreach (var map in TransferMapping.Tables)
        {
            await using var check = new SqlCommand(
                $"SELECT COUNT_BIG(*) FROM [farelang].[{map.Target}] WITH (TABLOCKX, HOLDLOCK)", db, tx);
            if (await check.ExecuteScalarAsync() is not long count || count != 0)
                throw new TransferException("Destination must be empty. Stop and reconcile independently. Do not replay the import.");
        }
    }

    private static async Task<DataTable> ReadTargetAsync(SqlConnection db, SqlTransaction tx, string sql)
    {
        await using var query = new SqlCommand(sql, db, tx);
        await using var reader = await query.ExecuteReaderAsync();
        var actual = new DataTable();
        for (var i = 0; i < reader.FieldCount; i++)
            actual.Columns.Add(reader.GetName(i), reader.GetFieldType(i));
        while (await reader.ReadAsync())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            actual.Rows.Add(values);
        }
        return actual;
    }

    private static async Task VerifyAsync(SqlConnection db, SqlTransaction tx, DataTable expected, string sql)
    {
        var actual = await ReadTargetAsync(db, tx, sql);
        if (actual.Rows.Count != expected.Rows.Count ||
            !expected.AsEnumerable().ToHashSet(DataRowComparer.Default).SetEquals(actual.AsEnumerable()))
            throw new TransferException($"Read-back mismatch in {expected.TableName}. Check precision and mappings.");
        Console.WriteLine($"Verified all fields in {actual.Rows.Count} {expected.TableName} rows.");
    }
}
