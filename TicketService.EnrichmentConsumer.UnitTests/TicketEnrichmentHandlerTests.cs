using System.Net.Sockets;
using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TicketService.Models.Contracts;
using TicketService.Models.Entities;
using TicketService.Models.Enums;
using TicketService.Models.Interfaces;
using TicketService.Models.Messages;

namespace TicketService.EnrichmentConsumer.UnitTests;

public class TicketEnrichmentHandlerTests
{
    private const string TicketId = "TCK-1";
    private const string Payload = """{"subject":"Charged twice","message":"I see two charges."}""";

    private static readonly EnrichmentResult Result = new(TicketCategory.Payments, TicketPriority.High, "Customer was charged twice.");

    private readonly ITicketRepository _repository = Substitute.For<ITicketRepository>();
    private readonly ITicketEnricher _enricher = Substitute.For<ITicketEnricher>();
    private readonly IProducer<string, byte[]> _producer = Substitute.For<IProducer<string, byte[]>>();
    private readonly TicketEnrichmentHandler _handler;

    public TicketEnrichmentHandlerTests()
    {
        _handler = new TicketEnrichmentHandler(
            _repository,
            _enricher,
            _producer,
            new EnrichmentSettings { MaxAttempts = 3 },
            NullLogger<TicketEnrichmentHandler>.Instance);
        TicketIsSaved(EnrichmentStatus.Pending);
        _enricher.EnrichAsync("Charged twice", "I see two charges.", Arg.Any<CancellationToken>()).Returns(Result);
    }

    [Fact]
    public async Task PendingTicket_IsEnrichedAndSaved()
    {
        await HandleAsync(CreateMessage());

        await _repository.Received(1).SaveEnrichmentAsync(TicketId, Result, Arg.Any<CancellationToken>());
        AssertNothingForwarded();
    }

    [Theory]
    [InlineData(EnrichmentStatus.Completed)]
    [InlineData(EnrichmentStatus.Failed)]
    public async Task FinishedTicket_IsSkipped(EnrichmentStatus status)
    {
        TicketIsSaved(status);

        await HandleAsync(CreateMessage());

        Assert.Empty(_enricher.ReceivedCalls());
        AssertNothingForwarded();
    }

    [Fact]
    public async Task TemporaryFailure_KeepsTicketPendingAndSendsMessageToRetryTopic()
    {
        EnrichmentFails(canRetryLater: true);
        var message = CreateMessage();

        await HandleAsync(message);

        await _repository.Received(1).SaveFailureAsync(TicketId, EnrichmentStatus.Pending, "Reason", Arg.Any<CancellationToken>());
        await AssertForwardedAsync(EnrichmentTopics.Retry, message);
    }

    [Fact]
    public async Task TemporaryFailureOnLastAttempt_MarksTicketFailed()
    {
        TicketIsSaved(EnrichmentStatus.Pending, attempts: 2);
        EnrichmentFails(canRetryLater: true);

        await HandleAsync(CreateMessage());

        await _repository.Received(1).SaveFailureAsync(TicketId, EnrichmentStatus.Failed, "Reason", Arg.Any<CancellationToken>());
        AssertNothingForwarded();
    }

    [Fact]
    public async Task PermanentFailure_MarksTicketFailed()
    {
        EnrichmentFails(canRetryLater: false);

        await HandleAsync(CreateMessage());

        await _repository.Received(1).SaveFailureAsync(TicketId, EnrichmentStatus.Failed, "Reason", Arg.Any<CancellationToken>());
        AssertNothingForwarded();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{"subject":"Charged twice"}""")]
    [InlineData("""{"subject":null,"message":"I see two charges."}""")]
    public async Task UnreadableMessage_IsMovedToDeadLetterTopic(string payload)
    {
        var message = CreateMessage(payload);

        await HandleAsync(message);

        Assert.Empty(_enricher.ReceivedCalls());
        await AssertForwardedAsync(EnrichmentTopics.DeadLetter, message);
    }

    [Fact]
    public async Task MessageWithoutTicketId_IsMovedToDeadLetterTopic()
    {
        var message = CreateMessage();
        message.Headers = [];

        await HandleAsync(message);

        await AssertForwardedAsync(EnrichmentTopics.DeadLetter, message);
    }

    [Fact]
    public async Task UnknownTicket_IsMovedToDeadLetterTopic()
    {
        _repository.FindAsync(TicketId, Arg.Any<CancellationToken>()).Returns((Ticket?)null);
        var message = CreateMessage();

        await HandleAsync(message);

        Assert.Empty(_enricher.ReceivedCalls());
        await AssertForwardedAsync(EnrichmentTopics.DeadLetter, message);
    }

    [Fact]
    public async Task DatabaseUnavailable_FailsSoMessageIsReadAgain()
    {
        _repository.SaveEnrichmentAsync(TicketId, Result, Arg.Any<CancellationToken>()).ThrowsAsync(new SocketException());

        await Assert.ThrowsAsync<SocketException>(() => HandleAsync(CreateMessage()));

        AssertNothingForwarded();
    }

    [Fact]
    public async Task RetryTopicUnavailable_FailsSoMessageIsReadAgain()
    {
        EnrichmentFails(canRetryLater: true);
        _producer.ProduceAsync(EnrichmentTopics.Retry, Arg.Any<Message<string, byte[]>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new KafkaException(ErrorCode.Local_MsgTimedOut));

        await Assert.ThrowsAsync<KafkaException>(() => HandleAsync(CreateMessage()));
    }

    private Task HandleAsync(Message<string, byte[]> message) => _handler.HandleAsync(message, CancellationToken.None);

    private void TicketIsSaved(EnrichmentStatus status, int attempts = 0) =>
        _repository.FindAsync(TicketId, Arg.Any<CancellationToken>()).Returns(new Ticket
        {
            Id = TicketId,
            Subject = "Charged twice",
            Message = "I see two charges.",
            Enrichment = new TicketEnrichment { Status = status, Attempts = attempts }
        });

    private void EnrichmentFails(bool canRetryLater) =>
        _enricher.EnrichAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new EnrichmentException("Reason", canRetryLater));

    private void AssertNothingForwarded() => Assert.Empty(_producer.ReceivedCalls());

    private Task AssertForwardedAsync(string topic, Message<string, byte[]> original) =>
        _producer.Received(1).ProduceAsync(
            topic,
            Arg.Is<Message<string, byte[]>>(message =>
                message.Key == original.Key && message.Value == original.Value && message.Headers == original.Headers),
            Arg.Any<CancellationToken>());

    private static Message<string, byte[]> CreateMessage(string payload = Payload) => new()
    {
        Key = TicketId,
        Headers = new Headers { { TicketMessageHeaders.TicketId, Encoding.UTF8.GetBytes(TicketId) } },
        Value = Encoding.UTF8.GetBytes(payload)
    };
}
