using FareLang.Data;
using FareLang.Models;
using System.ComponentModel.DataAnnotations;

namespace FareLang.Services;

public interface IFareMatrixManagementService
{
    DateOnly Today { get; }
    Task<FareMatrixDraftModel> GetManagementAsync();
    Task<FareMatrixHistoryModel> GetHistoryPageAsync();
    Task<FareMatrixDraftModel> GetEditorAsync();
    Task LoadContextAsync(FareMatrixDraftModel model);
    Task PreviewAsync(FareMatrixDraftModel model);
    Task<Guid> SaveAsync(FareMatrixDraftModel model, string creator);
    Task DiscardAsync(Guid revision);
    Task PublishAsync(Guid revision, bool confirmed, string publisher);
    Task RestoreAsync(int versionNumber, DateOnly effectiveDate, string note, string creator);
}

public sealed class FareMatrixService(IFareMatrixDraftRepository repository, TimeProvider? clock = null)
    : IFareMatrixManagementService
{
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
    public DateOnly Today => DateOnly.FromDateTime(Now.AddHours(8));

    public async Task<FareMatrixDraftModel> GetManagementAsync()
    {
        var model = await GetEditorAsync();
        if (!model.Revision.HasValue)
            model.Source = model.Current?.Source;
        model.EffectiveDate = Today;
        return model;
    }

    public async Task<FareMatrixHistoryModel> GetHistoryPageAsync() =>
        new(await GetEditorAsync(), Today, await HistoryAsync());

    public async Task<FareMatrixDraftModel> GetEditorAsync()
    {
        var model = new FareMatrixDraftModel();
        var draft = await LoadDraftContextAsync(model);
        var rates = draft?.Rules.ToDictionary(r => r.JeepneyType, r => new FareRule(r.BaseFare, r.RatePerKm))
            ?? model.Current?.Rules;
        var traditional = rates?.GetValueOrDefault(JeepneyType.Traditional);
        var modern = rates?.GetValueOrDefault(JeepneyType.Modern);
        model.TraditionalBaseFare = traditional?.BaseFare;
        model.TraditionalRatePerKm = traditional?.RatePerKm;
        model.ModernBaseFare = modern?.BaseFare;
        model.ModernRatePerKm = modern?.RatePerKm;
        model.Revision = draft?.Revision;
        model.EffectiveDate = draft?.EffectiveDate;
        model.Source = draft?.Source;
        model.ChangeNote = draft?.ChangeNote;
        return model;
    }

    public Task LoadContextAsync(FareMatrixDraftModel model) => LoadDraftContextAsync(model);

    private async Task<FareMatrixVersionEntity?> LoadDraftContextAsync(FareMatrixDraftModel model)
    {
        model.Current = await repository.GetVersionInEffectAsync(Today);
        var draft = await repository.GetDraftAsync();
        model.LatestPublishedDate = await repository.GetLatestPublishedDateAsync();
        model.CreatedBy = draft?.CreatedBy;
        model.CreatedAtUtc = draft?.CreatedAtUtc;
        model.UpdatedAtUtc = draft?.UpdatedAtUtc;
        return draft;
    }

    public async Task PreviewAsync(FareMatrixDraftModel model)
    {
        var draft = await LoadDraftContextAsync(model);
        var rules = Validate(model, draft);
        var rows = new List<FarePreviewRow>();
        const decimal discount = FareCalculationService.PassengerDiscountRate;
        foreach (var (type, proposed) in rules)
        {
            var live = model.Current?.Rules.GetValueOrDefault(type);
            foreach (var distance in new[] { FareCalculationService.BaseDistanceKm, 7m, 10m })
            {
                rows.Add(new FarePreviewRow(type, distance,
                    live == null ? null : FareCalculationService.CalculateFare(live, distance),
                    live == null ? null : FareCalculationService.CalculateFare(live, distance, discount),
                    FareCalculationService.CalculateFare(proposed, distance),
                    FareCalculationService.CalculateFare(proposed, distance, discount)));
            }
        }
        model.Preview = rows;
    }

    public async Task<Guid> SaveAsync(FareMatrixDraftModel model, string creator)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(creator);
        var draft = await LoadDraftContextAsync(model);
        var rules = Validate(model, draft);
        var now = Now;
        draft ??= new FareMatrixVersionEntity
        {
            Status = FareMatrixStatus.Draft,
            CreatedBy = creator,
            CreatedAtUtc = now
        };
        draft.EffectiveDate = model.EffectiveDate!.Value;
        draft.Source = model.Source!.Trim();
        draft.ChangeNote = model.ChangeNote!.Trim();
        draft.UpdatedAtUtc = now;
        foreach (var (type, rule) in rules)
        {
            var entity = draft.Rules.SingleOrDefault(r => r.JeepneyType == type);
            if (entity == null)
            {
                entity = new FareRuleEntity { JeepneyType = type };
                draft.Rules.Add(entity);
            }
            entity.BaseFare = rule.BaseFare;
            entity.RatePerKm = rule.RatePerKm;
        }
        await repository.SaveDraftAsync(draft);
        return draft.Revision!.Value;
    }

    public async Task DiscardAsync(Guid revision)
    {
        var draft = await repository.GetDraftAsync();
        if (draft == null || revision == Guid.Empty || draft.Revision != revision)
            throw new FareDraftConflictException();
        await repository.DiscardDraftAsync(draft);
    }

    public Task<IReadOnlyList<PublishedMatrix>> HistoryAsync() => repository.HistoryAsync();

    public async Task PublishAsync(Guid revision, bool confirmed, string publisher)
    {
        if (!confirmed) throw new ValidationException("Confirm publication of the saved rates.");
        var draft = await repository.GetDraftAsync();
        if (draft == null || revision == Guid.Empty || draft.Revision != revision)
            throw new FareDraftConflictException();
        // Nothing from the confirmation form may replace the stored rules.
        var saved = await GetEditorAsync();
        if (saved.Revision != revision) throw new FareDraftConflictException();
        if (draft.Rules.Count != 2) throw new ValidationException("Check both vehicle types.");
        Validate(saved, draft);
        await repository.PublishAsync(draft, publisher, Now);
    }

    public async Task RestoreAsync(int versionNumber, DateOnly effectiveDate, string note, string creator)
    {
        var version = await repository.GetPublishedVersionAsync(versionNumber)
            ?? throw new ValidationException("Select a published version.");
        if (!version.Rules.TryGetValue(JeepneyType.Traditional, out var traditional) ||
            !version.Rules.TryGetValue(JeepneyType.Modern, out var modern))
            throw new ValidationException("The selected version is missing a vehicle type.");
        if (string.IsNullOrWhiteSpace(note)) throw new ValidationException("Provide a reason for restoring these rates.");
        // Deliberately omit the revision. An existing draft must never be overwritten.
        await SaveAsync(new FareMatrixDraftModel
        {
            EffectiveDate = effectiveDate, Source = version.Source,
            ChangeNote = $"Restored from v{versionNumber}. {note.Trim()}",
            TraditionalBaseFare = traditional.BaseFare, TraditionalRatePerKm = traditional.RatePerKm,
            ModernBaseFare = modern.BaseFare, ModernRatePerKm = modern.RatePerKm
        }, creator);
    }

    private Dictionary<JeepneyType, FareRule> Validate(
        FareMatrixDraftModel model, FareMatrixVersionEntity? draft)
    {
        // A missing revision permits creation only when there is no existing draft.
        if (model.Revision != draft?.Revision ||
            (draft != null && draft.Revision.GetValueOrDefault() == Guid.Empty))
            throw new FareDraftConflictException();
        Validator.ValidateObject(model, new ValidationContext(model), validateAllProperties: true);
        // Same-day corrections win by version number. Scheduled publications keep their dates.
        if (model.EffectiveDate != Today && model.EffectiveDate <= model.LatestPublishedDate)
            throw new ValidationException($"Choose today or a date after {model.LatestPublishedDate:MMMM d, yyyy}.");

        var rules = new Dictionary<JeepneyType, FareRule>
        {
            [JeepneyType.Traditional] = new(model.TraditionalBaseFare!.Value, model.TraditionalRatePerKm!.Value),
            [JeepneyType.Modern] = new(model.ModernBaseFare!.Value, model.ModernRatePerKm!.Value)
        };
        // The map requires positive prices throughout both fare tables.
        foreach (var rule in rules.Values)
        {
            try
            {
                var minimum = FareCalculationService.CalculateFare(rule, FareCalculationService.BaseDistanceKm,
                    FareCalculationService.PassengerDiscountRate);
                if (minimum <= 0)
                    throw new ValidationException("Increase the base fare so the discounted fare rounds above zero.");
                FareCalculationService.CalculateFare(rule, 50m);
            }
            catch (InvalidFareRuleException ex)
            {
                throw new ValidationException(ex.Message, ex);
            }
        }
        return rules;
    }
}
