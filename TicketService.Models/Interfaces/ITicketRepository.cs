using TicketService.Models.Contracts;
using TicketService.Models.Entities;

namespace TicketService.Models.Interfaces;

public interface ITicketRepository
{
    Task<Ticket?> FindAsync(string id, CancellationToken cancellationToken);

    Task<bool> TryAddAsync(Ticket ticket, CancellationToken cancellationToken);

    Task SaveEnrichmentAsync(string ticketId, EnrichmentResult result, CancellationToken cancellationToken);
}
