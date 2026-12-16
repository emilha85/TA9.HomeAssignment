using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using TicketService.Models.Entities;
using TicketService.Models.Enums;

namespace TicketService.Api.IntegrationTests;

public sealed class EnrichmentFixture(TicketApiFixture services) : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _openAiMock = new() { BaseAddress = services.OpenAiMockUrl };
    private WebApplicationFactory<Program> _api = null!;

    public HttpClient Client { get; private set; } = null!;

    public Task InitializeAsync()
    {
        _api = services.CreateEnrichingApi();
        Client = _api.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _openAiMock.Dispose();
        await _api.DisposeAsync();
    }

    public async Task<TicketEnrichment> WaitForStatusAsync(string ticketId, EnrichmentStatus status)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            var enrichment = await services.QueryDatabaseAsync(db => db.TicketEnrichments
                .AsNoTracking()
                .SingleAsync(enrichment => enrichment.TicketId == ticketId));
            if (enrichment.Status == status)
            {
                return enrichment;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Ticket is {enrichment.Status} instead of {status}. Last error: {enrichment.LastError}");
            }

            await Task.Delay(100);
        }
    }

    public async Task<int> CountOpenAiCallsAsync(string ticketText)
    {
        var response = await _openAiMock.PostAsJsonAsync("/__admin/requests/count", new
        {
            method = "POST",
            urlPath = "/v1/chat/completions",
            bodyPatterns = new[] { new { contains = ticketText } }
        });
        var result = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        return result.GetProperty("count").GetInt32();
    }
}
