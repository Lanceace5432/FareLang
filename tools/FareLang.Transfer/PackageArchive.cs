using System.IO.Compression;
using System.Security.Cryptography;

namespace FareLang.Transfer;

// The December handover has 26 entries. Do not extract files, invoke helpers
// from the archive or reopen the path after checking its contents.
internal static class PackageArchive
{
    internal const string Manifest = "Approved/SHA256.csv";
    private const string Handover = "Handover-SHA256.csv";

    internal static Dictionary<string, byte[]> Read(Stream input, string? expectedManifestSha256)
    {
        try
        {
            if (!input.CanSeek || input.Length > 1024 * 1024)
                throw new TransferException("Expected the small, scoped #99 handover ZIP.");
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count != 26)
                throw new TransferException("Unexpected handover file count.");

            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long remaining = 2 * 1024 * 1024;
            foreach (var entry in zip.Entries)
            {
                var name = entry.FullName;
                if (name.Contains('\\') || name.Contains(':') || name.Any(char.IsControl) ||
                    name.Split('/').Any(part => part is "" or "." or ".." || part != part.Trim()) ||
                    !names.Add(name) || entry.Length > 512 * 1024 || (remaining -= entry.Length) < 0)
                    throw new TransferException("Invalid, duplicate or oversized handover entry.");

                using var source = entry.Open();
                var bytes = new byte[entry.Length];
                source.ReadExactly(bytes);
                if (source.ReadByte() != -1)
                    throw new TransferException("Unexpected handover entry length.");
                files.Add(name, bytes);
            }

            if (!files.TryGetValue(Manifest, out var manifest) || !files.ContainsKey(Handover))
                throw new TransferException("Missing handover or approved manifest.");
            if (expectedManifestSha256 != null && !Matches(manifest, expectedManifestSha256))
                throw new TransferException("Approved manifest differs from the separate custody receipt.");

            CheckIndex(files, Handover, "", ["Path", "SHA256"]);
            CheckIndex(files, Manifest, "Approved/", ["path", "sha256"]);
            var required = TransferMapping.Tables.Select(m => $"Approved/tables/{m.Target}.csv")
                .Concat([Manifest, "Approved/README.txt", "Approved/snapshot.json", "Approved/mapping.csv",
                    "Approved/routes.approved.txt", "Approved/comparison/route_stops.csv",
                    "Approved/comparison/reviewed_route_stops.csv"]);
            if (!required.ToHashSet(StringComparer.Ordinal).SetEquals(
                    files.Keys.Where(k => k.StartsWith("Approved/", StringComparison.Ordinal))))
                throw new TransferException("The approved file inventory has changed.");
            return files;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException or CryptographicException)
        {
            throw new TransferException("Cannot read the handover. Use the intact, unencrypted #99 ZIP.");
        }
    }

    internal static bool Matches(byte[] bytes, string? expected) =>
        string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), expected, StringComparison.OrdinalIgnoreCase);

    private static void CheckIndex(Dictionary<string, byte[]> files, string index, string prefix, string[] header)
    {
        var pending = files.Keys.Where(k => k != index && k.StartsWith(prefix, StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        using var rows = PackageCsv.Parse(files[index]).GetEnumerator();
        if (!rows.MoveNext() || !rows.Current.SequenceEqual(header))
            throw new TransferException("Unexpected checksum header.");
        while (rows.MoveNext())
        {
            var row = rows.Current;
            var key = prefix + row.FirstOrDefault()?.Replace('\\', '/');
            if (row.Length != 2 || !pending.Remove(key) || !Matches(files[key], row[1]))
                throw new TransferException("Missing, repeated or changed file in the handover.");
        }
        if (pending.Count != 0)
            throw new TransferException("Checksum manifest is incomplete.");
    }
}
