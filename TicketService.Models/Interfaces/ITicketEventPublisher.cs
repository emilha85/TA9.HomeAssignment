using TicketService.Models.Entities;

namespace TicketService.Models.Interfaces;

public interface ITicketEventPublisher
{
    Task PublishNewTicketAsync(Ticket ticket);
}
