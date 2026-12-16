using Microsoft.Extensions.DependencyInjection;
using Polly;
using Polly.Retry;

namespace TicketService.DB;

public static class DatabaseResilience
{
    public const string PipelineName = "database";

    private static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(10);

    public static IServiceCollection AddDatabaseResilience(this IServiceCollection services) =>
        services.AddResiliencePipeline(PipelineName, pipeline => pipeline
            .AddTimeout(TotalTimeout)
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(DatabaseErrors.IsUnavailable),
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromMilliseconds(300),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true
            }));
}
