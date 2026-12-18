namespace FareLang.Services
{
    public interface IFareMatrixReader
    {
        /// <summary>
        /// Returns the latest published matrix effective on or before the given date.
        /// The highest version number wins if published matrices share an effective date.
        /// Returns null when no published matrix qualifies, including draft-only and future-only data.
        /// </summary>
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
