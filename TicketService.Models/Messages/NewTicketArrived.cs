namespace TicketService.Models.Messages;

public record NewTicketArrived(string Subject, string Message)
{
    public const string Topic = "tickets.new-ticket-arrived";
}
