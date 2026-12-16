using System.ClientModel;
using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenAI;
using OpenAI.Chat;
using TicketService.Models.Interfaces;

namespace TicketService.EnrichmentConsumer;

public static class EnrichmentExtensions
{
    private const string ApiKeySetting = "OpenAI:ApiKey";

    public static IServiceCollection AddTicketEnrichment(this IServiceCollection services, IConfiguration configuration)
    {
        if (string.IsNullOrEmpty(configuration[ApiKeySetting]))
        {
            return services;
        }

        services.Configure<HostOptions>(options =>
            options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore);
        services.AddSingleton(_ => CreateChatClient(configuration));
        services.AddSingleton<ITicketEnricher, OpenAiTicketEnricher>();
        services.AddSingleton(_ => CreateConsumer(configuration));

        return services.AddHostedService<NewTicketArrivedConsumer>();
    }

    public static void WarnIfEnrichmentIsDisabled(this IHost host)
    {
        if (host.Services.GetService<ITicketEnricher>() is null)
        {
            host.Services.GetRequiredService<ILogger<NewTicketArrivedConsumer>>().LogWarning("Setting '{Setting}' is missing, so tickets will not be enriched", ApiKeySetting);
        }
    }

    private static ChatClient CreateChatClient(IConfiguration configuration) => new(
        Required(configuration, "OpenAI:Model"),
        new ApiKeyCredential(Required(configuration, ApiKeySetting)),
        new OpenAIClientOptions { Endpoint = new Uri(Required(configuration, "OpenAI:Endpoint")) });

    private static IConsumer<string, byte[]> CreateConsumer(IConfiguration configuration) =>
        new ConsumerBuilder<string, byte[]>(new ConsumerConfig
        {
            BootstrapServers = Required(configuration, "Kafka:BootstrapServers"),
            GroupId = "ticket-enrichment",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        }).Build();

    private static string Required(IConfiguration configuration, string name) =>
        configuration[name] ?? throw new InvalidOperationException($"Setting '{name}' is missing.");
}
