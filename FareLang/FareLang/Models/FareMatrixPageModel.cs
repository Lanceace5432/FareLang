using FareLang.Services;

namespace FareLang.Models;

public sealed record FareMatrixPageModel(bool IsModern, bool IsAdminPreview, FareMatrixVersion? Version,
    IReadOnlyList<(decimal Regular, decimal Discounted)> Fares)
{
    // Digests of FareGuideAuditTests.Guide in km order, each row formatted
    // as regular,discounted with two decimals. They attest only the guide
    // columns for this publication, never a route, vehicle or fractional fare.
    public bool MatchesAuditedGuide
    {
        get
        {
            if (IsAdminPreview || Version is not { VersionNumber: 1, Status: FareMatrixStatus.Published }
                || Version.EffectiveDate != new DateOnly(2026, 9, 28) || Fares.Count != 50
                || Fares.Any(f => decimal.Round(f.Regular, 2) != f.Regular ||
                                  decimal.Round(f.Discounted, 2) != f.Discounted))
                return false;
            var expected = IsModern
                ? "B7EFC95D92EBF00DE31636FE6D2701E52E09495434F00348939506EAF73320E9"
                : "287D09CC61B2A68A82E5F4030EA0B1C79B42131BA74E28BFC7CB09082963CF8C";
            var text = string.Join("|", Fares.Select(f => FormattableString.Invariant($"{f.Regular:F2},{f.Discounted:F2}")));
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.ASCII.GetBytes(text))) == expected;
        }
    }

    public Uri? SourceLink =>
        Uri.TryCreate(Version?.Source, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 ? uri : null;
}
