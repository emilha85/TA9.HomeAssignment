using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using TicketService.DB;
using TicketService.Models.Entities;
using TicketService.Models.Enums;
using TicketService.Models.Interfaces;
using TicketService.Models.Messages;

namespace TicketService.EnrichmentConsumer;

public class TicketEnrichmentHandler(
    ITicketRepository repository,
    ITicketEnricher enricher,
    IProducer<string, byte[]> producer,
    EnrichmentSettings settings,
    ILogger<TicketEnrichmentHandler> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public async Task HandleAsync(Message<string, byte[]> message, CancellationToken cancellationToken)
    {
        try
        {
            await EnrichAsync(message, cancellationToken);
        }
        catch (Exception exception) when (!IsTemporary(exception))
        {
            logger.LogError(exception, "Message {Key} cannot be processed and was moved to {Topic}", message.Key, EnrichmentTopics.DeadLetter);
            await ForwardAsync(EnrichmentTopics.DeadLetter, message, cancellationToken);
        }
    }

    private async Task EnrichAsync(Message<string, byte[]> message, CancellationToken cancellationToken)
    {
        var ticketId = Encoding.UTF8.GetString(message.Headers.GetLastBytes(TicketMessageHeaders.TicketId));
        var content = JsonSerializer.Deserialize<NewTicketArrived>(message.Value, JsonOptions)
            ?? throw new JsonException("The message is empty.");
        var ticket = await repository.FindAsync(ticketId, cancellationToken)
            ?? throw new InvalidOperationException($"Ticket '{ticketId}' does not exist.");

        if (ticket.Enrichment.Status != EnrichmentStatus.Pending)
        {
            return;
        }

        try
        {
            var result = await enricher.EnrichAsync(content.Subject, content.Message, cancellationToken);
            await repository.SaveEnrichmentAsync(ticketId, result, cancellationToken);
            logger.LogInformation("Ticket {TicketId} was enriched", ticketId);
        }
        catch (EnrichmentException exception)
        {
            await HandleFailureAsync(ticket, message, exception, cancellationToken);
        }
    }

    private async Task HandleFailureAsync(
        Ticket ticket,
        Message<string, byte[]> message,
        EnrichmentException exception,
        CancellationToken cancellationToken)
    {
        if (exception.CanRetryLater && ticket.Enrichment.Attempts + 1 < settings.MaxAttempts)
        {
            await repository.SaveFailureAsync(ticket.Id, EnrichmentStatus.Pending, exception.Message, cancellationToken);
            await ForwardAsync(EnrichmentTopics.Retry, message, cancellationToken);
            logger.LogWarning(exception, "Ticket {TicketId} will be retried in {Delay}", ticket.Id, settings.RetryDelay);
            return;
        }

        await repository.SaveFailureAsync(ticket.Id, EnrichmentStatus.Failed, exception.Message, cancellationToken);
        logger.LogError(exception, "Ticket {TicketId} could not be enriched", ticket.Id);
    }

    private Task ForwardAsync(string topic, Message<string, byte[]> message, CancellationToken cancellationToken) =>
        producer.ProduceAsync(
            topic,
            new Message<string, byte[]> { Key = message.Key, Headers = message.Headers, Value = message.Value },
            cancellationToken);

    private static bool IsTemporary(Exception exception) =>
        exception is KafkaException or OperationCanceledException || DatabaseErrors.IsUnavailable(exception);
}
