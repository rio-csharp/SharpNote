using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace SharpNote.Application.Ai;

public sealed record AiInputMessage(string Role, string Content);

public sealed record AiStreamEvent(string Type, object? Data = null);

public sealed class AiChatException(string message) : Exception(message);

public interface IAiToolProvider
{
    string Instructions { get; }
    IReadOnlyList<AIFunction> GetTools(AiPermissionMode mode);
}

public interface IAiChatClientFactory
{
    IChatClient Create(string model);
}

public sealed class AiChatService(
    IAiToolProvider tools,
    IAiChatClientFactory clientFactory,
    AiOptions options,
    IServiceProvider services,
    ILogger<AiChatService> logger
)
{
    public const int MaxMessages = 50;
    public const int MaxMessageLength = 16_000;
    public const int MaxToolCallsPerTurn = 8;

    public bool IsConfigured => options.Enabled && !string.IsNullOrWhiteSpace(options.ApiKey) && !string.IsNullOrWhiteSpace(options.Model);

    public async IAsyncEnumerable<AiStreamEvent> StreamAsync(
        IReadOnlyList<AiInputMessage> input,
        Guid? pageId = null,
        AiPermissionMode mode = AiPermissionMode.Read,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        if (!IsConfigured)
            throw new AiChatException("AI is not configured.");

        var client = clientFactory.Create(options.Model);
        var messages = new List<ChatMessage>(input.Count + 1);
        var systemPrompt = BuildSystemPrompt(tools.Instructions, pageId);
        if (!string.IsNullOrWhiteSpace(systemPrompt))
            messages.Add(new ChatMessage(ChatRole.System, systemPrompt));
        messages.AddRange(input.Select(ToMessage));

        var availableTools = tools.GetTools(mode);
        var toolsByName = availableTools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
        var chatOptions = new ChatOptions { ModelId = options.Model, Tools = availableTools.Cast<AITool>().ToList() };

        for (var turn = 0; turn < options.MaxToolIterations; turn++)
        {
            var calls = new Dictionary<string, FunctionCallContent>(StringComparer.Ordinal);
            var order = new List<string>();
            var text = new StringBuilder();
            await foreach (var update in client.GetStreamingResponseAsync(messages, chatOptions, cancellationToken))
            {
                foreach (var error in update.Contents.OfType<ErrorContent>())
                    throw new AiChatException(error.Message ?? "The model returned an error.");
                foreach (var content in update.Contents.OfType<TextContent>())
                {
                    if (string.IsNullOrEmpty(content.Text))
                        continue;
                    text.Append(content.Text);
                    yield return new("text.delta", new { text = content.Text });
                }
                foreach (var call in update.Contents.OfType<FunctionCallContent>())
                {
                    var id = string.IsNullOrWhiteSpace(call.CallId) ? $"call-{order.Count}" : call.CallId;
                    if (!calls.ContainsKey(id))
                        order.Add(id);
                    calls[id] = call;
                }
            }

            var assistant = new ChatMessage(ChatRole.Assistant, text.ToString());
            foreach (var id in order)
            {
                var call = calls[id];
                assistant.Contents.Add(new FunctionCallContent(id, call.Name ?? "unknown", call.Arguments));
            }
            messages.Add(assistant);
            if (order.Count == 0)
            {
                yield return new("run.completed");
                yield break;
            }

            for (var index = 0; index < order.Count; index++)
            {
                var id = order[index];
                var call = calls[id];
                var toolName = call.Name ?? "";
                if (index >= MaxToolCallsPerTurn)
                {
                    var limitError = JsonSerializer.Serialize(
                        new { error = $"Maximum of {MaxToolCallsPerTurn} tool calls per turn exceeded." }
                    );
                    messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(id, limitError)]));
                    continue;
                }

                var args = call.Arguments is { Count: > 0 } ? JsonSerializer.Serialize(call.Arguments) : "{}";
                yield return new(
                    "tool.started",
                    new
                    {
                        id,
                        name = toolName,
                        arguments = args,
                    }
                );

                var (result, isError) = await ExecuteToolAsync(toolsByName, toolName, call.Arguments, cancellationToken);
                messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(id, result)]));
                yield return new(
                    "tool.finished",
                    new
                    {
                        id,
                        name = toolName,
                        isError,
                    }
                );
            }
        }
        throw new AiChatException("AI tool-call limit exceeded.");
    }

    private async Task<(string Result, bool IsError)> ExecuteToolAsync(
        IReadOnlyDictionary<string, AIFunction> toolsByName,
        string toolName,
        IDictionary<string, object?>? arguments,
        CancellationToken cancellationToken
    )
    {
        if (!toolsByName.TryGetValue(toolName, out var function))
        {
            return (JsonSerializer.Serialize(new { error = $"Unknown SharpNote tool '{toolName}'." }), true);
        }

        try
        {
            var invocationArguments = arguments is null
                ? new AIFunctionArguments { Services = services }
                : new AIFunctionArguments(arguments) { Services = services };
            var invocationResult = await function.InvokeAsync(invocationArguments, cancellationToken);
            var text = invocationResult switch
            {
                null => "",
                string s => s,
                JsonElement element => element.ValueKind == JsonValueKind.String ? element.GetString() ?? "" : element.GetRawText(),
                _ => JsonSerializer.Serialize(invocationResult),
            };
            return (text, false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var root = exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
            logger.LogWarning(root, "AI tool '{ToolName}' execution failed.", toolName);
            return (JsonSerializer.Serialize(new { error = root.Message }), true);
        }
    }

    private static string BuildSystemPrompt(string instructions, Guid? pageId)
    {
        var basePrompt = instructions.Trim();
        if (pageId is null)
            return basePrompt;

        var pageContext =
            $"The user is currently viewing page ID '{pageId.Value:D}'. When they refer to the current page, use this page ID with the available tools.";
        return string.IsNullOrEmpty(basePrompt) ? pageContext : $"{basePrompt}\n\n{pageContext}";
    }

    private static ChatMessage ToMessage(AiInputMessage message)
    {
        var role = message.Role.Trim();
        if (role.Equals("user", StringComparison.OrdinalIgnoreCase))
            return new ChatMessage(ChatRole.User, message.Content);
        if (role.Equals("assistant", StringComparison.OrdinalIgnoreCase))
            return new ChatMessage(ChatRole.Assistant, message.Content);
        throw new ArgumentException($"Unsupported message role '{message.Role}'. Only 'user' and 'assistant' are allowed.");
    }
}
