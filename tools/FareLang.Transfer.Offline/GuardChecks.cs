using System.Data;
using FareLang.Transfer;
using static FareLang.Transfer.ImportMode;

internal static class GuardChecks
{
    public static async Task Run()
    {
        var good = 0;
        void Check(bool condition) { if (!condition) throw new Exception("Unexpected assertion result " + (good + 1)); good++; }
        void Reject(Action f) { try { f(); } catch (TransferException x) { Check(!x.Message.Contains("PRIVATE")); return; } throw new Exception("Expected rejection " + (good + 1)); }
        Check(ImportOptions.Parse([]) == Rehearsal);
        Check(ImportOptions.Parse(["--commit"]) == Commit);
        Check(ImportOptions.Parse(["--rehearse-failure"]) == FailureRehearsal);
        Reject(() => ImportOptions.Parse(["--commit", "--rehearse-failure"]));
        Reject(() => ImportOptions.Parse(["--commit", "--commit"]));
        Reject(() => ImportOptions.Parse(["--unknown"]));
        Check(ImportOptions.TargetVariable(Commit) != ImportOptions.TargetVariable(Rehearsal));
        Check(ImportOptions.TargetVariable(FailureRehearsal) == ImportOptions.TargetVariable(Rehearsal));
        const string disposable = "FareLang99_Rehearsal";
        const string dedicated = "Server=.\\SQLEXPRESS;Database=FareLang99_Rehearsal";
        const string other = "Server=localhost;Database=Other";
        Check(ImportOptions.CheckTarget(dedicated, FailureRehearsal) == disposable);
        Check(ImportOptions.CheckTarget(dedicated, Rehearsal) == disposable);
        Check(ImportOptions.CheckTarget(other, Commit) == "Other");
        Reject(() => ImportOptions.CheckTarget(dedicated, Commit));
        Reject(() => ImportOptions.CheckTarget(other, Rehearsal));
        Reject(() => ImportOptions.CheckTarget(other, FailureRehearsal));
        Reject(() => ImportOptions.CheckTarget("Server=remote.invalid;Database=FareLang99_Rehearsal", FailureRehearsal));
        Reject(() => ImportOptions.CheckTarget("Server=localhost", Commit));
        Reject(() => ImportOptions.CheckTarget(dedicated + ";Failover Partner=other", FailureRehearsal));
        Reject(() => ImportOptions.CheckTarget(dedicated + ";AttachDbFilename=fake", FailureRehearsal));
        foreach (var name in new[] { disposable, "FareLang99_CommitTest", "FareLang99_Acceptance",
                     "FareLang119_Demo", "FareLang99_LocalDemo" })
        {
            Reject(() => ImportOptions.CheckTarget($"Server=localhost;Database={name}", Commit));
            Reject(() => ImportOptions.CheckDatabase($" {name.ToLowerInvariant()} ", Commit));
        }
        Reject(() => ImportOptions.CheckDatabase("PRIVATE", FailureRehearsal));
        Reject(() => ImportOptions.CheckDatabase(disposable, (ImportMode)75));
        foreach (var mode in new[] { Rehearsal, Commit }) foreach (var map in TransferMapping.Tables) ImportOptions.Checkpoint(mode, map);
        Check(true);
        Reject(() => ImportOptions.Checkpoint(FailureRehearsal, TransferMapping.Rules));
        var ms = TargetSchema.Migration;
        TargetSchema.CheckHistory([ms]); Check(true);
        Reject(() => TargetSchema.CheckHistory([]));
        Reject(() => TargetSchema.CheckHistory([ms, ms]));
        Reject(() => TargetSchema.CheckHistory(["20261217141050_InitialSqlServer"]));
        foreach (var c in new[] { "BaseFare", "RatePerKm" })
        {
            Check(TargetSchema.Fits(c, "decimal", 9, 18, 2)); Check(!TargetSchema.Fits(c, "decimal", 9, 18, 6));
        }
        Check(TargetSchema.Fits("cumulative_km", "decimal", 9, 18, 9));
        Check(!TargetSchema.Fits("cumulative_km", "decimal", 9, 18, 6));
        Check(!TargetSchema.Fits("trip_id", "nvarchar", 200, 0, 0));
        Check(TargetSchema.Fits("trip_id", "nvarchar", 400, 0, 0));
        Check(!TargetSchema.Fits("trip_fingerprint", "nvarchar", 128, 0, 0));
        Check(TargetSchema.Fits("reviewed_at", "datetime2", 8, 0, 6));
        Check(!TargetSchema.Fits("reviewed_at", "datetime2", 8, 0, 3));
        Check(TargetSchema.Normalize("([Status]=(0))") == "status=0");
        Check(TargetSchema.Normalize("(CONVERT([bit],(0)))") == "convertbit,0");
        Reject(() => TargetSchema.RequireSet(["one", "two"], ["one", "one"], "test"));
        TargetSchema.RequireSet(["one", "two"], ["two", "one"], "test"); Check(true);
        var fresh = new IdentityState(null, null);
        fresh.RequireFresh(); Check(true);
        Reject(() => new IdentityState(1, null).RequireFresh());
        Reject(() => new IdentityState(null, 1).RequireFresh());
        var data = new Dictionary<TransferMapping, DataTable>();
        foreach (var item in new[] { TransferMapping.Versions, TransferMapping.Rules })
        {
            var table = new DataTable(); table.Columns.Add("Id", typeof(int)); table.Rows.Add(1); table.Rows.Add(9); data.Add(item, table);
        }
        new IdentityState(9, 9).CheckHeadroom(data); Check(true);
        Reject(() => new IdentityState(9, 8).CheckHeadroom(data));
        Reject(() => new IdentityState(null, 9).CheckHeadroom(data));
        Reject(() => new IdentityState(int.MaxValue, 9).CheckHeadroom(data));
        Console.WriteLine($"Mode, metadata and allocation checks: {good} passed");
        var before = good;
        async Task Sim(ImportMode mode, string failures, string expected, string? message)
        {
            var calls = "";
            Task Step(string name)
            {
                calls += name;
                if (failures.Contains(name)) return Task.FromException(new InvalidOperationException("PRIVATE"));
                if (name == "S" && mode == FailureRehearsal && !failures.Contains("skip")) ImportOptions.Checkpoint(mode, TransferMapping.Rules);
                return Task.CompletedTask;
            }
            Exception? result = null;
            try { await ImportTransaction.RunAsync(mode, () => Step("S"), () => Step("C"), () => Step("R"), () => Step("I")); }
            catch (Exception e) { result = e; }
            if (calls != expected || (message == null ? result != null : result == null || !result.Message.Contains(message, StringComparison.OrdinalIgnoreCase)) ||
               (result is TransferException && result.Message.Contains("PRIVATE"))) throw new Exception("Simulation failed " + calls + " " + result?.GetType().Name);
            if (failures.IndexOfAny(['C', 'R', 'I']) >= 0 &&
                (result is not TransferException || !result.Message.Contains("Do not replay the import.")))
                throw new Exception("An uncertain outcome must explicitly forbid replay.");
            good++;
        }
        await Sim(Rehearsal, "", "SRI", null);
        await Sim(Commit, "", "SC", null);
        await Sim(FailureRehearsal, "", "SRI", "injected");
        await Sim(FailureRehearsal, "skip", "SRI", "checkpoint");
        await Sim(Commit, "S", "SRI", "PRIVATE");
        await Sim(Rehearsal, "S", "SRI", "PRIVATE");
        await Sim(Commit, "SR", "SR", "not confirmed");
        await Sim(Rehearsal, "R", "SR", "not confirmed");
        await Sim(Commit, "C", "SCRI", "commit");
        await Sim(Commit, "CR", "SCR", "unknown");
        await Sim(Commit, "CI", "SCRI", "could not be verified");
        await Sim(Rehearsal, "I", "SRI", "could not be verified");
        await Sim(Commit, "SI", "SRI", "could not be verified");
        Console.WriteLine($"Transaction simulations: {good - before} passed. Total Phase D checks: {good} passed.");
        if (good != 71) throw new Exception("GuardChecks count mismatch");
    }
}
