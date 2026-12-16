using System.ClientModel;
using System.ClientModel.Primitives;
using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenAI;
using OpenAI.Chat;
using TicketService.Models.Interfaces;
using TicketService.Models.Messages;

namespace TicketService.EnrichmentConsumer;

public static class EnrichmentExtensions
{
    private const string ApiKeySetting = "OpenAI:ApiKey";

    private static readonly TimeSpan MaxProcessingTime = TimeSpan.FromMinutes(10);

    public static IServiceCollection AddTicketEnrichment(this IServiceCollection services, IConfiguration configuration)
    {
        if (string.IsNullOrEmpty(configuration[ApiKeySetting]))
        {
            return services;
        }

        var settings = configuration.GetSection("Enrichment").Get<EnrichmentSettings>() ?? new EnrichmentSettings();
        var bootstrapServers = Required(configuration, "Kafka:BootstrapServers");

        services.Configure<HostOptions>(options =>
            options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore);
        services.AddSingleton(settings);
        services.AddOpenAiResilience(settings);
        services.AddSingleton(_ => CreateChatClient(configuration));
        services.AddSingleton<ITicketEnricher, OpenAiTicketEnricher>();
        services.AddScoped<TicketEnrichmentHandler>();

        return services
            .AddTicketConsumer(bootstrapServers, "ticket-enrichment", NewTicketArrived.Topic, TimeSpan.Zero)
            .AddTicketConsumer(bootstrapServers, "ticket-enrichment-retry", EnrichmentTopics.Retry, settings.RetryDelay);
    }

    public static void WarnIfEnrichmentIsDisabled(this IHost host)
    {
        if (host.Services.GetService<ITicketEnricher>() is null)
        {
            host.Services.GetRequiredService<ILogger<TicketConsumer>>()
                .LogWarning("Setting '{Setting}' is missing, so tickets will not be enriched", ApiKeySetting);
        }
    }

    private static IServiceCollection AddTicketConsumer(
        this IServiceCollection services,
        string bootstrapServers,
        string groupId,
        string topic,
        TimeSpan delay) =>
        services.AddSingleton<IHostedService>(provider => new TicketConsumer(
            topic,
            delay,
            CreateConsumer(bootstrapServers, groupId, delay + MaxProcessingTime),
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ILogger<TicketConsumer>>()));

    private static ChatClient CreateChatClient(IConfiguration configuration) => new(
        Required(configuration, "OpenAI:Model"),
        new ApiKeyCredential(Required(configuration, ApiKeySetting)),
        new OpenAIClientOptions
        {
            Endpoint = new Uri(Required(configuration, "OpenAI:Endpoint")),
            RetryPolicy = new ClientRetryPolicy(maxRetries: 0)
        });

    private static IConsumer<string, byte[]> CreateConsumer(string bootstrapServers, string groupId, TimeSpan maxPollInterval) =>
        new ConsumerBuilder<string, byte[]>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId = groupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            MaxPollIntervalMs = (int)maxPollInterval.TotalMilliseconds
        }).Build();

    private static string Required(IConfiguration configuration, string name) =>
        configuration[name] ?? throw new InvalidOperationException($"Setting '{name}' is missing.");
}
