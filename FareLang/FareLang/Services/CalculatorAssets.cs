using Microsoft.AspNetCore.StaticAssets;

namespace FareLang.Services;

// Vercel serves unversioned files from its own deployment, even with a ?v= query.
// Use the ASP.NET build's fingerprinted paths so the calculator and its worker
// are served by the same deployment as the Razor view.
public sealed class CalculatorAssets
{
    public string Module { get; }
    public string Registration { get; }
    public string Worker { get; }

    public CalculatorAssets(EndpointDataSource endpoints)
    {
        var scripts = endpoints.Endpoints
            .Select(endpoint => endpoint.Metadata.GetMetadata<StaticAssetDescriptor>())
            .OfType<StaticAssetDescriptor>()
            .Where(asset => asset.Route != asset.AssetPath &&
                asset.AssetPath is "js/calculator-map.js" or "js/offline.js" or "sw.js")
            .ToDictionary(asset => asset.AssetPath, asset => "~/" + asset.Route);

        Module = scripts["js/calculator-map.js"];
        Registration = scripts["js/offline.js"];
        Worker = scripts["sw.js"];
    }
}
