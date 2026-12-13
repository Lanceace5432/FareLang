
using FareLang.Services;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Data
{
    public static class FareMatrixSeeder
    {
        public static async Task SeedAsync(
            FareLangDbContext db)
        {
            if (await db.FareMatrixVersions.AnyAsync())
                return;

            db.FareMatrixVersions.Add(CreateInitialVersion());
            await db.SaveChangesAsync();
        }

        public static void Seed(FareLangDbContext db)
        {
            if (db.FareMatrixVersions.Any())
                return;

            db.FareMatrixVersions.Add(CreateInitialVersion());
            db.SaveChanges();
        }

        private static FareMatrixVersionEntity CreateInitialVersion()
        {
            return new FareMatrixVersionEntity
            {
                VersionNumber = 1,
                EffectiveDate = new DateOnly(2026, 9, 28),
                Status = FareMatrixStatus.Published,
                Source = "LTFRB PUJ Fare Guides",
                ChangeNote = "Initial fare matrix",

                Rules = new List<FareRuleEntity>
                {
                    new()
                    {
                        JeepneyType = JeepneyType.Traditional,
                        BaseFare = 14.00m,
                        RatePerKm = 2.00m
                    },

                    new()
                    {
                        JeepneyType = JeepneyType.Modern,
                        BaseFare = 17.00m,
                        RatePerKm = 2.40m
                    }
                }
            };
        }
    }
}
