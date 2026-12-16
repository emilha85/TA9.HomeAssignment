using TicketService.Models.Entities;
using TicketService.Models.Enums;

namespace TicketService.Models.Contracts;

public record TicketResponse(
    string Id,
    string Subject,
    string Message,
    DateTimeOffset CreatedAt,
    EnrichmentResponse Enrichment)
{
    public static TicketResponse From(Ticket ticket) => new(
        ticket.Id,
        ticket.Subject,
        ticket.Message,
        ticket.CreatedAt,
        EnrichmentResponse.From(ticket.Enrichment));
}

public record EnrichmentResponse(
    TicketCategory? Category,
    TicketPriority? Priority,
    string? Summary)
{
    public static EnrichmentResponse From(TicketEnrichment enrichment) => new(
        enrichment.Category,
        enrichment.Priority,
        enrichment.Summary);
}
