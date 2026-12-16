using TicketService.Models.Enums;

namespace TicketService.Models.Contracts;

public record EnrichmentResult(TicketCategory Category, TicketPriority Priority, string Summary);
