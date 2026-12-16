using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Polly;
using TicketService.Models.Entities;
using TicketService.Models.Interfaces;
using TicketService.Models.Messages;

namespace TicketService.Api.Messaging;

public class TicketEventPublisher(
    IProducer<string, byte[]> producer,
    [FromKeyedServices(KafkaResilience.PipelineName)] ResiliencePipeline pipeline,
    ILogger<TicketEventPublisher> logger) : ITicketEventPublisher
{
    public async Task PublishNewTicketAsync(Ticket ticket)
    {
        try
        {
            await pipeline.ExecuteAsync(async _ =>
                await producer.ProduceAsync(NewTicketArrived.Topic, ToMessage(ticket)));
        }
        catch (KafkaException exception)
        {
            logger.LogError(
                exception,
                "Ticket {TicketId} was saved but NewTicketArrived was not published",
                ticket.Id);
        }
    }

    private static Message<string, byte[]> ToMessage(Ticket ticket) => new()
    {
        Key = ticket.Id,
        Headers = new Headers
        {
            { TicketMessageHeaders.TicketId, Encoding.UTF8.GetBytes(ticket.Id) },
            { TicketMessageHeaders.EventType, Encoding.UTF8.GetBytes(nameof(NewTicketArrived)) }
        },
        Value = JsonSerializer.SerializeToUtf8Bytes(
            new NewTicketArrived(ticket.Subject, ticket.Message),
            JsonSerializerOptions.Web)
    };
}
