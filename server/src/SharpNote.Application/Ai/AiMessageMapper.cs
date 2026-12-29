using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using SharpNote.Domain.Ai;

namespace SharpNote.Application.Ai;

internal sealed record StoredToolCall(string Id, string Name, string ArgumentsJson);

internal sealed record StoredReasoningItem(string? Text, string? ProtectedData, string? ReasoningItemId);

internal sealed record StoredReasoningEnvelope(int V, List<StoredReasoningItem> Items, string? Model = null, string? Endpoint = null);

internal static class AiMessageMapper
{
    public const string ReasoningItemIdProperty = "reasoningItemId";
    private const string ReasoningEnvelopePrefix = "{\"v\":1,";

    private static readonly JsonSerializerOptions ReasoningJsonOptions = new(JsonSerializerDefaults.Web);

    public static string? ExtractReasoningItemId(TextReasoningContent content) =>
        content.AdditionalProperties is not null
        && content.AdditionalProperties.TryGetValue(ReasoningItemIdProperty, out var value)
        && value is not null
            ? value.ToString()
            : null;

    public static TextReasoningContent ToReasoningContent(StoredReasoningItem item)
    {
        var content = new TextReasoningContent(item.Text) { ProtectedData = item.ProtectedData };
        if (!string.IsNullOrEmpty(item.ReasoningItemId))
        {
            content.AdditionalProperties = new AdditionalPropertiesDictionary { [ReasoningItemIdProperty] = item.ReasoningItemId };
        }

        return content;
    }

    public static string? NormalizeReasoningEndpoint(string? baseUrl)
    {
        var effective = string.IsNullOrWhiteSpace(baseUrl) ? "https://api.openai.com/v1" : baseUrl.Trim();
        return effective.TrimEnd('/');
    }

    public static string? SerializeReasoningData(IReadOnlyList<StoredReasoningItem> items, string? model = null, string? baseUrl = null)
    {
        if (items.Count == 0)
        {
            return null;
        }

        var normalizedModel = string.IsNullOrWhiteSpace(model) ? null : model.Trim();
        var hasProtectedOrId = items.Any(item =>
            !string.IsNullOrWhiteSpace(item.ProtectedData) || !string.IsNullOrEmpty(item.ReasoningItemId)
        );
        if (!hasProtectedOrId && items.Count == 1)
        {
            return null;
        }

        var normalizedEndpoint = hasProtectedOrId ? NormalizeReasoningEndpoint(baseUrl) : null;
        return JsonSerializer.Serialize(
            new StoredReasoningEnvelope(1, [.. items], hasProtectedOrId ? normalizedModel : null, normalizedEndpoint),
            ReasoningJsonOptions
        );
    }

    public static IReadOnlyList<TextReasoningContent> DeserializeReasoningContents(
        string? reasoningContent,
        string? reasoningProtectedData,
        string? targetModel = null,
        string? targetBaseUrl = null
    )
    {
        if (
            !string.IsNullOrWhiteSpace(reasoningProtectedData)
            && reasoningProtectedData.StartsWith(ReasoningEnvelopePrefix, StringComparison.Ordinal)
        )
        {
            try
            {
                var envelope = JsonSerializer.Deserialize<StoredReasoningEnvelope>(reasoningProtectedData, ReasoningJsonOptions);
                if (envelope is { V: 1, Items.Count: > 0 })
                {
                    var normalizedTargetModel = string.IsNullOrWhiteSpace(targetModel) ? null : targetModel.Trim();
                    var normalizedTargetEndpoint =
                        string.IsNullOrWhiteSpace(targetBaseUrl) && string.IsNullOrWhiteSpace(targetModel)
                            ? null
                            : NormalizeReasoningEndpoint(targetBaseUrl);
                    if (!IsReasoningCompatible(envelope, normalizedTargetModel, normalizedTargetEndpoint))
                    {
                        return [];
                    }

                    return envelope.Items.Select(ToReasoningContent).ToArray();
                }
            }
            catch (JsonException)
            {
                // Fall back to treating the stored string as legacy raw ProtectedData.
            }
        }

        if (!string.IsNullOrEmpty(reasoningContent) || !string.IsNullOrWhiteSpace(reasoningProtectedData))
        {
            return [new TextReasoningContent(reasoningContent) { ProtectedData = reasoningProtectedData }];
        }

        return [];
    }

