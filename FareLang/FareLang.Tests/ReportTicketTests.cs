using FareLang.Controllers;
using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace FareLang.Tests;

public sealed class ReportTicketTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private FareLangDbContext _db = null!;
    private TicketRepository _repository = null!;
    private ReportTicketService _service = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(_connection).Options;
        _db = new FareLangDbContext(options);
        await _db.Database.EnsureCreatedAsync();
        _repository = new TicketRepository(_db);
        _service = new ReportTicketService(_repository);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static ReportFormModel ValidReport() => new()
    {
        Type = ReportType.Overcharging,
        Details = "Charged more than the posted fare.",
        TripDetails = "Modern, 6 km",
        ConsentGiven = true
    };

    [Fact]
    public async Task EachConcernSavesWithItsOwnReferenceAndStatus()
    {
        foreach (var type in Enum.GetValues<ReportType>())
        {
            var form = ValidReport();
            form.Type = type;
            var reference = await _service.SubmitAsync(form, default);
            Assert.NotEqual(Guid.Empty, reference);
            Assert.Equal(ReportStatus.Saved, await _repository.GetStatusAsync(reference, default));
            var ticket = await _db.ReportTickets.AsNoTracking().SingleAsync(t => t.Reference == reference);
            Assert.Equal(type, ticket.Type);
            Assert.Equal(form.TripDetails, ticket.TripDetails);
            Assert.Equal(form.Details, ticket.Details);
            Assert.True(ticket.ConsentGiven);
        }
        Assert.Equal(4, await _db.ReportTickets.CountAsync());
        Assert.Null(await _repository.GetStatusAsync(Guid.NewGuid(), default));
    }

    [Theory]
    [InlineData(null, "Details", true)]
    [InlineData((ReportType)99, "Details", true)]
    [InlineData(ReportType.Other, "  ", true)]
    [InlineData(ReportType.Other, "Details", false)]
    public async Task InvalidReportsAreNeverSaved(ReportType? type, string details, bool consent)
    {
        var form = new ReportFormModel { Type = type, Details = details, ConsentGiven = consent };
        await Assert.ThrowsAsync<ValidationException>(() => _service.SubmitAsync(form, default));
        Assert.False(await _db.ReportTickets.AnyAsync());
    }

    [Fact]
    public async Task FailedInsertReturnsFormWithoutReceipt()
    {
        await _db.Database.ExecuteSqlRawAsync("DROP TABLE ReportTickets");
        var controller = new ReportController(_service, _repository)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var form = ValidReport();
        var result = Assert.IsType<ViewResult>(await controller.Create(form, default));
        Assert.Same(form, result.Model);
        Assert.Equal(503, controller.Response.StatusCode);
        Assert.False(controller.ModelState.IsValid);
    }
}
