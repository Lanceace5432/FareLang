
using FareLang.Data;
using Microsoft.Data.SqlClient;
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
            catch (DbUpdateException ex) when (
                ex is DbUpdateConcurrencyException ||
                IsDuplicateKey(ex, "IX_FareMatrixVersions_Status") ||
                IsDuplicateKey(ex, "IX_FareMatrixVersions_VersionNumber"))
            {
                throw new FareDraftConflictException(ex);
            }
        }

        public async Task DiscardDraftAsync(FareMatrixVersionEntity draft)
        {
            EnsureDraft(draft);
            _db.FareMatrixVersions.Remove(draft);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException ex)
            {
                throw new FareDraftConflictException(ex);
            }
        }

        public async Task PublishAsync(FareMatrixVersionEntity draft, string publisher, DateTime now)
        {
            EnsureDraft(draft);
            ArgumentException.ThrowIfNullOrWhiteSpace(publisher);
            if (draft.Id == 0 || !draft.Revision.HasValue)
                throw new InvalidOperationException("Save the draft before publishing.");

            // A tracking query can return pending edits under the last saved revision.
            // SaveChanges would include those edits in the confirmed publication.
            if (draft.Revision == Guid.Empty || _db.ChangeTracker.HasChanges())
                throw new FareDraftConflictException();

            // Promote the saved rules in place. EF checks both status and revision and
            // commits the promotion and the publication record in a single transaction.
            draft.Status = FareMatrixStatus.Published;
            draft.Revision = null;
            draft.UpdatedAtUtc = now;
            _db.FarePublications.Add(new FarePublication
            {
                VersionId = draft.Id, PublishedBy = publisher, PublishedAtUtc = now
            });
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (
                ex is DbUpdateConcurrencyException || IsDuplicateKey(ex, "PK_FarePublications"))
            {
                throw new FareDraftConflictException(ex);
            }
        }

        private static bool IsDuplicateKey(DbUpdateException error, string constraint) =>
            error.InnerException is SqlException { Number: 2601 or 2627 } sql &&
            sql.Message.Contains($"'{constraint}'", StringComparison.OrdinalIgnoreCase);

        public async Task<FareMatrixVersion?> GetPublishedVersionAsync(int versionNumber) =>
            ToVersion(await _db.FareMatrixVersions.AsNoTracking().Include(v => v.Rules)
                .SingleOrDefaultAsync(v => v.Status == FareMatrixStatus.Published &&
                    v.VersionNumber == versionNumber));

        public async Task<IReadOnlyList<PublishedMatrix>> HistoryAsync()
        {
            var history = await _db.FareMatrixVersions.AsNoTracking().Include(v => v.Rules)
                .Where(v => v.Status == FareMatrixStatus.Published)
                .OrderByDescending(v => v.EffectiveDate).ThenByDescending(v => v.VersionNumber)
                .Select(v => new { Version = v, Audit = _db.FarePublications.SingleOrDefault(p => p.VersionId == v.Id) })
                .ToListAsync();
            return history.Select(row => new PublishedMatrix(ToVersion(row.Version)!,
                row.Audit?.PublishedBy, row.Audit?.PublishedAtUtc)).ToList();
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
