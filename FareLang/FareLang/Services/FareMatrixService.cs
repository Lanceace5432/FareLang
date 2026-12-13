using FareLang.Data;
using FareLang.Models;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace FareLang.Services;

public sealed class FareMatrixService(IFareMatrixDraftRepository repository)
{
    public async Task<FareMatrixDraftModel> GetEditorAsync()
    {
        var model = new FareMatrixDraftModel();
        var draft = await LoadContextAsync(model);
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

    public async Task<FareMatrixVersionEntity?> LoadContextAsync(FareMatrixDraftModel model)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        model.Current = await repository.GetVersionInEffectAsync(today);
        var draft = await repository.GetDraftAsync();
        model.LatestPublishedDate = await repository.GetLatestPublishedDateAsync();
        model.CreatedBy = draft?.CreatedBy;
        model.CreatedAtUtc = draft?.CreatedAtUtc;
        model.UpdatedAtUtc = draft?.UpdatedAtUtc;
        return draft;
    }

    public async Task PreviewAsync(FareMatrixDraftModel model)
    {
        var draft = await LoadContextAsync(model);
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

    public async Task SaveAsync(FareMatrixDraftModel model, string creator)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(creator);
        var draft = await LoadContextAsync(model);
        var rules = Validate(model, draft);
        var now = DateTime.UtcNow;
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
    }

    public async Task DiscardAsync(Guid revision)
    {
        var draft = await repository.GetDraftAsync();
        if (draft == null || draft.Revision != revision)
            throw new DbUpdateConcurrencyException();
        await repository.DiscardDraftAsync(draft);
    }

    private static Dictionary<JeepneyType, FareRule> Validate(
        FareMatrixDraftModel model, FareMatrixVersionEntity? draft)
    {
        if (model.Revision != draft?.Revision)
            throw new DbUpdateConcurrencyException();
        Validator.ValidateObject(model, new ValidationContext(model), validateAllProperties: true);
        if (model.EffectiveDate <= model.LatestPublishedDate)
            throw new ValidationException($"Choose an effective date after {model.LatestPublishedDate:MMMM d, yyyy}.");

        var rules = new Dictionary<JeepneyType, FareRule>
        {
            [JeepneyType.Traditional] = new(model.TraditionalBaseFare!.Value, model.TraditionalRatePerKm!.Value),
            [JeepneyType.Modern] = new(model.ModernBaseFare!.Value, model.ModernRatePerKm!.Value)
        };
        // Reject rates that would overflow the calculator on the longest supported trip.
        foreach (var rule in rules.Values)
        {
            try
            {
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
