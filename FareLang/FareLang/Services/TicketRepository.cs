using FareLang.Data;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Services;

public sealed class TicketRepository(FareLangDbContext db)
{
    public async Task SaveAsync(ReportTicketEntity ticket, CancellationToken cancellationToken)
    {
        db.ReportTickets.Add(ticket);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<ReportStatus?> GetStatusAsync(Guid reference, CancellationToken cancellationToken) =>
        db.ReportTickets.Where(ticket => ticket.Reference == reference)
            .Select(ticket => (ReportStatus?)ticket.Status)
            .SingleOrDefaultAsync(cancellationToken);
}
