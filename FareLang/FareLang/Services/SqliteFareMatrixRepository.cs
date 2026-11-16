
using FareLang.Data;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Services
{
    public class SqliteFareMatrixRepository
        : IFareMatrixRepository
    {
        private readonly FareLangDbContext _db;

        public SqliteFareMatrixRepository(FareLangDbContext db)
        {
            _db = db;
        }

        public FareMatrixVersion? GetVersionInEffect(DateOnly date)
        {
            var entity = _db.FareMatrixVersions
                .AsNoTracking()
                .Include(v => v.Rules)
                .Where(v =>
                    v.Status == FareMatrixStatus.Published &&
                    v.EffectiveDate <= date)
                .OrderByDescending(v => v.EffectiveDate)
                .ThenByDescending(v => v.VersionNumber)
                .FirstOrDefault();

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
