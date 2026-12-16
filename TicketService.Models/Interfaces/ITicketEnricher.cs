using TicketService.Models.Contracts;

namespace TicketService.Models.Interfaces;

public interface ITicketEnricher
{
    Task<EnrichmentResult> EnrichAsync(string subject, string message, CancellationToken cancellationToken);
}
