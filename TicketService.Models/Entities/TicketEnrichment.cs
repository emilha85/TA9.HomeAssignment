using TicketService.Models.Enums;

namespace TicketService.Models.Entities;

public class TicketEnrichment
{
    public string TicketId { get; init; } = null!;
    public EnrichmentStatus Status { get; set; } = EnrichmentStatus.Pending;
    public TicketCategory? Category { get; set; }
    public TicketPriority? Priority { get; set; }
    public string? Summary { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
