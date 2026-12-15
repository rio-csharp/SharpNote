using System.Collections.Concurrent;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI.Responses;
using SharpNote.Application.Ai;

namespace SharpNote.Infrastructure.Ai;

public sealed class OpenAiChatClientFactory(IOptions<AiOptions> configuredOptions) : IAiChatClientFactory
{
    private readonly ConcurrentDictionary<string, IChatClient> _clients = new(StringComparer.Ordinal);

    private AiOptions Options => configuredOptions.Value;

    public IChatClient Create(string model) =>
        _clients.GetOrAdd(
            model,
            static (modelId, options) =>
            {
                if (
                    !Uri.TryCreate(
                        string.IsNullOrWhiteSpace(options.BaseUrl) ? "https://api.openai.com/v1" : options.BaseUrl,
                        UriKind.Absolute,
                        out var endpoint
                    )
                )
                    throw new InvalidOperationException("AI BaseUrl must be a valid URI.");
#pragma warning disable OPENAI001
                return new ResponsesClient(
                    new System.ClientModel.ApiKeyCredential(options.ApiKey),
                    new ResponsesClientOptions { Endpoint = endpoint }
                ).AsIChatClient(modelId);
#pragma warning restore OPENAI001
            },
            Options
        );
}
