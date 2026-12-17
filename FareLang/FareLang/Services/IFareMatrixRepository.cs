namespace FareLang.Services
{
    public interface IFareMatrixReader
    {
        Task<FareMatrixVersion?> GetVersionInEffectAsync(DateOnly date);
    }

    public interface IFareMatrixRepository : IFareMatrixReader
    {
        FareRule? GetRule(JeepneyType type);

        FareMatrixVersion? GetVersionInEffect(
            DateOnly date);

        Task<FareMatrixVersion?> IFareMatrixReader.GetVersionInEffectAsync(DateOnly date) =>
            Task.FromResult(GetVersionInEffect(date));
    }
}
