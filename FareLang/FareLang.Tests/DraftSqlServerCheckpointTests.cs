using System.ComponentModel.DataAnnotations;
using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Explicit("Creates a new synthetic database on FareLang101_Test LocalDB and retains it for SSMS.")]
[Category("SqlServer")]
public sealed class DraftSqlServerCheckpointTests
{
    [Test]
    public async Task ReopenEditorAndCaptureStoredRulesAfterEachChange()
    {
        // Arrange a new, uniquely named database. Never attach to a previous run.
        var name = $"FareLang101_Test_{Guid.NewGuid():N}";
        var settings = new SqlConnectionStringBuilder
        {
            DataSource = @"(localdb)\FareLang101_Test", InitialCatalog = "master",
            IntegratedSecurity = true, TrustServerCertificate = true, Pooling = false
        };
        await using (var master = new SqlConnection(settings.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = new SqlCommand($"CREATE DATABASE [{name}]", master);
            await create.ExecuteNonQueryAsync();
        }
        TestContext.Progress.WriteLine($"SSMS database: {name}");
        settings.InitialCatalog = name;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(settings.ConnectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "farelang"))
            .Options;
        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.MigrateAsync();
            await setup.Database.ExecuteSqlRawAsync("""
                CREATE TABLE dbo.DraftCheck101 (
                    Step int, Operation nvarchar(30), VersionId int, Status int, Revision uniqueidentifier NULL,
                    RuleId int, Vehicle int, BaseFare decimal(18,2), RatePerKm decimal(18,2)
                )
                """);
            // A legacy publication has no audit row.
            setup.FareMatrixVersions.Add(new FareMatrixVersionEntity
            {
                VersionNumber = 1, Status = FareMatrixStatus.Published, EffectiveDate = new(2020, 1, 1),
                Source = "Synthetic", ChangeNote = "Legacy",
                Rules =
                [
                    new() { JeepneyType = JeepneyType.Traditional, BaseFare = 14m, RatePerKm = 2m },
                    new() { JeepneyType = JeepneyType.Modern, BaseFare = 17m, RatePerKm = 2.40m }
                ]
            });
            await setup.SaveChangesAsync();
        }

        async Task Write(Func<FareMatrixService, Task> action)
        {
            await using var db = new ApplicationDbContext(options);
            await action(new FareMatrixService(new FareMatrixRepository(db)));
        }

        async Task<FareMatrixDraftModel> Reopen(int step, string operation)
        {
            await using var db = new ApplicationDbContext(options);
            var editor = await new FareMatrixService(new FareMatrixRepository(db)).GetEditorAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.DraftCheck101
                SELECT {step}, {operation}, v.Id, v.Status, v.Revision, r.Id, r.JeepneyType, r.BaseFare, r.RatePerKm
                FROM farelang.FareMatrixVersions v JOIN farelang.FareRules r ON r.FareMatrixVersionEntityId = v.Id
                """);
            Assert.That(await db.FareMatrixVersions.CountAsync(), Is.EqualTo(step < 6 ? 2 : 1));
            Assert.That(await db.FareRules.CountAsync(), Is.EqualTo(step < 6 ? 4 : 2));
            Assert.That(editor.Current!.Rules[JeepneyType.Traditional], Is.EqualTo(new FareRule(14m, 2m)));
            Assert.That(editor.Current.Rules[JeepneyType.Modern], Is.EqualTo(new FareRule(17m, 2.40m)));
            return editor;
        }

        await Write(s => s.SaveAsync(new FareMatrixDraftModel
        {
            Source = "Synthetic", ChangeNote = "Initial", EffectiveDate = new(2030, 1, 1),
            TraditionalBaseFare = 15m, TraditionalRatePerKm = 2.10m, ModernBaseFare = 18m, ModernRatePerKm = 2.50m
        }, "creator"));
        var edit = await Reopen(1, "Create");
        var original = edit.Revision!.Value;
        edit.TraditionalBaseFare = 16.25m;
        edit.TraditionalRatePerKm = 2.15m;
        edit.ModernBaseFare = 21.50m;
        edit.ModernRatePerKm = 2.65m;

        // Act and assert each transition through a fresh editor and SQL checkpoint.
        await Write(s => s.SaveAsync(edit, "editor"));
        var saved = await Reopen(2, "Update");
        var current = saved.Revision!.Value;
        Assert.That(current, Is.Not.EqualTo(original).And.Not.EqualTo(Guid.Empty));
        Assert.That(saved.CreatedBy, Is.EqualTo("creator"));

        edit.ModernBaseFare = 99m;
        Assert.ThrowsAsync<FareDraftConflictException>(() => Write(s => s.SaveAsync(edit, "stale")));
        var invalid = await Reopen(3, "Stale update");
        invalid.TraditionalBaseFare = 20m;
        invalid.ModernRatePerKm = 2.655m;
        Assert.ThrowsAsync<ValidationException>(() => Write(s => s.SaveAsync(invalid, "editor")));
        var unchanged = await Reopen(4, "Invalid amount");
        Assert.ThrowsAsync<FareDraftConflictException>(() => Write(s => s.DiscardAsync(original)));
        var retained = await Reopen(5, "Stale discard");
        foreach (var editor in new[] { saved, invalid, unchanged, retained })
            Assert.That(editor.Revision, Is.EqualTo(current));
        foreach (var editor in new[] { saved, unchanged, retained })
            Assert.That((editor.TraditionalBaseFare, editor.TraditionalRatePerKm, editor.ModernBaseFare, editor.ModernRatePerKm),
                Is.EqualTo(((decimal?)16.25m, (decimal?)2.15m, (decimal?)21.50m, (decimal?)2.65m)));

        await Write(s => s.DiscardAsync(current));
        Assert.That((await Reopen(6, "Discard")).Revision, Is.Null);
        Assert.ThrowsAsync<FareDraftConflictException>(() => Write(s => s.DiscardAsync(current)));
        Assert.That((await Reopen(7, "Repeated discard")).Revision, Is.Null);
    }
}