    private static bool IsReasoningCompatible(StoredReasoningEnvelope envelope, string? targetModel, string? targetEndpoint)
    {
        if (
            !string.IsNullOrEmpty(envelope.Model)
            && !string.IsNullOrEmpty(targetModel)
            && !string.Equals(envelope.Model, targetModel, StringComparison.Ordinal)
        )
        {
            return false;
        }

        if (
            !string.IsNullOrEmpty(envelope.Endpoint)
            && !string.IsNullOrEmpty(targetEndpoint)
            && !string.Equals(envelope.Endpoint, targetEndpoint, StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        return true;
    }

    public static List<ChatMessage> BuildChatMessages(
        string instructions,
        IReadOnlyList<AiMessage> rows,
        string? targetModel = null,
        string? targetBaseUrl = null
    )
    {
        var list = new List<ChatMessage>(rows.Count + 1) { new(ChatRole.System, BuildImmutableSystemPrompt(instructions)) };
        var pendingToolCallIds = new List<string>();

        void FlushPendingToolCalls()
        {
            if (pendingToolCallIds.Count == 0)
            {
                return;
            }

            foreach (var missingId in pendingToolCallIds)
            {
                list.Add(
                    new ChatMessage(
                        ChatRole.Tool,
                        [new FunctionResultContent(missingId, """{"error":"Tool execution did not record a result."}""")]
                    )
                );
            }

            pendingToolCallIds.Clear();
        }

        foreach (var row in rows)
        {
            if (row.Role == AiMessageRoles.Tool)
            {
                var toolCallId = row.ToolCallId ?? "";
                pendingToolCallIds.Remove(toolCallId);
                list.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(toolCallId, row.Content)]));
                continue;
            }

            FlushPendingToolCalls();

            if (row.Role == AiMessageRoles.User)
            {
                var content = string.IsNullOrWhiteSpace(row.ContextPreamble) ? row.Content : $"{row.ContextPreamble}\n\n{row.Content}";
                list.Add(new ChatMessage(ChatRole.User, content));
            }
            else if (row.Role == AiMessageRoles.Assistant)
            {
                var msg = new ChatMessage(ChatRole.Assistant, []);
                foreach (
                    var reasoningItem in DeserializeReasoningContents(
                        row.ReasoningContent,
                        row.ReasoningProtectedData,
                        targetModel,
                        targetBaseUrl
                    )
                )
                {
                    msg.Contents.Add(reasoningItem);
                }

                var hasToolCalls = !string.IsNullOrWhiteSpace(row.ToolCallsJson);
                if (!string.IsNullOrEmpty(row.Content) || (!hasToolCalls && msg.Contents.Count == 0))
                {
                    msg.Contents.Add(new TextContent(row.Content));
                }

                if (hasToolCalls)
                {
                    var calls = JsonSerializer.Deserialize<List<StoredToolCall>>(row.ToolCallsJson!) ?? [];
                    foreach (var call in calls)
                    {
                        var args = JsonSerializer.Deserialize<Dictionary<string, object?>>(call.ArgumentsJson) ?? [];
                        msg.Contents.Add(new FunctionCallContent(call.Id, call.Name, args));
                        pendingToolCallIds.Add(call.Id);
                    }
                }
                list.Add(msg);
            }
        }

