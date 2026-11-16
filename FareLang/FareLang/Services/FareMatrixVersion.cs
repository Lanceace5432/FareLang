namespace FareLang.Services
{
    public record FareMatrixVersion(
        int VersionNumber,
        DateOnly EffectiveDate,
        FareMatrixStatus Status,
        string Source,
        string ChangeNote,
        IReadOnlyDictionary<JeepneyType, FareRule> Rules
    );
}
