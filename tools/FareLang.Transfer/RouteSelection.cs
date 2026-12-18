using System.Security.Cryptography;
using System.Text;

namespace FareLang.Transfer;

internal sealed class RouteSelection
{
    private const int ApprovedRouteCount = 65;
    // SHA-256 of the exact UTF-8 file recorded in docs/REV-02.11.md.
    private const string ApprovedManifest = "443139341cc6b085c00ceac73a687471ee94d635a2f723cfa1a7cf9f74c199a3";
    private readonly HashSet<string> ids = new(StringComparer.Ordinal);
    public bool MatchesApprovedManifest { get; private set; }

    private RouteSelection() { }

    // Hash and parse the same bytes. The fixture uses a separate synthetic manifest.
    public static RouteSelection FromFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new TransferException("Set FARELANG_ROUTE_IDS_FILE to the approved route ID file.");

        return FromBytes(File.ReadAllBytes(path));
    }

    internal static RouteSelection FromBytes(byte[] bytes)
    {
        RouteSelection selection;
        try
        {
            using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(true, true),
                detectEncodingFromByteOrderMarks: false);
            var lines = new List<string>();
            while (reader.ReadLine() is { } line)
                lines.Add(line);
            selection = Parse(lines);
            selection.MatchesApprovedManifest = Convert.ToHexStringLower(SHA256.HashData(bytes)) == ApprovedManifest;
        }
        catch (DecoderFallbackException)
        {
            throw new TransferException("The route manifest contains malformed text.");
        }
        if (selection.ids.Count != ApprovedRouteCount)
            throw new TransferException("The approved FareLang manifest must contain exactly 65 route IDs.");
        return selection;
    }

    // Offline fixtures can supply a small set of synthetic IDs without a database.
    internal static RouteSelection Parse(IEnumerable<string> lines)
    {
        var selection = new RouteSelection();
        foreach (var id in lines)
        {
            if (!SourceValues.ValidId(id) || !selection.ids.Add(id))
                throw new TransferException("Supply one distinct, nonblank, unpadded route ID per line.");
        }
        if (selection.ids.Count == 0)
            throw new TransferException("Route selection cannot be empty.");
        return selection;
    }

    public string[] ToArray() => ids.ToArray();

    public void RequireExactMatch(IEnumerable<string> actual)
    {
        var matches = actual.ToArray();
        if (matches.Length != ids.Count || !ids.SetEquals(matches))
            throw new TransferException("The selected source routes do not match the supplied route IDs.");
    }
}
