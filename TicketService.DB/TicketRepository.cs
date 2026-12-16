using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Polly;
using TicketService.Models.Entities;
using TicketService.Models.Interfaces;

namespace TicketService.DB;

public class TicketRepository(
    TicketDbContext db,
    [FromKeyedServices(DatabaseResilience.PipelineName)] ResiliencePipeline pipeline) : ITicketRepository
{
    public async Task<Ticket?> FindAsync(string id, CancellationToken cancellationToken) =>
        await pipeline.ExecuteAsync(
            async token => await db.Tickets
                .AsNoTracking()
                .Include(ticket => ticket.Enrichment)
                .SingleOrDefaultAsync(ticket => ticket.Id == id, token),
            cancellationToken);

    public async Task<bool> TryAddAsync(Ticket ticket, CancellationToken cancellationToken)
    {
        var previousSaveMayHaveSucceeded = false;

        return await pipeline.ExecuteAsync(
            async token =>
            {
                db.ChangeTracker.Clear();

                if (await db.Tickets.AnyAsync(existing => existing.Id == ticket.Id, token))
                {
                    return previousSaveMayHaveSucceeded;
                }

                previousSaveMayHaveSucceeded = true;
                return await InsertAsync(ticket, token);
            },
            cancellationToken);
    }

    private async Task<bool> InsertAsync(Ticket ticket, CancellationToken cancellationToken)
    {
        db.Tickets.Add(ticket);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsDuplicateKey(exception))
        {
            return false;
        }
    }

    private static bool IsDuplicateKey(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
