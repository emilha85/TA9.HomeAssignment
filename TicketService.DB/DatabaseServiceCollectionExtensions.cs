using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TicketService.Models.Interfaces;

namespace TicketService.DB;

public static class DatabaseServiceCollectionExtensions
{
    public static IServiceCollection AddTicketDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Tickets")
            ?? throw new InvalidOperationException("Connection string 'Tickets' is missing.");

        services.AddDbContext<TicketDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDatabaseResilience();

        return services.AddScoped<ITicketRepository, TicketRepository>();
    }
}
