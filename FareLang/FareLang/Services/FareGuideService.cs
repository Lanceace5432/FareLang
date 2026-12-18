using FareLang.Models;
using System.Data.Common;

namespace FareLang.Services;

public interface IFareGuideService
{
    Task<FareMatrixPageModel> LoadAsync(bool modern);
}

public interface IAdminFareGuideService
{
    Task<FareMatrixPageModel> LoadAdminAsync(bool modern);
    Task<FareMatrixEditModel?> GetEditAsync(bool isModern);
}

public sealed class FareGuideService(IFareMatrixReader repository) : IFareGuideService, IAdminFareGuideService
{
    public Task<FareMatrixPageModel> LoadAsync(bool modern) => LoadAsync(modern, admin: false);

    public Task<FareMatrixPageModel> LoadAdminAsync(bool modern) => LoadAsync(modern, admin: true);

    public async Task<FareMatrixEditModel?> GetEditAsync(bool isModern)
    {
        var published = (await LoadAdminAsync(isModern)).Version;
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

    private async Task<FareMatrixPageModel> LoadAsync(bool modern, bool admin)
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
