using Microsoft.AspNetCore.Mvc;
using TicketService.Models.Contracts;
using TicketService.Models.Entities;
using TicketService.Models.Interfaces;

namespace TicketService.Api.Controllers;

[ApiController]
[Route("v1/tickets")]
public class TicketsController(ITicketRepository repository, ITicketEventPublisher publisher) : ControllerBase
{
    [HttpPost]
    [EndpointSummary("Submit a support ticket")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Create(
        CreateTicketRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = new Ticket
        {
            Id = request.Id,
            Subject = request.Subject,
            Message = request.Message
        };

        if (await repository.TryAddAsync(ticket, cancellationToken))
        {
            await publisher.PublishNewTicketAsync(ticket);
            return CreatedAtAction(nameof(Get), new { id = ticket.Id }, null);
        }

        return Ok();
    }

    [HttpGet("{id}")]
    [EndpointSummary("Get a ticket with its AI enrichment")]
    [ProducesResponseType<TicketResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<TicketResponse>> Get(string id, CancellationToken cancellationToken)
    {
        var ticket = await repository.FindAsync(id, cancellationToken);

        return ticket is null
            ? Problem(
                statusCode: StatusCodes.Status404NotFound,
                detail: $"Ticket '{id}' was not found.")
            : Ok(TicketResponse.From(ticket));
    }
}
