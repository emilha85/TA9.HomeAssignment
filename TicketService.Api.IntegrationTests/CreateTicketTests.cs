using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TicketService.Models.Enums;
using TicketService.Models.Messages;

namespace TicketService.Api.IntegrationTests;

[Collection(TicketApiCollection.Name)]
public class CreateTicketTests(TicketApiFixture fixture)
{
    private readonly string _id = $"TCK-{Guid.NewGuid()}";

    [Fact]
    public async Task NewTicket_IsSavedAsPendingInDatabase()
    {
        var response = await PostTicketAsync();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var saved = await fixture.QueryDatabaseAsync(db => db.Tickets.Include(ticket => ticket.Enrichment).SingleAsync(ticket => ticket.Id == _id));
        Assert.Equal("Charged twice", saved.Subject);
        Assert.Equal("שלום, two charges.", saved.Message);
        Assert.Equal(EnrichmentStatus.Pending, saved.Enrichment.Status);
        Assert.Equal(DateTimeOffset.UtcNow, saved.CreatedAt, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task NewTicket_IsPublishedToKafka()
    {
        await PostTicketAsync();

        var message = Assert.Single(fixture.ReadPublishedMessages(_id));
        Assert.Equal(_id, TicketApiFixture.HeaderValue(message, TicketMessageHeaders.TicketId));
        Assert.Equal(nameof(NewTicketArrived), TicketApiFixture.HeaderValue(message, TicketMessageHeaders.EventType));
        var payload = JsonSerializer.Deserialize<NewTicketArrived>(message.Value, JsonSerializerOptions.Web);
        Assert.Equal(new NewTicketArrived("Charged twice", "שלום, two charges."), payload);
    }

    [Fact]
    public async Task NewTicket_LocationHeaderLeadsToTicket()
    {
        var created = await PostTicketAsync();

        var ticket = await fixture.Client.GetAsync(created.Headers.Location);

        Assert.Equal(HttpStatusCode.OK, ticket.StatusCode);
    }

    [Fact]
    public async Task ExistingId_ReturnsOkAndKeepsOriginalTicket()
    {
        await PostTicketAsync();

        var response = await PostTicketAsync(subject: "Something else");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Charged twice", await fixture.QueryDatabaseAsync(db => db.Tickets.Where(ticket => ticket.Id == _id).Select(ticket => ticket.Subject).SingleAsync()));
        Assert.Single(fixture.ReadPublishedMessages(_id));
    }

    [Fact]
    public async Task SameIdAtTheSameTime_CreatesAndPublishesOnce()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => PostTicketAsync()));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(19, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Single(fixture.ReadPublishedMessages(_id));
    }

    [Fact]
    public async Task InvalidTicket_ReturnsBadRequestWithoutSavingOrPublishing()
    {
        var response = await PostTicketAsync(subject: " ");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.False(await fixture.QueryDatabaseAsync(db => db.Tickets.AnyAsync(ticket => ticket.Id == _id)));
        Assert.Empty(fixture.ReadPublishedMessages(_id));
    }

    [Fact]
    public async Task KafkaUnavailable_StillSavesTicket()
    {
        await using var api = fixture.CreateApi(kafka: "localhost:1");

        var response = await PostTicketAsync(api.CreateClient());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(await fixture.QueryDatabaseAsync(db => db.Tickets.AnyAsync(ticket => ticket.Id == _id)));
    }

    [Fact]
    public async Task DatabaseUnavailable_ReturnsServiceUnavailableWithoutPublishing()
    {
        await using var api = fixture.CreateApi(database: "Host=localhost;Port=1;Database=tickets;Username=tickets;Password=tickets");

        var response = await PostTicketAsync(api.CreateClient());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Empty(fixture.ReadPublishedMessages(_id));
    }

    private Task<HttpResponseMessage> PostTicketAsync(string subject = "Charged twice") =>
        PostTicketAsync(fixture.Client, subject);

    private Task<HttpResponseMessage> PostTicketAsync(HttpClient client, string subject = "Charged twice") =>
        client.PostAsJsonAsync("/v1/tickets", new { id = _id, subject, message = "שלום, two charges." });
}
