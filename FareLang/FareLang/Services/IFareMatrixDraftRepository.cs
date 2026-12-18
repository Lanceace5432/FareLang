using FareLang.Data;

namespace FareLang.Services;

/// <summary>
/// Administrator draft and publication operations. Writes report stale revisions through
/// <see cref="FareDraftConflictException"/>.
/// </summary>
public interface IFareMatrixDraftRepository : IFareMatrixReader
{
    Task<DateOnly?> GetLatestPublishedDateAsync();
    Task<FareMatrixVersionEntity?> GetDraftAsync();
    Task SaveDraftAsync(FareMatrixVersionEntity draft);
    Task DiscardDraftAsync(FareMatrixVersionEntity draft);
    Task PublishAsync(FareMatrixVersionEntity draft, string publisher, DateTime now);
    Task<FareMatrixVersion?> GetPublishedVersionAsync(int versionNumber);
    Task<IReadOnlyList<PublishedMatrix>> HistoryAsync();
}

public sealed record PublishedMatrix(FareMatrixVersion Version, string? Publisher, DateTime? PublishedAtUtc)
{
    public string State(DateOnly today, int? currentVersion) =>
        Version.EffectiveDate > today ? "Scheduled" :
        Version.VersionNumber == currentVersion ? "Effective" : "Superseded";
}
