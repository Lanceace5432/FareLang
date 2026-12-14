namespace FareLang.Services
{
    public interface IFareMatrixRepository
    {
        FareRule? GetRule(JeepneyType type);

        FareMatrixVersion? GetVersionInEffect(
            DateOnly date);

        Task<FareMatrixVersion?> GetVersionInEffectAsync(DateOnly date) =>
            Task.FromResult(GetVersionInEffect(date));
    }
}
