using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Polly;
using TicketService.Api.Messaging;
using TicketService.Models.Entities;
using TicketService.Models.Messages;

namespace TicketService.Api.UnitTests;

public sealed class TicketEventPublisherTests : IDisposable
{
    private const int MaxAttempts = 3;

    private static readonly Ticket Ticket = new() { Id = "TCK-1", Subject = "Charged twice", Message = "שלום \"quoted\"" };

    private readonly IProducer<string, byte[]> _producer = Substitute.For<IProducer<string, byte[]>>();
    private readonly ILogger<TicketEventPublisher> _logger = Substitute.For<ILogger<TicketEventPublisher>>();
    private readonly ServiceProvider _services = new ServiceCollection().AddLogging().AddKafkaResilience().BuildServiceProvider();
    private readonly TicketEventPublisher _publisher;

    public TicketEventPublisherTests()
    {
        var pipeline = _services.GetRequiredKeyedService<ResiliencePipeline>(KafkaResilience.PipelineName);
        _publisher = new TicketEventPublisher(_producer, pipeline, _logger);
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task Publish_SendsTicketToTopicWithKeyHeadersAndPayload()
    {
        Message<string, byte[]>? sent = null;
        await _producer.ProduceAsync(NewTicketArrived.Topic, Arg.Do<Message<string, byte[]>>(message => sent = message), Arg.Any<CancellationToken>());

        await _publisher.PublishNewTicketAsync(Ticket);

        Assert.NotNull(sent);
        Assert.Equal("TCK-1", sent.Key);
        Assert.Equal("TCK-1", Header(sent, TicketMessageHeaders.TicketId));
        Assert.Equal("NewTicketArrived", Header(sent, TicketMessageHeaders.EventType));
        using var payload = JsonDocument.Parse(sent.Value);
        Assert.Equal("Charged twice", payload.RootElement.GetProperty("subject").GetString());
        Assert.Equal("שלום \"quoted\"", payload.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Publish_TemporaryFailure_RetriesUntilSent()
    {
        ProducerFailsWith(new Error(ErrorCode.Local_MsgTimedOut), failures: 2);

        await _publisher.PublishNewTicketAsync(Ticket);

        Assert.Equal(MaxAttempts, AttemptCount());
        Assert.Equal(0, LoggedErrorCount());
    }

    [Fact]
    public async Task Publish_KafkaStaysDown_LogsErrorInsteadOfThrowing()
    {
        ProducerFailsWith(new Error(ErrorCode.Local_MsgTimedOut), failures: int.MaxValue);

        await _publisher.PublishNewTicketAsync(Ticket);

        Assert.Equal(MaxAttempts, AttemptCount());
        Assert.Equal(1, LoggedErrorCount());
    }

    [Fact]
    public async Task Publish_FatalError_IsNotRetried()
    {
        ProducerFailsWith(new Error(ErrorCode.Local_Fatal, "fatal", isFatal: true), failures: int.MaxValue);

        await _publisher.PublishNewTicketAsync(Ticket);

        Assert.Equal(1, AttemptCount());
        Assert.Equal(1, LoggedErrorCount());
    }

    private void ProducerFailsWith(Error error, int failures)
    {
        var attempts = 0;
        _producer.ProduceAsync(default(string)!, default!, default).ReturnsForAnyArgs(_ =>
            attempts++ < failures
                ? Task.FromException<DeliveryResult<string, byte[]>>(new ProduceException<string, byte[]>(error, new DeliveryResult<string, byte[]>()))
                : Task.FromResult(new DeliveryResult<string, byte[]>()));
    }

    private int AttemptCount() =>
        _producer.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(_producer.ProduceAsync));

    private int LoggedErrorCount() =>
        _logger.ReceivedCalls().Count(call =>
            call.GetMethodInfo().Name == nameof(ILogger.Log) && call.GetArguments()[0] is LogLevel.Error);

    private static string Header(Message<string, byte[]> message, string name) =>
        Encoding.UTF8.GetString(message.Headers.GetLastBytes(name));
}
