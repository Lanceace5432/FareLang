using FareLang.Transfer;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Text.RegularExpressions;

internal static class CopyChecks
{
    public static async Task Run()
    {
        var stdout = Console.Out;
        var stderr = Console.Error;
        using var output = new StringWriter();
        Console.SetOut(output);
        Console.SetError(output);
        int count;
        try
        {
            count = await ExerciseCopies(output);
        }
        finally
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
        }
        Console.WriteLine($"{count} checks passed with simulated writes and a closed connection.");
        if (count != 37) throw new Exception("CopyChecks count mismatch");
    }

    private static async Task<int> ExerciseCopies(StringWriter output)
    {
        int count = 0;
        void Check(bool value) { if (!value) throw new Exception($"Failed check {count + 1}"); count++; }
        using var db = new SqlConnection();
        foreach (var mode in Enum.GetValues<ImportMode>())
        {
            using var copy = new SqlBulkCopy(db);
            var calls = 0;
            var timeout = mode == ImportMode.TransitFailure ? 120 : 30;
            output.GetStringBuilder().Clear();
            await TargetImport.CopyTableAsync(mode, copy, "Routes", 65, () =>
            {
                calls++;
                Check(copy.BulkCopyTimeout == timeout);
                Check(output.ToString().Contains($"Routes, 65 rows, timeout {timeout} s."));
                return Task.CompletedTask;
            });
            Check(calls == 1);
            Check(Regex.IsMatch(output.ToString(), @"Bulk copy staged: Routes, 65 rows in \d+ ms \(uncommitted\)"));
        }
        var order = ImportOptions.WriteOrder(ImportMode.TransitFailure).ToArray();
        Check(order[0].Target == "Routes" && order[1].Target == "Trips");
        foreach (bool fail in new[] { true, false })
        {
            output.GetStringBuilder().Clear();
            int writes = 0, undo = 0, observed = 0;
            var error = new TimeoutException("private sentinel");
            try
            {
                await ImportTransaction.RunAsync(ImportMode.TransitFailure, async () =>
                {
                    foreach (var map in order)
                    {
                        using var copy = new SqlBulkCopy(db);
                        await TargetImport.CopyTableAsync(ImportMode.TransitFailure, copy, map.Target, 65, async () =>
                        {
                            writes++; await Task.Yield(); if (fail) throw error;
                        });
                        ImportOptions.Checkpoint(ImportMode.TransitFailure, map);
                    }
                }, () => throw new Exception("Unexpected commit"), () => { undo++; return Task.CompletedTask; },
                   () => { observed++; return Task.CompletedTask; });
                throw new Exception("No failure");
            }
            catch (Exception ex)
            {
                Check(fail ? ReferenceEquals(ex, error) : ex is TransferException && ex.Message == "Injected rehearsal failure before identity writes.");
            }
            var log = output.ToString();
            Check(writes == (fail ? 1 : 2) && undo == 1 && observed == 1);
            Check(log.Contains("Rollback acknowledged."));
            Check(!log.Contains("private sentinel"));
            Check(log.Contains("Bulk copy failed: Routes after ") == fail);
            Check(log.Contains("Bulk copy staged: Trips") == !fail);
            Check(log.Contains("after Routes and Trips, before fare identities.") == !fail);
            Check(db.State == ConnectionState.Closed);
        }
        return count;
    }
}
