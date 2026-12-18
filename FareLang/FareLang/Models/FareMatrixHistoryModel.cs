using FareLang.Services;

namespace FareLang.Models;

public sealed record FareMatrixHistoryModel(FareMatrixDraftModel Editor, DateOnly Today,
    IReadOnlyList<PublishedMatrix> Publications);
