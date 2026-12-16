using System.Net;
using System.Text;

namespace TicketService.EnrichmentConsumer.UnitTests;

public class FakeOpenAi : HttpMessageHandler
{
    private readonly Func<HttpResponseMessage> _respond;
    private readonly TimeSpan _delay;

    public FakeOpenAi(HttpStatusCode status, string body, TimeSpan delay = default)
    {
        _respond = () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        _delay = delay;
    }

    public FakeOpenAi(Exception exception) => _respond = () => throw exception;

    public string? RequestBody { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
        await Task.Delay(_delay, cancellationToken);
        return _respond();
    }
}
