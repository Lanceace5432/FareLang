using FareLang.Models;
using System.Data.Common;

namespace FareLang.Services;

public interface IFareGuideService
{
    Task<FareMatrixPageModel> LoadAsync(bool modern, bool admin = false);
    Task<FareMatrixEditModel?> GetEditAsync(bool isModern);
}

public sealed class FareGuideService(IFareMatrixReader repository) : IFareGuideService
{
    public async Task<FareMatrixEditModel?> GetEditAsync(bool isModern)
    {
        var published = (await LoadAsync(isModern, admin: true)).Version;
        if (published is null) return null;
        var rule = published.Rules[isModern ? JeepneyType.Modern : JeepneyType.Traditional];
        return new FareMatrixEditModel
        {
            Category = isModern ? "EJeep" : "Traditional",
            EffectiveDate = published.EffectiveDate,
            MinimumFare = rule.BaseFare,
            BaseDistance = FareCalculationService.BaseDistanceKm,
            ExtraPerKilometer = rule.RatePerKm
        };
    }

    public async Task<FareMatrixPageModel> LoadAsync(bool modern, bool admin = false)
    {
        var type = modern ? JeepneyType.Modern : JeepneyType.Traditional;
        try
        {
            var version = await repository.GetVersionInEffectAsync(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8)));
            if (version?.Rules.GetValueOrDefault(type) is { } rule)
            {
                var fares = Enumerable.Range(1, 50).Select(km => (
                    FareCalculationService.CalculateFare(rule, km),
                    FareCalculationService.CalculateFare(rule, km, FareCalculationService.PassengerDiscountRate)
                )).ToList();
                return new(modern, admin, version, fares);
            }
        }
        catch (Exception ex) when (ex is DbException or TimeoutException or InvalidFareRuleException
            or InvalidOperationException { InnerException: DbException or TimeoutException })
        {
            // Leave the guide unavailable until the published rates can be read.
        }
        return new(modern, admin, null, []);
    }
}
