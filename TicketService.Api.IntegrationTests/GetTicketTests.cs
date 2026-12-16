using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TicketService.Models.Entities;
using TicketService.Models.Enums;

namespace TicketService.Api.IntegrationTests;

[Collection(TicketApiCollection.Name)]
public class GetTicketTests(TicketApiFixture fixture)
{
    private readonly string _id = $"TCK-{Guid.NewGuid()}";

    [Fact]
    public async Task EnrichedTicket_IsReturnedWithEnrichment()
    {
        await SaveTicketAsync(new TicketEnrichment
        {
            Status = EnrichmentStatus.Completed,
            Category = TicketCategory.AccountAccess,
            Priority = TicketPriority.High,
            Summary = "Customer was charged twice."
        });

        var ticket = await fixture.Client.GetFromJsonAsync<JsonElement>($"/v1/tickets/{_id}");

        Assert.Equal(_id, ticket.GetProperty("id").GetString());
        Assert.Equal("Charged twice", ticket.GetProperty("subject").GetString());
        Assert.Equal("I see two charges.", ticket.GetProperty("message").GetString());
        var enrichment = ticket.GetProperty("enrichment");
        Assert.Equal("account_access", enrichment.GetProperty("category").GetString());
        Assert.Equal("high", enrichment.GetProperty("priority").GetString());
        Assert.Equal("Customer was charged twice.", enrichment.GetProperty("summary").GetString());
    }

    [Fact]
    public async Task PendingTicket_IsReturnedWithEmptyEnrichment()
    {
        await SaveTicketAsync(new TicketEnrichment());

        var ticket = await fixture.Client.GetFromJsonAsync<JsonElement>($"/v1/tickets/{_id}");

        var enrichment = ticket.GetProperty("enrichment");
        Assert.Equal(JsonValueKind.Null, enrichment.GetProperty("category").ValueKind);
        Assert.Equal(JsonValueKind.Null, enrichment.GetProperty("priority").ValueKind);
        Assert.Equal(JsonValueKind.Null, enrichment.GetProperty("summary").ValueKind);
    }

    [Fact]
    public async Task UnknownTicket_ReturnsNotFoundProblem()
    {
        var response = await fixture.Client.GetAsync($"/v1/tickets/{_id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private Task SaveTicketAsync(TicketEnrichment enrichment) =>
        fixture.QueryDatabaseAsync(db =>
        {
            db.Tickets.Add(new Ticket { Id = _id, Subject = "Charged twice", Message = "I see two charges.", Enrichment = enrichment });
            return db.SaveChangesAsync();
        });
}
