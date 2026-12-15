using FareLang.Data;

namespace FareLang.Services;

public interface IFareMatrixDraftRepository
{
    Task<FareMatrixVersion?> GetVersionInEffectAsync(DateOnly date);
    Task<DateOnly?> GetLatestPublishedDateAsync();
    Task<FareMatrixVersionEntity?> GetDraftAsync();
    Task SaveDraftAsync(FareMatrixVersionEntity draft);
    Task DiscardDraftAsync(FareMatrixVersionEntity draft);
    Task PublishAsync(FareMatrixVersionEntity draft, string publisher, DateTime now);
    Task<IReadOnlyList<PublishedMatrix>> HistoryAsync();
}

public sealed record PublishedMatrix(FareMatrixVersion Version, string? Publisher, DateTime? PublishedAtUtc)
{
    public string State(DateOnly today, int? currentVersion) =>
        Version.EffectiveDate > today ? "Scheduled" :
        Version.VersionNumber == currentVersion ? "Effective" : "Superseded";
}
