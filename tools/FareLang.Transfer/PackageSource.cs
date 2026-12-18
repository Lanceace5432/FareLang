using System.Data;
using System.Globalization;
using System.Text.Json;

namespace FareLang.Transfer;

internal static class PackageSource
{
    private static readonly string[] ViewColumns =
        ["route_id", "trip_id", "vehicle", "stop_sequence", "stop_id", "stop_name",
         "latitude", "longitude", "cumulative_km", "confidence"];

    internal static async Task RunAsync(bool commit, Func<string, string?> setting)
    {
        var path = setting("FARELANG_PACKAGE");
        var pin = setting("FARELANG_PACKAGE_MANIFEST_SHA256");
        if (string.IsNullOrWhiteSpace(path))
            throw new TransferException("Set FARELANG_PACKAGE to the private handover ZIP.");
        if (!string.IsNullOrEmpty(setting("FARELANG_SOURCE")) || !string.IsNullOrEmpty(setting("FARELANG_ROUTE_IDS_FILE")))
            throw new TransferException("Clear PostgreSQL and external route settings for package input.");

        string? target = null;
        if (commit)
        {
            target = setting("FARELANG_TARGET");
            CheckRelease(pin, target, setting("FARELANG_EXPECTED_DATABASE"));
        }

        Dictionary<string, byte[]> files;
        using (var stream = File.OpenRead(path))
            files = PackageArchive.Read(stream, pin);
        var snapshot = Read(files);
        if (!commit)
        {
            snapshot.Validate();
            Console.WriteLine("Package validated offline. 2,953 rows, 26 visits per view, 26,971 forward pairs. No database opened.");
            Console.WriteLine(pin == null
                ? "Internal checks only. An independent manifest digest is required for a load."
                : "Approved manifest matches the supplied digest.");
            return;
        }

        await snapshot.CopyAsync(target!);
    }

    internal static void CheckRelease(string? pin, string? target, string? expected)
    {
        if (pin is not { Length: 64 } || !pin.All(char.IsAsciiHexDigit))
            throw new TransferException("Require FARELANG_PACKAGE_MANIFEST_SHA256 from the independent custody receipt.");
        if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(expected) ||
            expected.Trim() != expected || ImportOptions.CheckTarget(target, ImportMode.Commit) != expected ||
            expected.Equals("FareLang99_Acceptance", StringComparison.OrdinalIgnoreCase) ||
            expected.Equals("FareLang119_Demo", StringComparison.OrdinalIgnoreCase))
            throw new TransferException("Require FARELANG_TARGET and a matching approved FARELANG_EXPECTED_DATABASE.");
    }

    private static Snapshot Read(Dictionary<string, byte[]> files)
    {
        var selection = RouteSelection.FromBytes(files["Approved/routes.approved.txt"]);
        using var metadata = JsonDocument.Parse(files["Approved/snapshot.json"]);
        var observed = metadata.RootElement.GetProperty("observed_at").GetDateTimeOffset();
        if (observed != new DateTimeOffset(2026, 12, 18, 7, 7, 50, TimeSpan.Zero).AddMicroseconds(205646))
            throw new TransferException("Expected the approved December 18 observation.");

        using var mapping = PackageCsv.Parse(files["Approved/mapping.csv"]).GetEnumerator();
        if (!mapping.MoveNext() ||
            !mapping.Current.SequenceEqual(["relativePath", "purpose", "source", "rows", "fields", "sha256"]))
            throw new TransferException("Unexpected package mapping header.");

        DataTable Load(string name, string source, string[] columns, bool view = false)
        {
            string purpose = view ? "comparison" : "tables";
            var path = $"{purpose}/{name}.csv";
            var bytes = files["Approved/" + path];
            var table = PackageCsv.Read(name, bytes, columns, name == "reviewed_route_stops" ? observed.UtcDateTime : null);
            if (!mapping.MoveNext() || mapping.Current is not [var relative, var kind, var origin, var rows, var fields, var digest] ||
                relative?.Replace('\\', '/') != path || kind != purpose || origin != source ||
                rows != table.Rows.Count.ToString(CultureInfo.InvariantCulture) || fields != string.Join(',', columns) ||
                !PackageArchive.Matches(bytes, digest))
                throw new TransferException("Package mapping differs from the approved table or view.");
            return table;
        }

        var tables = TransferMapping.Tables.ToDictionary(m => m, m => Load(m.Target, m.Source, m.Columns));
        var pilot = new PilotComparison(
            Load("route_stops", "farelang.route_stops", ViewColumns, true),
            Load("reviewed_route_stops", "farelang.reviewed_route_stops", [.. ViewColumns, "fare_eligible"], true));
        if (mapping.MoveNext())
            throw new TransferException("Unexpected extra mapping.");
        return Snapshot.FromPackage(tables, pilot, selection);
    }
}
