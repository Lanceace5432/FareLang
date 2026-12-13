
using FareLang.Data;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Services
{
    public class FareMatrixRepository
        : IFareMatrixRepository, IFareMatrixDraftRepository
    {
        private readonly FareLangDbContext _db;

        public FareMatrixRepository(FareLangDbContext db)
        {
            _db = db;
        }

        public Task<FareMatrixVersionEntity?> GetDraftAsync() =>
            _db.FareMatrixVersions.Include(v => v.Rules)
                .SingleOrDefaultAsync(v => v.Status == FareMatrixStatus.Draft);

        public Task<DateOnly?> GetLatestPublishedDateAsync() =>
            _db.FareMatrixVersions.Where(v => v.Status == FareMatrixStatus.Published)
                .MaxAsync(v => (DateOnly?)v.EffectiveDate);

        public async Task SaveDraftAsync(FareMatrixVersionEntity draft)
        {
            EnsureDraft(draft);
            if (draft.Id == 0)
            {
                var latest = await _db.FareMatrixVersions.MaxAsync(v => (int?)v.VersionNumber);
                draft.VersionNumber = (latest ?? 0) + 1;
                _db.FareMatrixVersions.Add(draft);
            }

            // Also compare and rotate the revision when only a child rate changed.
            draft.Revision = Guid.NewGuid();
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException
                { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation, ConstraintName:
                    "IX_FareMatrixVersions_Status" or "IX_FareMatrixVersions_VersionNumber" })
            {
                throw new DbUpdateConcurrencyException("Another administrator saved a draft.", ex);
            }
        }

        public async Task DiscardDraftAsync(FareMatrixVersionEntity draft)
        {
            EnsureDraft(draft);
            _db.FareMatrixVersions.Remove(draft);
            await _db.SaveChangesAsync();
        }

        private void EnsureDraft(FareMatrixVersionEntity version)
        {
            var entry = _db.Entry(version);
            if (version.Status != FareMatrixStatus.Draft ||
                (version.Id != 0 && (entry.State == EntityState.Detached ||
                    entry.Property(v => v.Status).OriginalValue != FareMatrixStatus.Draft)))
                throw new InvalidOperationException("Only an open draft can be edited or discarded.");
        }

        public FareMatrixVersion? GetVersionInEffect(DateOnly date) =>
            ToVersion(EffectiveVersions(date).FirstOrDefault());

        public async Task<FareMatrixVersion?> GetVersionInEffectAsync(DateOnly date) =>
            ToVersion(await EffectiveVersions(date).FirstOrDefaultAsync());

        private IQueryable<FareMatrixVersionEntity> EffectiveVersions(DateOnly date) =>
            _db.FareMatrixVersions
                .AsNoTracking()
                .Include(v => v.Rules)
                .Where(v =>
                    v.Status == FareMatrixStatus.Published &&
                    v.EffectiveDate <= date)
                .OrderByDescending(v => v.EffectiveDate)
                .ThenByDescending(v => v.VersionNumber);

        private static FareMatrixVersion? ToVersion(FareMatrixVersionEntity? entity)
        {
            if (entity == null)
                return null;

            return new FareMatrixVersion(
                entity.VersionNumber,
                entity.EffectiveDate,
                entity.Status,
                entity.Source,
                entity.ChangeNote,
                entity.Rules.ToDictionary(
                    r => r.JeepneyType,
                    r => new FareRule(r.BaseFare, r.RatePerKm)
                )
            );
        }

        public FareRule? GetRule(JeepneyType type)
        {
            DateOnly today = DateOnly.FromDateTime(
                DateTime.UtcNow.AddHours(8));

            var version = GetVersionInEffect(today);

            if (version == null)
                return null;

            return version.Rules.TryGetValue(type, out var rule)
                ? rule
                : null;
        }
    }
}
