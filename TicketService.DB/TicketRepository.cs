using Microsoft.EntityFrameworkCore;
using Npgsql;
using TicketService.Models.Entities;
using TicketService.Models.Interfaces;

namespace TicketService.DB;

public class TicketRepository(TicketDbContext db) : ITicketRepository
{
    public Task<Ticket?> FindAsync(string id, CancellationToken cancellationToken) =>
        db.Tickets
            .AsNoTracking()
            .Include(ticket => ticket.Enrichment)
            .SingleOrDefaultAsync(ticket => ticket.Id == id, cancellationToken);

    public async Task<bool> TryAddAsync(Ticket ticket, CancellationToken cancellationToken)
    {
        if (await db.Tickets.AnyAsync(existing => existing.Id == ticket.Id, cancellationToken))
        {
            return false;
        }

        db.Tickets.Add(ticket);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsDuplicateKey(exception))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private static bool IsDuplicateKey(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
