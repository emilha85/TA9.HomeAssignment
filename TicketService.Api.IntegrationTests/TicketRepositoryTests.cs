using System.Data.Common;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Polly;
using TicketService.DB;
using TicketService.Models.Entities;

namespace TicketService.Api.IntegrationTests;

[Collection(TicketApiCollection.Name)]
public class TicketRepositoryTests(TicketApiFixture fixture)
{
    [Fact]
    public async Task TryAdd_ConnectionLostAfterCommit_StillReportsTicketAsAdded()
    {
        var connectionLoss = new ConnectionLossAfterCommit();
        var options = new DbContextOptionsBuilder<TicketDbContext>()
            .UseNpgsql(fixture.DatabaseConnectionString)
            .AddInterceptors(connectionLoss)
            .Options;
        await using var services = new ServiceCollection().AddLogging().AddDatabaseResilience().BuildServiceProvider();
        await using var db = new TicketDbContext(options);
        var repository = new TicketRepository(db, services.GetRequiredKeyedService<ResiliencePipeline>(DatabaseResilience.PipelineName));
        var ticket = new Ticket { Id = $"TCK-{Guid.NewGuid()}", Subject = "Charged twice", Message = "I see two charges." };

        var added = await repository.TryAddAsync(ticket, CancellationToken.None);

        Assert.True(connectionLoss.HasHappened);
        Assert.True(added);
        Assert.Equal(1, await fixture.QueryDatabaseAsync(context => context.Tickets.CountAsync(saved => saved.Id == ticket.Id)));
    }

    private sealed class ConnectionLossAfterCommit : DbTransactionInterceptor
    {
        public bool HasHappened { get; private set; }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (HasHappened)
            {
                return Task.CompletedTask;
            }

            HasHappened = true;
            throw new NpgsqlException("Connection lost", new SocketException((int)SocketError.ConnectionReset));
        }
    }
}
