using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TicketService.EnrichmentConsumer;

public class TicketConsumer(
    string topic,
    TimeSpan delay,
    IConsumer<string, byte[]> consumer,
    IServiceScopeFactory scopeFactory,
    ILogger<TicketConsumer> logger) : BackgroundService
{
    private static readonly TimeSpan PauseAfterError = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        consumer.Subscribe(topic);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await ProcessNextAsync(stoppingToken);
            }
        }
        finally
        {
            consumer.Close();
            consumer.Dispose();
        }
    }

    private async Task ProcessNextAsync(CancellationToken cancellationToken)
    {
        ConsumeResult<string, byte[]>? received = null;
        try
        {
            received = consumer.Consume(cancellationToken);
            await WaitUntilDueAsync(received.Message.Timestamp, cancellationToken);

            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<TicketEnrichmentHandler>();
            await handler.HandleAsync(received.Message, cancellationToken);

            consumer.Commit(received);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Reading from {Topic} failed and will be tried again in {Pause}", topic, PauseAfterError);
            ReadAgain(received);
            await Task.Delay(PauseAfterError, cancellationToken);
        }
    }

    private async Task WaitUntilDueAsync(Timestamp publishedAt, CancellationToken cancellationToken)
    {
        var remaining = publishedAt.UtcDateTime + delay - DateTime.UtcNow;
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, cancellationToken);
        }
    }

    private void ReadAgain(ConsumeResult<string, byte[]>? received)
    {
        if (received is not null && consumer.Assignment.Contains(received.TopicPartition))
        {
            consumer.Seek(received.TopicPartitionOffset);
        }
    }
}
