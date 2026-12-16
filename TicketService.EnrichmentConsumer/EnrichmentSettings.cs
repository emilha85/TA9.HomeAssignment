namespace TicketService.EnrichmentConsumer;

public record EnrichmentSettings
{
    public TimeSpan CallTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMinutes(5);
    public int MaxAttempts { get; init; } = 288;
}
