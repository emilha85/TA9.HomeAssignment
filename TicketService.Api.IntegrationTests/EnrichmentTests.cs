using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Confluent.Kafka;
using TicketService.EnrichmentConsumer;
using TicketService.Models.Enums;
using TicketService.Models.Messages;

namespace TicketService.Api.IntegrationTests;

[Collection(TicketApiCollection.Name)]
public class EnrichmentTests(TicketApiFixture services, EnrichmentFixture fixture) : IClassFixture<EnrichmentFixture>
{
    private const int CallsPerAttempt = 3;

    private readonly string _id = $"TCK-{Guid.NewGuid()}";

    [Fact]
    public async Task ValidAnswer_IsReturnedWithTicket()
    {
        await PostTicketAsync("Charged twice");
        await fixture.WaitForStatusAsync(_id, EnrichmentStatus.Completed);

        var enrichment = await GetEnrichmentAsync();

        Assert.Equal("payments", enrichment.GetProperty("category").GetString());
        Assert.Equal("high", enrichment.GetProperty("priority").GetString());
        Assert.False(string.IsNullOrWhiteSpace(enrichment.GetProperty("summary").GetString()));
        Assert.Equal(1, await fixture.CountOpenAiCallsAsync(_id));
    }

    [Fact]
    public async Task RateLimit_IsRespectedAndTicketIsEnriched()
    {
        var started = DateTime.UtcNow;

        await PostTicketAsync("mock:rate-limit");
        var enrichment = await fixture.WaitForStatusAsync(_id, EnrichmentStatus.Completed);

        Assert.Equal(1, enrichment.Attempts);
        Assert.Equal(2, await fixture.CountOpenAiCallsAsync(_id));
        Assert.True(enrichment.CompletedAt - started >= TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task ShortOutage_TicketIsEnrichedThroughRetryTopic()
    {
        await PostTicketAsync("mock:recovers");
        var enrichment = await fixture.WaitForStatusAsync(_id, EnrichmentStatus.Completed);

        Assert.Equal(2, enrichment.Attempts);
        Assert.Equal(CallsPerAttempt + 1, await fixture.CountOpenAiCallsAsync(_id));
        Assert.Single(services.ReadPublishedMessages(_id, EnrichmentTopics.Retry));
    }

    [Theory]
    [InlineData("mock:outage", "OpenAI returned status 503")]
    [InlineData("mock:slow", "OpenAI did not answer in time")]
    public async Task LongOutage_TicketFailsAfterLastAttemptAndIsStillReturned(string problem, string reason)
    {
        await PostTicketAsync(problem);
        var enrichment = await fixture.WaitForStatusAsync(_id, EnrichmentStatus.Failed);

        Assert.Equal(2, enrichment.Attempts);
        Assert.Equal(reason, enrichment.LastError);
        Assert.Equal(2 * CallsPerAttempt, await fixture.CountOpenAiCallsAsync(_id));
        await AssertTicketIsReturnedWithoutEnrichmentAsync();
    }

    [Fact]
    public async Task WrongKey_IsRetriedLaterWithoutQuickAttempts()
    {
        await PostTicketAsync("mock:wrong-key");
        var enrichment = await fixture.WaitForStatusAsync(_id, EnrichmentStatus.Failed);

        Assert.Equal("OpenAI returned status 401", enrichment.LastError);
        Assert.Equal(2, await fixture.CountOpenAiCallsAsync(_id));
    }

    [Theory]
    [InlineData("mock:not-json", CallsPerAttempt)]
    [InlineData("mock:off-schema", CallsPerAttempt)]
    [InlineData("mock:cut-off", CallsPerAttempt)]
    [InlineData("mock:refused", CallsPerAttempt)]
    [InlineData("mock:rejected", 1)]
    public async Task UnusableAnswer_TicketFailsAndIsStillReturned(string problem, int expectedCalls)
    {
        await PostTicketAsync(problem);
        var enrichment = await fixture.WaitForStatusAsync(_id, EnrichmentStatus.Failed);

        Assert.Equal(1, enrichment.Attempts);
        Assert.Equal(expectedCalls, await fixture.CountOpenAiCallsAsync(_id));
        Assert.Empty(services.ReadPublishedMessages(_id, EnrichmentTopics.Retry));
        await AssertTicketIsReturnedWithoutEnrichmentAsync();
    }

    [Fact]
    public async Task DuplicateMessage_DoesNotCallOpenAiAgain()
    {
        await PostTicketAsync("Charged twice");
        await fixture.WaitForStatusAsync(_id, EnrichmentStatus.Completed);

        var original = Assert.Single(services.ReadPublishedMessages(_id));
        await services.PublishAsync(NewTicketArrived.Topic, original);
        await PublishUnreadableMessageAsync();
        await WaitForDeadLetterAsync();

        Assert.Equal(1, await fixture.CountOpenAiCallsAsync(_id));
    }

    [Fact]
    public async Task UnreadableMessage_IsSetAsideAndNextTicketIsEnriched()
    {
        await PublishUnreadableMessageAsync();

        await PostTicketAsync("Charged twice");
        await fixture.WaitForStatusAsync(_id, EnrichmentStatus.Completed);

        Assert.Equal("not json", Assert.Single(services.ReadPublishedMessages(_id, EnrichmentTopics.DeadLetter)).Value);
    }

    private Task PublishUnreadableMessageAsync() =>
        services.PublishAsync(NewTicketArrived.Topic, new Message<string, string> { Key = _id, Value = "not json" });

    private async Task WaitForDeadLetterAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (services.ReadPublishedMessages(_id, EnrichmentTopics.DeadLetter).Count == 0)
        {
            await Task.Delay(100, timeout.Token);
        }
    }

    private async Task PostTicketAsync(string subject)
    {
        var response = await fixture.Client.PostAsJsonAsync("/v1/tickets", new { id = _id, subject, message = $"Reference {_id}" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private async Task<JsonElement> GetEnrichmentAsync()
    {
        var ticket = await fixture.Client.GetFromJsonAsync<JsonElement>($"/v1/tickets/{_id}");
        return ticket.GetProperty("enrichment");
    }

    private async Task AssertTicketIsReturnedWithoutEnrichmentAsync()
    {
        var enrichment = await GetEnrichmentAsync();

        Assert.All(enrichment.EnumerateObject(), property => Assert.Equal(JsonValueKind.Null, property.Value.ValueKind));
    }
}
