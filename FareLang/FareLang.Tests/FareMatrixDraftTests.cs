using System.ComponentModel.DataAnnotations;
using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Tests;

public sealed class FareMatrixDraftTests : IAsyncLifetime
{
    private const string Creator = "admin@example.test";
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private FareLangDbContext _db = null!;
    private FareMatrixService _service = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(_connection).Options;
        _db = new FareLangDbContext(options);
        await _db.Database.EnsureCreatedAsync();
        await FareMatrixSeeder.SeedAsync(_db);
        var published = await _db.FareMatrixVersions.SingleAsync();
        published.EffectiveDate = new DateOnly(2020, 1, 1);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        _service = new FareMatrixService(new FareMatrixRepository(_db));
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static FareMatrixDraftModel Proposal() => new()
    {
        TraditionalBaseFare = 16m,
        TraditionalRatePerKm = 2.50m,
        ModernBaseFare = 20m,
        ModernRatePerKm = 3m,
        EffectiveDate = new DateOnly(2030, 1, 1),
        Source = "Test fare guide",
        ChangeNote = "Proposed rate increase"
    };

    [Fact]
    public async Task PreviewComparesBothTypesWithCurrentFaresWithoutSaving()
    {
        var editor = await _service.GetEditorAsync();
        Assert.Equal(14m, editor.TraditionalBaseFare);
        Assert.Equal(2.40m, editor.ModernRatePerKm);
        Assert.Null(editor.Revision);

        var proposal = Proposal();
        await _service.PreviewAsync(proposal);
        Assert.Equal(6, proposal.Preview.Count);
        var traditional = Assert.Single(proposal.Preview,
            row => row.Type == JeepneyType.Traditional && row.DistanceKm == 4m);
        Assert.Equal(14m, traditional.CurrentRegular);
        Assert.Equal(16m, traditional.ProposedRegular);
        var modern = Assert.Single(proposal.Preview,
            row => row.Type == JeepneyType.Modern && row.DistanceKm == 7m);
        Assert.Equal(24.25m, modern.CurrentRegular);
        Assert.Equal(19.25m, modern.CurrentDiscounted);
        Assert.Equal(29m, modern.ProposedRegular);
        Assert.Equal(23.25m, modern.ProposedDiscounted);
        Assert.False(await _db.FareMatrixVersions.AnyAsync(v => v.Status == FareMatrixStatus.Draft));
    }

    [Fact]
    public async Task NoEffectiveMatrixLeavesCurrentFaresBlankAndAllowsAProposal()
    {
        var published = await _db.FareMatrixVersions.SingleAsync();
        published.EffectiveDate = new DateOnly(2099, 1, 1);
        await _db.SaveChangesAsync();
        var editor = await _service.GetEditorAsync();
        Assert.Null(editor.Current);
        Assert.Null(editor.TraditionalBaseFare);
        Assert.Null(editor.ModernRatePerKm);

        var proposal = Proposal();
        proposal.EffectiveDate = published.EffectiveDate.AddDays(1);
        await _service.PreviewAsync(proposal);
        Assert.All(proposal.Preview, row =>
        {
            Assert.Null(row.CurrentRegular);
            Assert.Null(row.CurrentDiscounted);
            Assert.True(row.ProposedRegular > 0);
        });
        await _service.SaveAsync(proposal, Creator);
        Assert.Null(new FareMatrixRepository(_db).GetVersionInEffect(new DateOnly(2098, 12, 31)));
    }

    [Fact]
    public async Task EditingPreservesCreatorAndDiscardRemovesOnlyTheDraft()
    {
        await _service.SaveAsync(Proposal(), Creator);
        _db.ChangeTracker.Clear();
        var saved = await _service.GetEditorAsync();
        Assert.NotNull(saved.Revision);
        Assert.Equal(Creator, saved.CreatedBy);
        Assert.NotNull(saved.CreatedAtUtc);
        Assert.Equal("Test fare guide", saved.Source);
        Assert.Equal("Proposed rate increase", saved.ChangeNote);

        var initialRevision = saved.Revision;
        saved.ModernRatePerKm = 4m;
        await _service.SaveAsync(saved, "other@example.test");
        _db.ChangeTracker.Clear();
        var edited = await _service.GetEditorAsync();
        Assert.Equal(4m, edited.ModernRatePerKm);
        Assert.Equal(Creator, edited.CreatedBy);
        Assert.Equal(saved.CreatedAtUtc, edited.CreatedAtUtc);
        Assert.True(edited.UpdatedAtUtc >= edited.CreatedAtUtc);
        Assert.NotNull(edited.Revision);
        Assert.NotEqual(initialRevision, edited.Revision);

        var calculator = new FareCalculationService(new FareMatrixRepository(_db));
        var publicQuote = calculator.CalculateFareQuote(JeepneyType.Modern, 7, new DateOnly(2031, 1, 1));
        Assert.Equal(1, publicQuote.FareMatrixVersion);
        Assert.Equal(24.25m, publicQuote.RegularFare);

        await _service.DiscardAsync(edited.Revision.Value);
        Assert.Null((await _service.GetEditorAsync()).Revision);
        Assert.Equal(FareMatrixStatus.Published, (await _db.FareMatrixVersions.SingleAsync()).Status);
        Assert.Equal(2, await _db.FareRules.CountAsync());
    }

