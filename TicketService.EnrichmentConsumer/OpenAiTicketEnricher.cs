using System.ClientModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using OpenAI.Chat;
using Polly;
using Polly.Timeout;
using TicketService.Models.Contracts;
using TicketService.Models.Interfaces;

namespace TicketService.EnrichmentConsumer;

public class OpenAiTicketEnricher(
    ChatClient client,
    [FromKeyedServices(OpenAiResilience.PipelineName)] ResiliencePipeline pipeline) : ITicketEnricher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public async Task<EnrichmentResult> EnrichAsync(string subject, string message, CancellationToken cancellationToken)
    {
        try
        {
            return await pipeline.ExecuteAsync(
                async token => await AskOpenAiAsync(subject, message, token),
                cancellationToken);
        }
        catch (Exception exception) when (exception is not EnrichmentException && !cancellationToken.IsCancellationRequested)
        {
            throw ToEnrichmentException(exception);
        }
    }

    private async Task<EnrichmentResult> AskOpenAiAsync(string subject, string message, CancellationToken cancellationToken)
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

        return ReadResult(completion);
    }

    private static EnrichmentResult ReadResult(ChatCompletion completion)
    {
        if (!string.IsNullOrEmpty(completion.Refusal) || completion.FinishReason == ChatFinishReason.ContentFilter)
        {
            throw InvalidAnswer("OpenAI refused to answer");
        }

        if (completion.FinishReason != ChatFinishReason.Stop || completion.Content.Count == 0)
        {
            throw InvalidAnswer("OpenAI returned an incomplete answer");
        }

        try
        {
            var result = JsonSerializer.Deserialize<EnrichmentResult>(completion.Content[0].Text, JsonOptions);
            return string.IsNullOrWhiteSpace(result?.Summary)
                ? throw InvalidAnswer("OpenAI returned an answer without a summary")
                : result;
        }
        catch (JsonException exception)
        {
            throw InvalidAnswer("OpenAI returned an answer in the wrong format", exception);
        }
    }

    private static EnrichmentException InvalidAnswer(string reason, Exception? exception = null) =>
        new(reason, canRetryLater: false, exception);

    private static EnrichmentException ToEnrichmentException(Exception exception) => exception switch
    {
        ClientResultException { Status: 400 or 413 or 422 } rejected =>
            new($"OpenAI rejected the request with status {rejected.Status}", canRetryLater: false, exception),
        ClientResultException { Status: > 0 } failed =>
            new($"OpenAI returned status {failed.Status}", canRetryLater: true, exception),
        TimeoutRejectedException =>
            new("OpenAI did not answer in time", canRetryLater: true, exception),
        _ => new("The call to OpenAI failed", canRetryLater: true, exception)
    };
}
