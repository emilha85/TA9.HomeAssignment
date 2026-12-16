using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using TicketService.Api.Controllers;
using TicketService.Models.Contracts;
using TicketService.Models.Entities;
using TicketService.Models.Enums;
using TicketService.Models.Interfaces;

namespace TicketService.Api.UnitTests;

public class TicketsControllerTests
{
    private static readonly CreateTicketRequest Request = new()
    {
        Id = "TCK-1",
        Subject = "Charged twice",
        Message = "I see two charges."
    };

    private readonly ITicketRepository _repository = Substitute.For<ITicketRepository>();
    private readonly ITicketEventPublisher _publisher = Substitute.For<ITicketEventPublisher>();
    private readonly TicketsController _controller;

    public TicketsControllerTests() => _controller = new TicketsController(_repository, _publisher);

    [Fact]
    public async Task Create_NewTicket_ReturnsCreatedWithTicketLocation()
    {
        RepositoryAddReturns(true);

        var result = await _controller.Create(Request, CancellationToken.None);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(nameof(TicketsController.Get), created.ActionName);
        Assert.Equal("TCK-1", created.RouteValues!["id"]);
        Assert.Null(created.Value);
    }

    [Fact]
    public async Task Create_NewTicket_SavesBeforePublishing()
    {
        RepositoryAddReturns(true);

        await _controller.Create(Request, CancellationToken.None);

        Received.InOrder(() =>
        {
            _repository.TryAddAsync(Arg.Is<Ticket>(ticket => MatchesRequest(ticket)), Arg.Any<CancellationToken>());
            _publisher.PublishNewTicketAsync(Arg.Is<Ticket>(ticket => MatchesRequest(ticket)));
        });
    }

    [Fact]
    public async Task Create_ExistingTicket_ReturnsOkWithoutPublishing()
    {
        RepositoryAddReturns(false);

        var result = await _controller.Create(Request, CancellationToken.None);

        Assert.IsType<OkResult>(result);
        await _publisher.DidNotReceiveWithAnyArgs().PublishNewTicketAsync(default!);
    }

    [Fact]
    public async Task Create_SaveFails_DoesNotPublish()
    {
        _repository.TryAddAsync(default!, default).ReturnsForAnyArgs<bool>(_ => throw new InvalidOperationException());

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.Create(Request, CancellationToken.None));

        await _publisher.DidNotReceiveWithAnyArgs().PublishNewTicketAsync(default!);
    }

    [Fact]
    public async Task Get_ExistingTicket_ReturnsTicketWithEnrichment()
    {
        var ticket = new Ticket
        {
            Id = "TCK-1",
            Subject = "Charged twice",
            Message = "I see two charges.",
            CreatedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            Enrichment = new TicketEnrichment
            {
                Status = EnrichmentStatus.Completed,
                Category = TicketCategory.Payments,
                Priority = TicketPriority.High,
                Summary = "Customer was charged twice."
            }
        };
        _repository.FindAsync("TCK-1", Arg.Any<CancellationToken>()).Returns(ticket);

        var result = await _controller.Get("TCK-1", CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Equal(TicketResponse.From(ticket), ok.Value);
        var enrichment = Assert.IsType<TicketResponse>(ok.Value).Enrichment;
        Assert.Equal(TicketCategory.Payments, enrichment.Category);
        Assert.Equal(TicketPriority.High, enrichment.Priority);
        Assert.Equal("Customer was charged twice.", enrichment.Summary);
    }

    [Fact]
    public async Task Get_UnknownTicket_ReturnsNotFoundProblem()
    {
        _repository.FindAsync("missing", Arg.Any<CancellationToken>()).Returns((Ticket?)null);

        var result = await _controller.Get("missing", CancellationToken.None);

        var problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status404NotFound, problem.StatusCode);
        Assert.IsType<ProblemDetails>(problem.Value);
    }

    private void RepositoryAddReturns(bool added) =>
        _repository.TryAddAsync(default!, default).ReturnsForAnyArgs(added);

    private static bool MatchesRequest(Ticket ticket) =>
        ticket.Id == Request.Id && ticket.Subject == Request.Subject && ticket.Message == Request.Message;
}
