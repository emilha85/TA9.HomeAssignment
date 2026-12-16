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
    private const string ApiKeySetting = "OPENAI_API_KEY";
    private const string EndpointSetting = "OpenAI:Endpoint";
    private const string MockEndpointSetting = "OpenAI:MockEndpoint";

    private static readonly TimeSpan MaxProcessingTime = TimeSpan.FromMinutes(10);

    public static IServiceCollection AddTicketEnrichment(this IServiceCollection services, IConfiguration configuration)
    {
        var useMock = IsMissing(configuration, ApiKeySetting);
        if (useMock && IsMissing(configuration, MockEndpointSetting))
        {
            return services;
        }

        var settings = configuration.GetSection("Enrichment").Get<EnrichmentSettings>() ?? new EnrichmentSettings();
        var bootstrapServers = Required(configuration, "Kafka:BootstrapServers");

        services.Configure<HostOptions>(options =>
            options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore);
        services.AddSingleton(settings);
        services.AddOpenAiResilience(settings);
        services.AddSingleton(_ => useMock
            ? CreateChatClient(configuration, apiKey: "mock", MockEndpointSetting)
            : CreateChatClient(configuration, Required(configuration, ApiKeySetting), EndpointSetting));
        services.AddSingleton<ITicketEnricher, OpenAiTicketEnricher>();
        services.AddScoped<TicketEnrichmentHandler>();

        return services
            .AddTicketConsumer(bootstrapServers, "ticket-enrichment", NewTicketArrived.Topic, TimeSpan.Zero)
            .AddTicketConsumer(bootstrapServers, "ticket-enrichment-retry", EnrichmentTopics.Retry, settings.RetryDelay);
    }

    public static void WarnIfOpenAiIsNotUsed(this IHost host)
    {
        var configuration = host.Services.GetRequiredService<IConfiguration>();
        if (IsMissing(configuration, ApiKeySetting))
        {
            var fallback = IsMissing(configuration, MockEndpointSetting)
                ? "tickets will not be enriched"
                : $"tickets are enriched by the mock at {configuration[MockEndpointSetting]}";
            host.Services.GetRequiredService<ILogger<TicketConsumer>>()
                .LogWarning("{Setting} is not set, so {Fallback}", ApiKeySetting, fallback);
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

    private static ChatClient CreateChatClient(IConfiguration configuration, string apiKey, string endpointSetting) => new(
        Required(configuration, "OpenAI:Model"),
        new ApiKeyCredential(apiKey),
        new OpenAIClientOptions
        {
            Endpoint = new Uri(Required(configuration, endpointSetting)),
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

    private static bool IsMissing(IConfiguration configuration, string name) =>
        string.IsNullOrWhiteSpace(configuration[name]);

    private static string Required(IConfiguration configuration, string name) =>
        configuration[name] ?? throw new InvalidOperationException($"Setting '{name}' is missing.");
}