        FlushPendingToolCalls();
        return list;
    }

    public static string BuildImmutableSystemPrompt(string instructions)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(instructions))
            sb.AppendLine(instructions.Trim());
        sb.AppendLine(
            "Every tool description begins with its required permission tier: [Permission: read], [Permission: write], or [Permission: manage]."
        );
        sb.AppendLine(
            "Follow the active permission mode reported in user context notes: in 'read' mode only invoke 'read' tools; in 'write' mode invoke 'read' or 'write' tools; in 'manage' mode all tools are permitted. If a user request requires a higher permission mode, briefly tell them which mode to switch to instead of calling a disallowed tool."
        );
        sb.Append(
            "User context notes may include the ID of the page the user is currently viewing, without its content. Only fetch page content via tools when needed to answer the request."
        );
        return sb.ToString();
    }

    public static string? BuildContextPreamble(AiSession session, Guid? pageId, string modeName)
    {
        if (!session.HasReportedContext)
        {
            var pagePart = pageId is { } id ? $"user is currently viewing page '{id:D}'" : "user is not viewing a specific page";
            return $"[Context: active permission mode is '{modeName}'; {pagePart}.]";
        }

        var updates = new List<string>(2);
        if (!string.Equals(session.LastReportedMode, modeName, StringComparison.Ordinal))
        {
            updates.Add($"user switched permission mode to '{modeName}'");
        }
        if (session.LastReportedPageId != pageId)
        {
            updates.Add(pageId is { } id ? $"user switched to viewing page '{id:D}'" : "user left the page view");
        }

        return updates.Count == 0 ? null : $"[Context update: {string.Join("; ", updates)}.]";
    }

    public static int EstimateTokens(IReadOnlyList<ChatMessage> messages)
    {
        long chars = 0;
        foreach (var message in messages)
        {
            foreach (var content in message.Contents)
            {
                chars += content switch
                {
                    TextContent text => text.Text?.Length ?? 0,
                    TextReasoningContent reasoning => reasoning.Text?.Length ?? 0,
                    FunctionResultContent result => result.Result?.ToString()?.Length ?? 0,
                    FunctionCallContent call => (call.Name?.Length ?? 0) + 32,
                    _ => 0,
                };
            }
        }
        return (int)Math.Min(int.MaxValue, Math.Max(1, chars / 3));
    }

    public static AiSessionSummaryResponse ToSummary(AiSession session) =>
        new(
            session.Id,
            session.NotebookId,
            session.Title,
            session.IsCompacted,
            session.CompactedFromSessionId,
            session.LastInputTokens,
            session.CreatedAtUtc,
            session.UpdatedAtUtc
        );

    public static AiSessionDetailResponse ToDetail(AiSession session, IReadOnlyList<AiMessage> messages) =>
        new(
            session.Id,
            session.NotebookId,
            session.Title,
            session.IsCompacted,
            session.CompactedFromSessionId,
            session.LastInputTokens,
            session.CreatedAtUtc,
            session.UpdatedAtUtc,
            messages
                .Where(m =>
                    m.Role == AiMessageRoles.User
                    || (
                        m.Role == AiMessageRoles.Assistant
                        && (!string.IsNullOrWhiteSpace(m.Content) || !string.IsNullOrWhiteSpace(m.ReasoningContent))
                    )
                )
                .Select(ToMessageResponse)
                .ToArray()
        );

    public static AiMessageResponse ToMessageResponse(AiMessage message)
    {
        IReadOnlyList<string> toolNames = [];
        if (!string.IsNullOrWhiteSpace(message.ToolCallsJson))
        {
            var calls = JsonSerializer.Deserialize<List<StoredToolCall>>(message.ToolCallsJson);
            if (calls is { Count: > 0 })
                toolNames = calls.Select(c => c.Name).ToArray();
        }

        return new(
            message.Id,
            message.Sequence,
            message.Role,
            message.Kind,
            message.Content,
            message.ReasoningContent,
            message.PageId,
            toolNames,
            message.CreatedAtUtc
        );
    }
}
