using Confluent.Kafka;
using TicketService.Models.Interfaces;

namespace TicketService.Api.Messaging;

public static class MessagingExtensions
{
    private const int PublishAttemptTimeoutMs = 1500;

    public static IServiceCollection AddTicketEventPublisher(this IServiceCollection services, IConfiguration configuration)
    {
        var bootstrapServers = configuration["Kafka:BootstrapServers"]
            ?? throw new InvalidOperationException("Setting 'Kafka:BootstrapServers' is missing.");

        services.AddSingleton(provider => CreateProducer(
            bootstrapServers,
            provider.GetRequiredService<ILogger<TicketEventPublisher>>()));

        services.AddKafkaResilience();

        return services.AddSingleton<ITicketEventPublisher, TicketEventPublisher>();
    }

    public static void StartTicketEventPublisher(this IHost host) =>
        host.Services.GetRequiredService<ITicketEventPublisher>();

    private static IProducer<string, byte[]> CreateProducer(string bootstrapServers, ILogger logger)
    {
        var config = new ProducerConfig
        {
            BootstrapServers = bootstrapServers,
            ClientId = "ticket-service-api",
            Acks = Acks.All,
            EnableIdempotence = true,
            MessageTimeoutMs = PublishAttemptTimeoutMs
        };

        return new ProducerBuilder<string, byte[]>(config)
            .SetLogHandler((_, entry) => logger.LogWarning("Kafka client: {KafkaMessage}", entry.Message))
            .Build();
    }
}
