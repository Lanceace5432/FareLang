using System.Text;

namespace FareLang.Transfer;

internal sealed class RouteSelection
{
    private const int ApprovedRouteCount = 65;
    private readonly HashSet<string> ids = new(StringComparer.Ordinal);

    private RouteSelection() { }

    // The operator supplies the owner's manifest outside the repository. The count
    // guards against partial input, but cannot establish the provenance of a file.
    public static RouteSelection FromFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new TransferException("Set FARELANG_ROUTE_IDS_FILE to the approved route ID file.");

        RouteSelection selection;
        try
        {
            selection = Parse(File.ReadLines(path, new UTF8Encoding(false, true)));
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
