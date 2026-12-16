using Confluent.Kafka;
using Polly;
using Polly.Retry;

namespace TicketService.Api.Messaging;

public static class KafkaResilience
{
    public const string PipelineName = "kafka";

    public static IServiceCollection AddKafkaResilience(this IServiceCollection services) =>
        services.AddResiliencePipeline(PipelineName, pipeline => pipeline
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<KafkaException>(exception => !exception.Error.IsFatal),
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(200),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true
            }));
}
