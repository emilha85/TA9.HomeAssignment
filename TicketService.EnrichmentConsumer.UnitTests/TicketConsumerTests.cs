using System.Net.Sockets;
using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TicketService.Models.Contracts;
using TicketService.Models.Entities;
using TicketService.Models.Enums;
using TicketService.Models.Interfaces;
using TicketService.Models.Messages;

namespace TicketService.EnrichmentConsumer.UnitTests;

public sealed class TicketConsumerTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly TopicPartitionOffset Position = new("topic", 0, 7);

    private readonly IConsumer<string, byte[]> _kafka = Substitute.For<IConsumer<string, byte[]>>();
    private readonly ITicketRepository _repository = Substitute.For<ITicketRepository>();
    private readonly ITicketEnricher _enricher = Substitute.For<ITicketEnricher>();
    private readonly ServiceProvider _services;

    public TicketConsumerTests()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(_repository)
            .AddSingleton(_enricher)
            .AddSingleton(Substitute.For<IProducer<string, byte[]>>())
            .AddSingleton(new EnrichmentSettings())
            .AddScoped<TicketEnrichmentHandler>()
            .BuildServiceProvider();
        _kafka.Assignment.Returns([Position.TopicPartition]);
        _repository.FindAsync("TCK-1", Arg.Any<CancellationToken>())
            .Returns(new Ticket { Id = "TCK-1", Subject = "Subject", Message = "Message" });
        _enricher.EnrichAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EnrichmentResult(TicketCategory.Other, TicketPriority.Low, "Summary"));
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task ProcessedMessage_IsCommitted()
    {
        var committed = new TaskCompletionSource();
        _kafka.When(kafka => kafka.Commit(Arg.Any<ConsumeResult<string, byte[]>>())).Do(_ => committed.TrySetResult());

        await RunUntilAsync(committed.Task, MessagePublished(DateTime.UtcNow));

        _kafka.DidNotReceive().Seek(Arg.Any<TopicPartitionOffset>());
    }

    [Fact]
    public async Task DatabaseUnavailable_ReadsMessageAgainWithoutCommit()
    {
        _repository.FindAsync("TCK-1", Arg.Any<CancellationToken>()).ThrowsAsync(new SocketException());
        var rewound = new TaskCompletionSource();
        _kafka.When(kafka => kafka.Seek(Position)).Do(_ => rewound.TrySetResult());

        await RunUntilAsync(rewound.Task, MessagePublished(DateTime.UtcNow));

        _kafka.DidNotReceive().Commit(Arg.Any<ConsumeResult<string, byte[]>>());
    }

    [Fact]
    public async Task DelayedMessage_IsNotProcessedBeforeItIsDue()
    {
        var published = DateTime.UtcNow;
        var processedAt = new TaskCompletionSource<DateTime>();
        _kafka.When(kafka => kafka.Commit(Arg.Any<ConsumeResult<string, byte[]>>())).Do(_ => processedAt.TrySetResult(DateTime.UtcNow));

        await RunUntilAsync(processedAt.Task, MessagePublished(published), delay: TimeSpan.FromSeconds(1));

        Assert.True(await processedAt.Task - published >= TimeSpan.FromMilliseconds(950));
    }

    private async Task RunUntilAsync(Task condition, ConsumeResult<string, byte[]> message, TimeSpan delay = default)
    {
        var alreadyRead = false;
        _kafka.Consume(Arg.Any<CancellationToken>()).Returns(call =>
        {
            if (alreadyRead)
            {
                call.Arg<CancellationToken>().WaitHandle.WaitOne();
                throw new OperationCanceledException();
            }

            alreadyRead = true;
            return message;
        });
        using var consumer = new TicketConsumer(
            "topic",
            delay,
            _kafka,
            _services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<TicketConsumer>.Instance);

        await consumer.StartAsync(CancellationToken.None);
        try
        {
            await condition.WaitAsync(Timeout);
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
        }
    }

    private static ConsumeResult<string, byte[]> MessagePublished(DateTime publishedAt) => new()
    {
        TopicPartitionOffset = Position,
        Message = new Message<string, byte[]>
        {
            Key = "TCK-1",
            Timestamp = new Timestamp(publishedAt),
            Headers = new Headers { { TicketMessageHeaders.TicketId, Encoding.UTF8.GetBytes("TCK-1") } },
            Value = Encoding.UTF8.GetBytes("""{"subject":"Subject","message":"Message"}""")
        }
    };
}
