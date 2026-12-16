namespace TicketService.Models.Entities;

public class Ticket
{
    public required string Id { get; init; }
    public required string Subject { get; init; }
    public required string Message { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public TicketEnrichment Enrichment { get; init; } = new();
}
