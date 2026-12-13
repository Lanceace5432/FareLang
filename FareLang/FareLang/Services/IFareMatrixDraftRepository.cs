using FareLang.Data;

namespace FareLang.Services;

public interface IFareMatrixDraftRepository
{
    Task<FareMatrixVersion?> GetVersionInEffectAsync(DateOnly date);
    Task<DateOnly?> GetLatestPublishedDateAsync();
    Task<FareMatrixVersionEntity?> GetDraftAsync();
    Task SaveDraftAsync(FareMatrixVersionEntity draft);
    Task DiscardDraftAsync(FareMatrixVersionEntity draft);
}
