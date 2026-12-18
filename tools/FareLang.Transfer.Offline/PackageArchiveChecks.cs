using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using FareLang.Transfer;

internal static class PackageArchiveChecks
{
    private const string Inner = "Approved/SHA256.csv";
    private const string Outer = "Handover-SHA256.csv";
    private const string Routes = "Approved/tables/Routes.csv";

    public static void Run()
    {
        var files = TransferMapping.Tables.ToDictionary(m => $"Approved/tables/{m.Target}.csv", m => m.Target);
        foreach (var path in new[] { "comparison/route_stops.csv", "comparison/reviewed_route_stops.csv",
            "mapping.csv", "README.txt", "routes.approved.txt", "snapshot.json" })
            files.Add("Approved/" + path, "synthetic " + path);
        for (int i = 0; i < 9; i++)
            files.Add($"Evidence/{i}.txt", $"synthetic evidence {i}");
        files[Inner] = Manifest(files, true);
        files[Outer] = Manifest(files, false);
        var pin = Digest(files[Inner]);
        int passed = 0;

        void Accept(Dictionary<string, string> package, string? expected)
        {
            var result = Read(package, expected);
            if (result.Count != package.Count || package.Any(p =>
                !result.TryGetValue(p.Key, out var bytes) || !bytes.SequenceEqual(Encoding.UTF8.GetBytes(p.Value))))
                throw new Exception("Package contents changed during verification.");
            passed++;
        }

        void Reject(string scenario, Action check)
        {
            try { check(); }
            catch (TransferException) { passed++; return; }
            throw new Exception($"Package unexpectedly accepted {scenario}.");
        }

        Accept(files, null);
        Accept(files, pin);
        Reject("malformed ZIP", () => PackageArchive.Read(new MemoryStream([1, 2, 3]), null));
        Reject("malformed pin", () => Read(files, "bad"));
        Reject("missing entry", () => Read(files.Where(p => p.Key != Routes)));
        Reject("extra entry", () => Read(files.Append(new("extra.txt", "extra"))));
        Reject("duplicate ZIP name", () => Read(files.Select(p =>
            p.Key == "Evidence/1.txt" ? new KeyValuePair<string, string>("Evidence/0.txt", p.Value) : p)));
        Reject("changed evidence", () => Read(new Dictionary<string, string>(files) { ["Evidence/0.txt"] = "changed" }));

        // Rebuild the outer manifest to isolate failures in the inner manifest and inventory.
        var changed = new Dictionary<string, string>(files) { [Routes] = "changed" };
        changed[Outer] = Manifest(changed, false);
        Reject("stale inner hash", () => Read(changed));
        changed[Inner] = Manifest(changed, true);
        changed[Outer] = Manifest(changed, false);
        Accept(changed, null);
        Reject("replaced package with original custody pin", () => Read(changed, pin));
        changed["Approved/tables/Unexpected.csv"] = changed[Routes];
        changed.Remove(Routes);
        changed[Inner] = Manifest(changed, true);
        changed[Outer] = Manifest(changed, false);
        Reject("renamed table with valid checksums", () => Read(changed));

        var oversized = new Dictionary<string, string>(files) { ["Evidence/0.txt"] = new string('a', 512 * 1024 + 1) };
        oversized[Outer] = Manifest(oversized, false);
        Reject("oversized compressed entry", () => Read(oversized));
        foreach (var name in new[] { "../outside.txt", "/root.txt", @"Evidence\0.txt", "EVIDENCE/1.TXT" })
        {
            var unsafePath = new Dictionary<string, string>(files) { [name] = files["Evidence/0.txt"] };
            unsafePath.Remove("Evidence/0.txt");
            unsafePath[Outer] = Manifest(unsafePath, false);
            Reject("unsafe path", () => Read(unsafePath));
        }
        foreach (var index in new[] { Inner, Outer })
        {
            var rows = files[index].Split("\r\n");
            rows[1] = rows[2]; // Row count stays correct but one path is missing.
            var duplicate = new Dictionary<string, string>(files) { [index] = string.Join("\r\n", rows) };
            if (index == Inner)
                duplicate[Outer] = Manifest(duplicate, false);
            Reject("duplicate manifest row", () => Read(duplicate));
        }
        Console.WriteLine($"Package archive checks passed: {passed}");
    }

    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string Manifest(Dictionary<string, string> files, bool inner)
    {
        var csv = new StringBuilder(inner ? "path,sha256\r\n" : "Path,SHA256\r\n");
        foreach (var (path, value) in files)
        {
            if (path == Outer || inner && (path == Inner || !path.StartsWith("Approved/", StringComparison.Ordinal)))
                continue;
            csv.Append(inner ? path["Approved/".Length..].Replace('/', '\\') : path)
                .Append(',').Append(Digest(value)).Append("\r\n");
        }
        return csv.ToString();
    }

    private static Dictionary<string, byte[]> Read(IEnumerable<KeyValuePair<string, string>> files, string? pin = null)
    {
        using var input = new MemoryStream();
        using (var zip = new ZipArchive(input, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in files)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        input.Position = 0;
        return PackageArchive.Read(input, pin);
    }
}
