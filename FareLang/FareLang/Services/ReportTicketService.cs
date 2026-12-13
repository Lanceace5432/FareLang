using FareLang.Data;
using FareLang.Models;
using System.ComponentModel.DataAnnotations;

namespace FareLang.Services;

public sealed class ReportTicketService(TicketRepository repository)
{
    public async Task<Guid> SubmitAsync(ReportFormModel form, CancellationToken cancellationToken)
    {
        Validator.ValidateObject(form, new ValidationContext(form), validateAllProperties: true);
        var ticket = new ReportTicketEntity
        {
            Reference = Guid.NewGuid(),
            Type = form.Type!.Value,
            Details = form.Details!.Trim(),
            TripDetails = form.TripDetails?.Trim(),
            ConsentGiven = form.ConsentGiven,
            CreatedAtUtc = DateTime.UtcNow,
            Status = ReportStatus.Saved
        };

        await repository.SaveAsync(ticket, cancellationToken);
        return ticket.Reference;
    }
}
