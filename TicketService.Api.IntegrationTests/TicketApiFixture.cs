using System.Text;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;
using TicketService.DB;
using TicketService.EnrichmentConsumer;
using TicketService.Models.Messages;

namespace TicketService.Api.IntegrationTests;

public sealed class TicketApiFixture : IAsyncLifetime
{
    private const int PartitionCount = 3;
    private const int OpenAiMockPort = 8080;

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithResourceMapping(FilePath.Of("schema.sql"), DirectoryPath.Of("/docker-entrypoint-initdb.d/"))
        .Build();

    private readonly KafkaContainer _kafka = new KafkaBuilder("apache/kafka:4.3.2").Build();

    private readonly IContainer _openAiMock = new ContainerBuilder("wiremock/wiremock:3.13.3")
        .WithResourceMapping(DirectoryPath.Of("openai-mock"), DirectoryPath.Of("/home/wiremock/mappings/"))
        .WithPortBinding(OpenAiMockPort, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request
            .ForPort(OpenAiMockPort)
            .ForPath("/__admin/health")))
        .Build();

    private WebApplicationFactory<Program> _api = null!;

    public HttpClient Client { get; private set; } = null!;

    public string DatabaseConnectionString => _postgres.GetConnectionString();

    public Uri OpenAiMockUrl => new($"http://{_openAiMock.Hostname}:{_openAiMock.GetMappedPublicPort(OpenAiMockPort)}");

    private string KafkaBootstrapServers => _kafka.GetBootstrapAddress();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _kafka.StartAsync(), _openAiMock.StartAsync());
        await CreateTopicsAsync();

        _api = CreateApi();
        Client = _api.CreateClient();
    }

    public async Task DisposeAsync()
    {
        await _api.DisposeAsync();
        await Task.WhenAll(
            _postgres.DisposeAsync().AsTask(),
            _kafka.DisposeAsync().AsTask(),
            _openAiMock.DisposeAsync().AsTask());
    }

    public WebApplicationFactory<Program> CreateApi(string? database = null, string? kafka = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Tickets", database ?? DatabaseConnectionString)
            .UseSetting("Kafka:BootstrapServers", kafka ?? KafkaBootstrapServers)
            .UseSetting("OPENAI_API_KEY", "")
            .UseSetting("OpenAI:MockEndpoint", ""));

    public WebApplicationFactory<Program> CreateEnrichingApi() =>
        CreateApi().WithWebHostBuilder(builder => builder
            .UseSetting("OpenAI:MockEndpoint", new Uri(OpenAiMockUrl, "/v1").ToString())
            .UseSetting("Enrichment:CallTimeout", "00:00:01")
            .UseSetting("Enrichment:RetryDelay", "00:00:01")
            .UseSetting("Enrichment:MaxAttempts", "2"));

    public async Task PublishAsync(string topic, Message<string, string> message)
    {
        using var producer = new ProducerBuilder<string, string>(new ProducerConfig { BootstrapServers = KafkaBootstrapServers }).Build();
        await producer.ProduceAsync(topic, message);
    }

    public async Task<T> QueryDatabaseAsync<T>(Func<TicketDbContext, Task<T>> query)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TicketDbContext>());
    }

    public IReadOnlyList<Message<string, string>> ReadPublishedMessages(string ticketId, string topic = NewTicketArrived.Topic)
    {
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = KafkaBootstrapServers,
            GroupId = Guid.NewGuid().ToString(),
            EnableAutoCommit = false
        }).Build();

        return Enumerable.Range(0, PartitionCount)
            .SelectMany(partition => ReadPartition(consumer, new TopicPartition(topic, partition)))
            .Where(message => message.Key == ticketId)
            .ToList();
    }

    public static string HeaderValue(Message<string, string> message, string name) =>
        Encoding.UTF8.GetString(message.Headers.GetLastBytes(name));

    private static List<Message<string, string>> ReadPartition(IConsumer<string, string> consumer, TopicPartition partition)
    {
        var timeout = TimeSpan.FromSeconds(10);
        var end = consumer.QueryWatermarkOffsets(partition, timeout).High;
        var messages = new List<Message<string, string>>();

        consumer.Assign(new TopicPartitionOffset(partition, Offset.Beginning));
        while (messages.Count < end)
        {
            var result = consumer.Consume(timeout) ?? throw new TimeoutException($"Expected {end} messages in {partition}.");
            messages.Add(result.Message);
        }

        return messages;
    }

    private async Task CreateTopicsAsync()
    {
        string[] topics = [NewTicketArrived.Topic, EnrichmentTopics.Retry, EnrichmentTopics.DeadLetter];
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = KafkaBootstrapServers }).Build();
        await admin.CreateTopicsAsync(topics.Select(topic => new TopicSpecification { Name = topic, NumPartitions = PartitionCount }));
    }
}
