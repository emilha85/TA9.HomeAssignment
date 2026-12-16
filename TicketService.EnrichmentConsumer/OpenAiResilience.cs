using System.ClientModel;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Polly;
using Polly.Retry;

namespace TicketService.EnrichmentConsumer;

public static class OpenAiResilience
{
    public const string PipelineName = "openai";

    private static readonly TimeSpan MaxRateLimitWait = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddOpenAiResilience(this IServiceCollection services, EnrichmentSettings settings) =>
        services.AddResiliencePipeline(PipelineName, pipeline => pipeline
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(IsWorthAnotherAttempt),
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromSeconds(1),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                DelayGenerator = arguments => ValueTask.FromResult(RequestedWait(arguments.Outcome.Exception))
            })
            .AddTimeout(settings.CallTimeout));

    private static bool IsWorthAnotherAttempt(Exception exception) => exception switch
    {
        OperationCanceledException => false,
        ClientResultException { Status: 408 or 429 } => true,
        ClientResultException { Status: >= 400 and < 500 } => false,
        _ => true
    };

    private static TimeSpan? RequestedWait(Exception? exception)
    {
        if (exception is not ClientResultException { Status: 429 } rateLimited
            || rateLimited.GetRawResponse()?.Headers.TryGetValue("retry-after", out var header) is not true
            || !double.TryParse(header, CultureInfo.InvariantCulture, out var seconds))
        {
            return null;
        }

        return TimeSpan.FromSeconds(Math.Clamp(seconds, 0, MaxRateLimitWait.TotalSeconds));
    }
}
