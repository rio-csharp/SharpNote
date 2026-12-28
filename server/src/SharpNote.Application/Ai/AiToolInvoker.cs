using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SharpNote.Application.Ai;

public sealed class AiToolInvoker(IAiToolProvider tools, IServiceScopeFactory scopeFactory, ILogger<AiToolInvoker> logger)
{
    public const int MaxToolResultLength = 512_000;

    public async Task<(string Result, bool IsError)> ExecuteAsync(
        IReadOnlyDictionary<string, AIFunction> toolsByName,
        string toolName,
        IDictionary<string, object?>? arguments,
        AiPermissionMode mode,
        CancellationToken cancellationToken
    )
    {
        if (!toolsByName.TryGetValue(toolName, out var function))
        {
            return (JsonSerializer.Serialize(new { error = $"Unknown SharpNote tool '{toolName}'." }), true);
        }

        if (!tools.IsToolAllowed(toolName, mode))
        {
            return (
                JsonSerializer.Serialize(
                    new { error = $"insufficient_scope: Tool '{toolName}' is not allowed in '{AiPermissionModes.ToName(mode)}' mode." }
                ),
                true
            );
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var invocationArguments = arguments is null ? new AIFunctionArguments() : new AIFunctionArguments(arguments);
            invocationArguments.Services = scope.ServiceProvider;
            var invocationResult = await function.InvokeAsync(invocationArguments, cancellationToken);
            var text = invocationResult switch
            {
                null => "",
                string s => s,
                JsonElement element => element.ValueKind == JsonValueKind.String ? element.GetString() ?? "" : element.GetRawText(),
                _ => JsonSerializer.Serialize(invocationResult),
            };
            if (text.Length > MaxToolResultLength)
            {
                text = $"{text[..MaxToolResultLength]}\n...[truncated]";
            }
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
}
