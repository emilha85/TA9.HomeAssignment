namespace TicketService.Api.IntegrationTests;

[CollectionDefinition(Name)]
public class TicketApiCollection : ICollectionFixture<TicketApiFixture>
{
    public const string Name = "Ticket API";
}
