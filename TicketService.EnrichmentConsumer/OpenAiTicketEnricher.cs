using System.Text.Json;
using System.Text.Json.Serialization;
using OpenAI.Chat;
using TicketService.Models.Contracts;
using TicketService.Models.Interfaces;

namespace TicketService.EnrichmentConsumer;

public class OpenAiTicketEnricher(ChatClient client) : ITicketEnricher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) }
    };

    public async Task<EnrichmentResult> EnrichAsync(string subject, string message, CancellationToken cancellationToken)
    {
        ChatMessage[] messages =
        [
            new SystemChatMessage(EnrichmentPrompt.Instructions),
            new UserChatMessage(EnrichmentPrompt.ForTicket(subject, message))
        ];
        var options = new ChatCompletionOptions
        {
            ResponseFormat = ChatResponseFormat.CreateJsonSchemaFormat(
                "ticket_enrichment",
                BinaryData.FromString(EnrichmentPrompt.ResponseSchema),
                jsonSchemaIsStrict: true)
        };

        ChatCompletion completion = await client.CompleteChatAsync(messages, options, cancellationToken);

        return JsonSerializer.Deserialize<EnrichmentResult>(completion.Content[0].Text, JsonOptions)!;
    }
}
