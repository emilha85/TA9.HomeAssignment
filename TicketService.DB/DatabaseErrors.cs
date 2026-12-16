using System.Net.Sockets;
using Npgsql;
using Polly.Timeout;

namespace TicketService.DB;

public static class DatabaseErrors
{
    public static bool IsUnavailable(Exception? exception) =>
        exception is not null
        && (exception is NpgsqlException { IsTransient: true } or SocketException or TimeoutRejectedException
            || IsUnavailable(exception.InnerException));
}
