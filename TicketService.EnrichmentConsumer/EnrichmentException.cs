namespace TicketService.EnrichmentConsumer;

public class EnrichmentException(string reason, bool canRetryLater, Exception? innerException = null)
    : Exception(reason, innerException)
{
    public bool CanRetryLater => canRetryLater;
}
