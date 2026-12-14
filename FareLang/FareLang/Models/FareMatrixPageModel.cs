using FareLang.Services;
using System.Data.Common;

namespace FareLang.Models;

public sealed record FareMatrixPageModel(bool IsModern, bool IsAdminPreview, FareMatrixVersion? Version,
    IReadOnlyList<(decimal Regular, decimal Discounted)> Fares)
{
    public static FareMatrixPageModel Load(IFareMatrixRepository repository, bool modern, bool admin = false)
    {
        var type = modern ? JeepneyType.Modern : JeepneyType.Traditional;
        try
        {
            var version = repository.GetVersionInEffect(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8)));
            if (version?.Rules.GetValueOrDefault(type) is { } rule)
            {
                var fares = Enumerable.Range(1, 50).Select(km => (
                    FareCalculationService.CalculateFare(rule, km),
                    FareCalculationService.CalculateFare(rule, km, FareCalculationService.PassengerDiscountRate)
                )).ToList();
                return new(modern, admin, version, fares);
            }
        }
        catch (Exception ex) when (ex is DbException or TimeoutException or InvalidFareRuleException)
        {
            // Leave the guide unavailable until the published rates can be read.
        }
        return new(modern, admin, null, []);
    }
}
