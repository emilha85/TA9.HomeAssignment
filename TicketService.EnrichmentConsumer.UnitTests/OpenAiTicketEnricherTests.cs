using System.ClientModel;
using System.ClientModel.Primitives;
using System.Net;
using System.Text.Json;
using OpenAI;
using OpenAI.Chat;
using Polly;
using Polly.Timeout;
using TicketService.Models.Contracts;
using TicketService.Models.Enums;

namespace TicketService.EnrichmentConsumer.UnitTests;

public class OpenAiTicketEnricherTests
{
    private const string ValidAnswer = """{"category":"account_access","priority":"high","summary":"Customer cannot log in."}""";

    [Fact]
    public async Task ValidAnswer_IsReturned()
    {
        var result = await EnrichAsync(Answer(ValidAnswer));

        Assert.Equal(new EnrichmentResult(TicketCategory.AccountAccess, TicketPriority.High, "Customer cannot log in."), result);
    }

    [Fact]
    public async Task Request_ContainsTicketAndAllowedValues()
    {
        var openAi = new FakeOpenAi(HttpStatusCode.OK, Answer(ValidAnswer));

        await CreateEnricher(openAi).EnrichAsync("Locked", "שלום, I cannot log in", CancellationToken.None);

        using var request = JsonDocument.Parse(openAi.RequestBody!);
        var ticket = request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString();
        Assert.Contains("Locked", ticket);
        Assert.Contains("שלום, I cannot log in", ticket);
        var format = request.RootElement.GetProperty("response_format").GetProperty("json_schema");
        Assert.True(format.GetProperty("strict").GetBoolean());
        var properties = format.GetProperty("schema").GetProperty("properties");
        Assert.Equal(
            ["payments", "cards", "fraud", "account_access", "fees", "technical", "feature_request", "general_question", "other"],
            AllowedValues(properties, "category"));
        Assert.Equal(["low", "medium", "high", "urgent"], AllowedValues(properties, "priority"));
    }

    [Theory]
    [InlineData("This looks like a billing problem.")]
    [InlineData("null")]
    [InlineData("""{"category":"pizza","priority":"high","summary":"Text"}""")]
    [InlineData("""{"category":"payments","priority":"extreme","summary":"Text"}""")]
    [InlineData("""{"category":0,"priority":"high","summary":"Text"}""")]
    [InlineData("""{"category":"payments","priority":"high"}""")]
    [InlineData("""{"category":"payments","summary":"Text"}""")]
    [InlineData("""{"category":"payments","priority":"high","summary":null}""")]
    [InlineData("""{"category":"payments","priority":"high","summary":" "}""")]
    public async Task InvalidAnswer_CannotBeRetriedLater(string content)
    {
        var exception = await Assert.ThrowsAsync<EnrichmentException>(() => EnrichAsync(Answer(content)));

        Assert.False(exception.CanRetryLater);
    }

    [Theory]
    [InlineData("length", null, "OpenAI returned an incomplete answer")]
    [InlineData("content_filter", null, "OpenAI refused to answer")]
    [InlineData("stop", "I can't help with that.", "OpenAI refused to answer")]
    public async Task CutOffOrRefusedAnswer_CannotBeRetriedLater(string finishReason, string? refusal, string reason)
    {
        var exception = await Assert.ThrowsAsync<EnrichmentException>(
            () => EnrichAsync(Answer(ValidAnswer, finishReason, refusal)));

        Assert.False(exception.CanRetryLater);
        Assert.Equal(reason, exception.Message);
    }

    [Theory]
    [InlineData(400, false)]
    [InlineData(413, false)]
    [InlineData(422, false)]
    [InlineData(401, true)]
    [InlineData(403, true)]
    [InlineData(404, true)]
    [InlineData(429, true)]
    [InlineData(500, true)]
    [InlineData(503, true)]
    public async Task ErrorStatus_IsRetriedLaterUnlessTicketWasRejected(int status, bool canRetryLater)
    {
        var enricher = CreateEnricher(new FakeOpenAi((HttpStatusCode)status, "{}"));

        var exception = await Assert.ThrowsAsync<EnrichmentException>(
            () => enricher.EnrichAsync("Subject", "Message", CancellationToken.None));

        Assert.Equal(canRetryLater, exception.CanRetryLater);
        Assert.Contains(status.ToString(), exception.Message);
    }

    [Fact]
    public async Task UnreachableOpenAi_CanBeRetriedLater()
    {
        var enricher = CreateEnricher(new FakeOpenAi(new HttpRequestException("No connection")));

        var exception = await Assert.ThrowsAsync<EnrichmentException>(
            () => enricher.EnrichAsync("Subject", "Message", CancellationToken.None));

        Assert.True(exception.CanRetryLater);
    }

    [Fact]
    public async Task SlowOpenAi_CanBeRetriedLater()
    {
        var pipeline = new ResiliencePipelineBuilder().AddTimeout(TimeSpan.FromMilliseconds(50)).Build();
        var enricher = CreateEnricher(new FakeOpenAi(HttpStatusCode.OK, Answer(ValidAnswer), TimeSpan.FromMinutes(1)), pipeline);

        var exception = await Assert.ThrowsAsync<EnrichmentException>(
            () => enricher.EnrichAsync("Subject", "Message", CancellationToken.None));

        Assert.True(exception.CanRetryLater);
        Assert.IsType<TimeoutRejectedException>(exception.InnerException);
    }

    [Fact]
    public async Task Shutdown_IsNotReportedAsFailure()
    {
        using var shutdown = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        var enricher = CreateEnricher(new FakeOpenAi(HttpStatusCode.OK, Answer(ValidAnswer), TimeSpan.FromMinutes(1)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => enricher.EnrichAsync("Subject", "Message", shutdown.Token));
    }

    private static Task<EnrichmentResult> EnrichAsync(string answer) =>
        CreateEnricher(new FakeOpenAi(HttpStatusCode.OK, answer)).EnrichAsync("Subject", "Message", CancellationToken.None);

    private static OpenAiTicketEnricher CreateEnricher(FakeOpenAi openAi, ResiliencePipeline? pipeline = null)
    {
        var client = new ChatClient("test-model", new ApiKeyCredential("test"), new OpenAIClientOptions
        {
            Transport = new HttpClientPipelineTransport(new HttpClient(openAi)),
            RetryPolicy = new ClientRetryPolicy(maxRetries: 0)
        });

        return new OpenAiTicketEnricher(client, pipeline ?? ResiliencePipeline.Empty);
    }

    private static string Answer(string content, string finishReason = "stop", string? refusal = null) =>
        JsonSerializer.Serialize(new
        {
            id = "test",
            @object = "chat.completion",
            created = 1,
            model = "test-model",
            choices = new[] { new { index = 0, finish_reason = finishReason, message = new { role = "assistant", content, refusal } } }
        });

    private static IEnumerable<string?> AllowedValues(JsonElement properties, string name) =>
        properties.GetProperty(name).GetProperty("enum").EnumerateArray().Select(value => value.GetString());
}