    [Fact]
    public async Task StaleTabsCannotCreateOverwriteOrDiscardAnotherDraft()
    {
        await _service.SaveAsync(Proposal(), Creator);
        await Assert.ThrowsAsync<FareDraftConflictException>(() => _service.SaveAsync(Proposal(), Creator));
        var stale = await _service.GetEditorAsync();
        var current = await _service.GetEditorAsync();
        current.TraditionalBaseFare = 22m;
        await _service.SaveAsync(current, Creator);

        Assert.NotNull(stale.Revision);
        await Assert.ThrowsAsync<FareDraftConflictException>(() => _service.PreviewAsync(stale));
        await Assert.ThrowsAsync<FareDraftConflictException>(() => _service.SaveAsync(stale, Creator));
        await Assert.ThrowsAsync<FareDraftConflictException>(() => _service.DiscardAsync(stale.Revision.Value));
        _db.ChangeTracker.Clear();
        Assert.Equal(22m, (await _service.GetEditorAsync()).TraditionalBaseFare);
    }

    [Fact]
    public async Task ConcurrentRateEditsRollBackTheLosingChanges()
    {
        await _service.SaveAsync(Proposal(), Creator);
        _db.ChangeTracker.Clear();
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(_connection).Options;
        await using var secondDb = new FareLangDbContext(options);
        var first = new FareMatrixRepository(_db);
        var second = new FareMatrixRepository(secondDb);
        var winner = await first.GetDraftAsync();
        var stale = await second.GetDraftAsync();
        Assert.NotNull(winner);
        Assert.NotNull(stale);
        Assert.Equal(winner.Revision, stale.Revision);

        winner.Rules.Single(r => r.JeepneyType == JeepneyType.Modern).BaseFare = 23m;
        stale.Rules.Single(r => r.JeepneyType == JeepneyType.Traditional).BaseFare = 18m;
        await first.SaveDraftAsync(winner);
        var conflict = await Assert.ThrowsAsync<FareDraftConflictException>(() => second.SaveDraftAsync(stale));
        Assert.IsType<DbUpdateConcurrencyException>(conflict.InnerException);

        _db.ChangeTracker.Clear();
        var saved = await _service.GetEditorAsync();
        Assert.Equal(winner.Revision, saved.Revision);
        Assert.Equal(23m, saved.ModernBaseFare);
        Assert.Equal(16m, saved.TraditionalBaseFare);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DraftOperationsRejectPublishedVersionsEvenIfRelabeled(bool relabel)
    {
        var repository = new FareMatrixRepository(_db);
        var published = await _db.FareMatrixVersions.Include(v => v.Rules).SingleAsync();
        if (relabel)
            published.Status = FareMatrixStatus.Draft;
        published.Rules.Single(r => r.JeepneyType == JeepneyType.Traditional).BaseFare = 99m;

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.SaveDraftAsync(published));
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.DiscardDraftAsync(published));

