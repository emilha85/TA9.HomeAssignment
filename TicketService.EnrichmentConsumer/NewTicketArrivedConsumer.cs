using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TicketService.Models.Interfaces;
using TicketService.Models.Messages;

namespace TicketService.EnrichmentConsumer;

public class NewTicketArrivedConsumer(
    IConsumer<string, byte[]> consumer,
    ITicketEnricher enricher,
    IServiceScopeFactory scopeFactory,
    ILogger<NewTicketArrivedConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        consumer.Subscribe(NewTicketArrived.Topic);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var received = consumer.Consume(stoppingToken);
                await EnrichAsync(received.Message, stoppingToken);
                consumer.Commit(received);
            }
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task EnrichAsync(Message<string, byte[]> message, CancellationToken cancellationToken)
    {
        var ticketId = Encoding.UTF8.GetString(message.Headers.GetLastBytes(TicketMessageHeaders.TicketId));
        var ticket = JsonSerializer.Deserialize<NewTicketArrived>(message.Value, JsonSerializerOptions.Web)!;

        var result = await enricher.EnrichAsync(ticket.Subject, ticket.Message, cancellationToken);

        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITicketRepository>();
        await repository.SaveEnrichmentAsync(ticketId, result, cancellationToken);

        logger.LogInformation("Ticket {TicketId} was enriched", ticketId);
    }
}
