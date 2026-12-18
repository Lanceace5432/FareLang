using FareLang.Transfer;
using System.Data;
using System.Text;
using System.Text.Json;
using System.Globalization;
using static FareLang.Transfer.ImportMode;
using static FareLang.Transfer.ImportOptions;

internal static class FixtureChecks
{
    public static async Task Run()
    {
        var passed = 0;
        void Check(bool condition) { if (!condition) throw new Exception($"Failed offline case {passed + 1}"); passed++; }
        void Reject(Action run) { try { run(); } catch (TransferException) { passed++; return; } throw new Exception($"Unexpected pass at {passed + 1}"); }
        const string pg = "Host=127.0.0.1;Port=5432;Database=farelang99_fixture;Username=farelang99_reader";
        const string test = "Server=.\\SQLEXPRESS;Database=FareLang99_CommitTest";
        const string rehearsal = "Server=.\\SQLEXPRESS;Database=FareLang99_Rehearsal";
        var ids = RouteSelection.FromFile("tools/FareLang.Transfer/fixtures/routes.fixture.txt");
        var partial = RouteSelection.Parse(["TEST_ONLY"]);
        Check(Parse(["--commit-fixture"]) == FixtureCommit);
        Check(Parse(["--rehearse-transit-failure"]) == TransitFailure);
        foreach (var f in new[] { "--commit", "--rehearse-failure", "--rehearse-transit-failure", "--commit-fixture" })
        {
            Reject(() => Parse([f, "--commit-fixture"]));
            Reject(() => Parse(["--rehearse-transit-failure", f]));
        }
        foreach (var m in new[] { TransitFailure, FailureRehearsal, FixtureCommit, Rehearsal })
        {
            Check(SourceGuard.Variable(m) == "FARELANG_FIXTURE_SOURCE");
            SourceGuard.Validate(pg, ids, m); Check(true);
            foreach (var invalid in new[]{pg.Replace("127.0.0.1","example.invalid"),pg.Replace("127.0.0.1","127.0.0.1,127.0.0.2"),
            pg.Replace("5432","5433"),pg.Replace("99_fixture","99_other"),pg.Replace("reader","owner"),pg+";Options=-cfoo=bar"})
                Reject(() => SourceGuard.Validate(invalid, ids, m));
            Reject(() => SourceGuard.Validate(pg, partial, m));
            Reject(() => SourceGuard.CheckSession(m, "other", "farelang99_reader", "farelang99_reader", true, true));
            Reject(() => SourceGuard.CheckSession(m, "farelang99_fixture", "farelang99_reader", "other", true, true));
            Reject(() => SourceGuard.CheckSession(m, "farelang99_fixture", "farelang99_reader", "farelang99_reader", false, true));
            Reject(() => SourceGuard.CheckSession(m, "farelang99_fixture", "farelang99_reader", "farelang99_reader", true, false));
            SourceGuard.CheckSession(m, "farelang99_fixture", "farelang99_reader", "farelang99_reader", true, true); Check(true);
            Check(CheckTarget(m == FixtureCommit ? test : rehearsal, m) == (m == FixtureCommit ? FixtureCommitDatabase : DisposableDatabase));
            Reject(() => CheckTarget(m != FixtureCommit ? test : rehearsal, m));
            Reject(() => CheckDatabase("Other", m));
        }
        Reject(() => SourceGuard.Validate(pg, partial, Commit));
        Reject(() => SourceGuard.Validate("Database=other", ids, Commit));
        Reject(() => SourceGuard.CheckSession(Commit, "other", "other", "other", true, true));
        Reject(() => CheckTarget(test, Commit));
        Reject(() => CheckDatabase("farelang99_committest ", Commit));
        Check(TargetVariable(FixtureCommit) == "FARELANG_FIXTURE_COMMIT_TARGET");
        Check(TargetVariable(TransitFailure) == TargetVariable(FailureRehearsal));
        foreach (var m in Enum.GetValues<ImportMode>())
        {
            var order = WriteOrder(m).Select(x => x.Target).ToList();
            Check(order.Distinct().Count() == 9 && order.Count == 9);
            foreach (var (parent, child) in new[] { ("Routes", "Trips"), ("Trips", "StopTimes"), ("Stops", "StopTimes"), ("FareMatrixVersions", "FareRules"), ("FareMatrixVersions", "FarePublications") })
                Check(order.IndexOf(parent) < order.IndexOf(child));
            var written = new List<string>(); var actions = "";
            Task Step(string a) { actions += a; return Task.CompletedTask; }
            Task Stage() { foreach (var map in WriteOrder(m)) { written.Add(map.Target); Checkpoint(m, map); } return Task.CompletedTask; }
            bool injected = false;
            try { await ImportTransaction.RunAsync(m, Stage, () => Step("C"), () => Step("R"), () => Step("V")); }
            catch (TransferException ex) when (ex.Message.StartsWith("Injected")) { injected = true; }
            Check(injected == (m is FailureRehearsal or TransitFailure));
            Check(actions == (m is Commit or FixtureCommit ? "C" : "RV"));
            Check(m switch
            {
                TransitFailure => written.SequenceEqual(["Routes", "Trips"]),
                FailureRehearsal => written.SequenceEqual(["FareMatrixVersions", "FareRules"]),
                _ => written.Count == 9
            });
        }
        var json = JsonDocument.Parse(File.ReadAllText("FareLang/FareLang/Data/PilotMap.json"));
        var trips = json.RootElement.GetProperty("trips").EnumerateArray().ToArray();
        var points = trips.SelectMany(t => t.GetProperty("stops").EnumerateArray()).ToArray();
        var fixtureIds = ids.ToArray();
        var extras = fixtureIds.Count(id => id.StartsWith("FL99_TEST_R_"));
        Check(extras == 63 && !fixtureIds.Contains("FL99_TEST_R_064"));
        var types = new[] { 3, 6, 1, extras + trips.Length, extras + trips.Length, extras * 2 + points.Select(p => p.GetProperty("id").GetString()).Distinct().Count(), extras * 3 + points.Length, points.Length + 1, trips.Length };
        var tables = TransferMapping.Tables.Select((m, i) => (m, i)).ToDictionary(x => x.m, x => { var a = new DataTable(); a.Columns.Add("i", typeof(int)); for (int j = 0; j < types[x.i]; j++) a.Rows.Add(j); return a; });
        SourceGuard.CheckCounts(tables); Check(true);
        foreach (var t in tables.Values) { var row = t.Rows.Add(1234); Reject(() => SourceGuard.CheckCounts(tables)); t.Rows.Remove(row); }
        var opts = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        foreach (var t in trips)
        {
            string Q(JsonElement stop, string key) => JsonSerializer.Serialize(stop.GetProperty(key).GetString(), opts);
            string N(JsonElement stop, string key) => stop.GetProperty(key).GetDouble().ToString("G15", CultureInfo.InvariantCulture);
            var series = t.GetProperty("stops").EnumerateArray().Select((p, i) => "[" + string.Join(", ", (i + 1).ToString(), Q(p, "id"), Q(p, "name"), N(p, "lat"), N(p, "lng")) + "]");
            var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("[" + string.Join(", ", series) + "]")));
            Check(File.ReadAllText("docs/route-stops.sql").Contains(hash));
        }
        Console.WriteLine($"E.1 checks passed: {passed}");
        if (passed != 143) throw new Exception("FixtureChecks count mismatch");
    }
}
