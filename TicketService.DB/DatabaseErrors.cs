using System.Net.Sockets;
using Npgsql;

namespace TicketService.DB;

public static class DatabaseErrors
{
    public static bool IsUnavailable(Exception? exception) =>
        exception is not null
        && (exception is NpgsqlException { IsTransient: true } or SocketException
            || IsUnavailable(exception.InnerException));
}
