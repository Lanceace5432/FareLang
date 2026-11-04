using System;
using System.Collections.Generic;
using System.Linq;

namespace FareLang.Services
{
    public class InMemoryFareMatrixRepository
        : IFareMatrixRepository
    {
        private readonly List<FareMatrixVersion> _versions;

        public InMemoryFareMatrixRepository(
            IEnumerable<FareMatrixVersion>? versions = null)
        {
            _versions = versions?.ToList()
                ?? new List<FareMatrixVersion>
                {
                    new FareMatrixVersion(
                        1,
                        new DateOnly(2026, 9, 28),
                        FareMatrixStatus.Published,
                        "LTFRB PUJ Fare Guides",
                        "Initial fare matrix",
                        new Dictionary<JeepneyType, FareRule>
                        {
                            [JeepneyType.Traditional] =
                               new FareRule(14.00m, 2.00m),

                            [JeepneyType.Modern] =
                               new FareRule(17.00m, 2.40m)
                        }
                    )
                };
        }

        public FareMatrixVersion? GetVersionInEffect(
            DateOnly date)
        {
            return _versions
                .Where(v =>
                    v.Status == FareMatrixStatus.Published &&
                    v.EffectiveDate <= date)
                .OrderByDescending(v => v.EffectiveDate)
                .ThenByDescending(v => v.VersionNumber)
                .FirstOrDefault();
        }

        public FareRule? GetRule(JeepneyType type)
        {
            DateOnly today = DateOnly.FromDateTime(
                DateTime.UtcNow.AddHours(8));

            FareMatrixVersion? version =
                GetVersionInEffect(today);

            if (version == null)
                return null;

            return version.Rules.TryGetValue(type, out var rule)
                ? rule
                : null;
        }
    }
}
