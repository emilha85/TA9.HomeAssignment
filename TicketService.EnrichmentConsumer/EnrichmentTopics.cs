namespace TicketService.EnrichmentConsumer;

public static class EnrichmentTopics
{
    public const string Retry = "tickets.enrichment-retry";
    public const string DeadLetter = "tickets.dead-letter";
}