        _db.ChangeTracker.Clear();
        var original = await _db.FareMatrixVersions.Include(v => v.Rules).SingleAsync();
        Assert.Equal(FareMatrixStatus.Published, original.Status);
        Assert.Equal(14m, original.Rules.Single(r => r.JeepneyType == JeepneyType.Traditional).BaseFare);
    }

    [Fact]
    public async Task DatabaseEnforcesOneDraftEvenForDistinctVersionNumbers()
    {
        await _service.SaveAsync(Proposal(), Creator);
        _db.FareMatrixVersions.Add(new FareMatrixVersionEntity
        {
            VersionNumber = 99,
            Status = FareMatrixStatus.Draft,
            Revision = Guid.NewGuid(),
            EffectiveDate = new DateOnly(2031, 1, 1)
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveAndPreviewRejectInvalidRatesAndMissingMetadata()
    {
        foreach (decimal? amount in new decimal?[] { null, 0m, -1m, 1.234m, decimal.MaxValue })
        {
            await AssertRejectedAsync(model => model.TraditionalBaseFare = amount);
            await AssertRejectedAsync(model => model.TraditionalRatePerKm = amount);
            await AssertRejectedAsync(model => model.ModernBaseFare = amount);
            await AssertRejectedAsync(model => model.ModernRatePerKm = amount);
        }
        await AssertRejectedAsync(model => model.TraditionalBaseFare = 0.15m);
        await AssertRejectedAsync(model => model.ModernBaseFare = 0.15m);
        await AssertRejectedAsync(model => model.Source = null);
        await AssertRejectedAsync(model => model.Source = "  ");
        await AssertRejectedAsync(model => model.Source = new string('s', 501));
        await AssertRejectedAsync(model => model.ChangeNote = null);
        await AssertRejectedAsync(model => model.ChangeNote = "  ");
        await AssertRejectedAsync(model => model.ChangeNote = new string('n', 1001));
        await AssertRejectedAsync(model => model.EffectiveDate = null);
        Assert.False(await _db.FareMatrixVersions.AnyAsync(v => v.Status == FareMatrixStatus.Draft));
    }

    [Fact]
    public async Task ImmediateCorrectionPreservesScheduledPublication()
    {
        var scheduled = Proposal();
        scheduled.EffectiveDate = _service.Today.AddDays(1);
        var revision = await _service.SaveAsync(scheduled, Creator);
        await _service.PublishAsync(revision, true, Creator);

        var correction = await _service.GetManagementAsync();
        Assert.Equal(_service.Today, correction.EffectiveDate);
        correction.ModernBaseFare = 25m;
        correction.ChangeNote = "Correct today's fare";
        revision = await _service.SaveAsync(correction, Creator);
        await _service.PublishAsync(revision, true, Creator);

        var repository = new FareMatrixRepository(_db);
        Assert.Equal(3, (await repository.GetVersionInEffectAsync(_service.Today))?.VersionNumber);
        Assert.Equal(2, (await repository.GetVersionInEffectAsync(_service.Today.AddDays(1)))?.VersionNumber);
    }

    [Fact]
    public async Task FutureDateMustFollowScheduledPublication()
    {
        var scheduled = new DateOnly(2099, 1, 1);
        _db.FareMatrixVersions.Add(new FareMatrixVersionEntity
        {
            VersionNumber = 2,
            Status = FareMatrixStatus.Published,
            EffectiveDate = scheduled
        });
        await _db.SaveChangesAsync();
        await AssertRejectedAsync(model => model.EffectiveDate = scheduled.AddDays(-1));
        await AssertRejectedAsync(model => model.EffectiveDate = scheduled);
        var later = Proposal();
        later.EffectiveDate = scheduled.AddDays(1);
        await _service.PreviewAsync(later);
        Assert.Equal(1, later.Current?.VersionNumber);
        Assert.Equal(scheduled, later.LatestPublishedDate);
        await _service.SaveAsync(later, Creator);
        Assert.Equal(later.EffectiveDate, (await _service.GetEditorAsync()).EffectiveDate);
    }

    private async Task AssertRejectedAsync(Action<FareMatrixDraftModel> invalidate)
    {
        var form = Proposal();
        invalidate(form);
        await Assert.ThrowsAsync<ValidationException>(() => _service.PreviewAsync(form));
        await Assert.ThrowsAsync<ValidationException>(() => _service.SaveAsync(form, Creator));
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Instant { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Instant;
    }

    [Fact]
    public async Task ManilaMidnightActivatesExactlyOneRevisionAndPreservesThePreviousMatrix()
    {
        var clock = new TestClock(new DateTimeOffset(2029, 12, 31, 15, 59, 59, TimeSpan.Zero));
        var repo = new FareMatrixRepository(_db);
        var service = new FareMatrixService(repo, clock);
        await service.SaveAsync(Proposal(), Creator);
        var saved = await service.GetEditorAsync();
        var revision = saved.Revision!.Value;
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(_connection).Options;
        await using var staleDb = new FareLangDbContext(options);
        var stale = new FareMatrixService(new FareMatrixRepository(staleDb), clock);
        Assert.Equal(revision, (await stale.GetEditorAsync()).Revision);
        await service.PublishAsync(revision, true, Creator);
        await Assert.ThrowsAsync<FareDraftConflictException>(() => stale.PublishAsync(revision, true, Creator));
        var history = await service.HistoryAsync();
        Assert.Equal(2, history.Count);
        Assert.Equal("Scheduled", history[0].State(service.Today, 1));
        Assert.Equal(1, (await service.GetEditorAsync()).Current!.VersionNumber);
        Assert.Equal(clock.Instant.UtcDateTime, history[0].PublishedAtUtc);
        clock.Instant = clock.Instant.AddSeconds(1);
        Assert.Equal(2, (await service.GetEditorAsync()).Current!.VersionNumber);
        Assert.Equal(17m, history[1].Version.Rules[JeepneyType.Modern].BaseFare);
        Assert.Single(await _db.FarePublications.ToListAsync());
    }
}
